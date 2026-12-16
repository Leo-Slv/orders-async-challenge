# OrderFlow

Sistema de pedidos com processamento assíncrono: a API registra o pedido, um
worker o processa via RabbitMQ e a tela acompanha o status.

Também é possível fazer perguntas sobre os pedidos a um assistente de IA, que é
opcional.

## Como rodar

Pré-requisito: Docker com Docker Compose 2.23.1 ou superior.

```powershell
Copy-Item .env.example .env
docker compose up --build
```

No Linux ou macOS, use `cp .env.example .env`.

Depois, abra <http://localhost:3000> e clique em **Criar conta**: não há usuário pronto nem
confirmação por e-mail.

**Já tinha um `.env`?** Copie do `.env.example` as variáveis `JWT_SIGNING_KEY` e
`JWT_LIFETIME_MINUTES`. Sem elas, a stack não sobe, e o erro diz qual falta.

| Serviço | Endereço | Acesso |
| --- | --- | --- |
| Front-end | <http://localhost:3000> | sua conta |
| API (Scalar) | <http://localhost:8080/scalar> | documentação livre; pedidos com token |
| RabbitMQ (painel) | <http://localhost:15672> | `RABBITMQ_DEFAULT_USER` e `RABBITMQ_DEFAULT_PASS` |
| pgAdmin | <http://localhost:5050> | `PGADMIN_DEFAULT_EMAIL` e `PGADMIN_DEFAULT_PASSWORD` |
| Jaeger | <http://localhost:16686> | livre |
| PostgreSQL | `localhost:5433` | `POSTGRES_USER` e `POSTGRES_PASSWORD` |

Os valores de acesso ficam no `.env`. No pgAdmin, o servidor já está
registrado; na primeira conexão, informe a senha `POSTGRES_PASSWORD`.

As portas são publicadas somente na própria máquina (`127.0.0.1`).

Abra o front-end por `localhost`, e não por `127.0.0.1`: o navegador só consegue
chamar a API a partir da origem definida em `WEB_ORIGIN`.

### Telas

- **Lista** (`/`): todos os pedidos, em uma tabela que se adapta ao espaço, o botão
  **Novo pedido** e, com chave de IA, o painel do assistente.
- **Detalhe** (`/orders/{id}`): dados do pedido e linha do tempo, com o horário
  de cada status.
- **Login** (`/login`) e **registro** (`/register`): sem uma sessão, as outras telas levam ao
  login, que depois devolve ao pedido aberto.

O visual segue a referência em [docs/design](docs/design/README.md).

Quando um status muda, a API avisa as telas por SignalR, e elas releem os dados. Um
indicador mostra o modo em uso:

| Modo | Como a tela se atualiza |
| --- | --- |
| Tempo real | a cada aviso, com uma conferência a cada 30 segundos |
| Tempo real indisponível | consulta a cada 2 segundos com pedido em andamento, ou a cada 10 sem nenhum |

A tela tenta reconectar sozinha e, ao conseguir, volta ao tempo real. O detalhe de um
pedido finalizado não é mais consultado. Mudanças de status são destacadas e anunciadas
a leitores de tela. Se a API cair, os últimos dados continuam visíveis, com um aviso.

Limitações conhecidas:

- Com o RabbitMQ fora, a conexão com a tela continua ativa, mas os avisos não chegam.
  Uma mudança pode então levar cerca de 30 segundos para aparecer.
- Medido na stack local, sem outras cargas, da mudança gravada até a tela: mediana de 0,6 s
  e máximo de 1,1 s em 20 mudanças. O relay consulta a outbox a cada segundo, e um disco
  muito disputado aumenta esse tempo.
- Os avisos e o limite de login supõem uma única instância da API.
- A lista não tem paginação. Com 1.000 pedidos, ela aparece em menos de 1 segundo em
  um computador comum, mas a rolagem pode engasgar em aparelhos lentos enquanto
  centenas deles estiverem em andamento.
- Os testes no navegador usam o Chromium, também no perfil de celular. O Safari não
  foi verificado.
- Um endereço com codificação inválida, como `/orders/%E0%A4%A`, recebe o erro 500
  padrão do Next.js, e não a tela de pedido não encontrado.

### Autenticação

Ver e criar pedidos exige uma conta. Todo usuário vê todos os pedidos: não há perfis, nem vínculo
entre pedido e usuário.

- O **token de acesso** (JWT) vale 15 minutos e fica só na memória da página. A tela o renova
  sozinha, sem interromper o uso.
- O **refresh token** fica em um cookie que o JavaScript não lê e só serve uma vez: cada renovação
  o troca. Um token antigo, reapresentado 10 segundos depois ou mais, encerra a sessão.
- A sessão dura 7 dias desde o login. **Sair** a encerra no servidor e nas outras abas.
- São aceitas 5 tentativas de login por e-mail a cada 5 minutos.

| Método | Rota | Resultado |
| --- | --- | --- |
| POST | `/auth/register` | cria a conta e abre a sessão |
| POST | `/auth/login` | abre a sessão |
| POST | `/auth/refresh` | troca o cookie e devolve outro token de acesso |
| POST | `/auth/logout` | encerra a sessão |

A `JWT_SIGNING_KEY` do `.env.example` é pública e só serve para rodar o projeto na própria máquina.
Para gerar outra no PowerShell:

```powershell
$bytes = [byte[]]::new(48); [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes); [Convert]::ToBase64String($bytes)
```

Limitações conhecidas:

- O registro informa quando um e-mail já tem conta. O login, não.
- Depois de sair, um token de acesso já emitido ainda vale até expirar.
- Quem repetir o e-mail de outra pessoa pode bloquear o login dela por 5 minutos.
- Não há recuperação de senha.

O contrato completo está na [spec](docs/specs/shared/auth.md).

### Saúde dos serviços

- `GET /health/live`: o processo da API está no ar.
- `GET /health/ready`: estado do PostgreSQL, do RabbitMQ e do consumidor de avisos.
  Sem o banco, responde 503; sem o broker ou o consumidor, 200 com `Degraded`.
- `docker compose ps` mostra a saúde de todos os serviços. `migrate` aplica as
  migrations e encerra; `docker compose ps -a` mostra seu código de saída.

### Trace de um pedido

Cada pedido gera um único trace: a requisição na API, a publicação, o processamento no Worker
e os avisos que voltam à API.

1. Copie o id do pedido, que aparece no endereço da tela de detalhe.
2. No [Jaeger](http://localhost:16686), escolha o serviço `orderflow-worker`.
3. Em **Attributes**, informe `messaging.message.conversation_id=<id do pedido>` e clique em
   **Find Traces**.

O trace fica completo alguns segundos depois de o pedido ser finalizado. Uma tentativa que falha
aparece com erro, e os logs da API e do Worker mostram o mesmo `TraceId`.

O Jaeger guarda os traces em memória: reiniciá-lo apaga o histórico. Sem ele, os pedidos
funcionam normalmente. Para desligar o tracing, deixe `OTEL_EXPORTER_OTLP_ENDPOINT` vazia no
`.env`.

### API de pedidos

| Método | Rota | Resultado |
| --- | --- | --- |
| POST | `/orders` | cria um pedido |
| GET | `/orders` | lista todos, do mais recente ao mais antigo, sem paginação |
| GET | `/orders/{id}` | detalha um pedido, com o histórico de status |

As três rotas exigem o token de acesso. No Scalar, execute o registro ou o login e informe o
`accessToken` recebido em **Authentication**. No PowerShell:

```powershell
$account = @{ name = 'Maria Silva'; email = 'maria@example.com'; password = 'uma senha de exemplo' } | ConvertTo-Json
$session = Invoke-RestMethod -Method Post http://localhost:8080/auth/register -ContentType 'application/json' -Body $account
$headers = @{ Authorization = "Bearer $($session.accessToken)" }

$body = @{ customer = 'Maria Silva'; product = 'Teclado'; amount = 199.90 } | ConvertTo-Json
$order = Invoke-RestMethod -Method Post http://localhost:8080/orders -Headers $headers -ContentType 'application/json' -Body $body
Invoke-RestMethod "http://localhost:8080/orders/$($order.id)" -Headers $headers
```

Se a conta já existir, troque `register` por `login`.

O JSON usa nomes em inglês; a interface os exibe em português:

| Enunciado | JSON |
| --- | --- |
| id | `id` |
| cliente | `customer` |
| produto | `product` |
| valor | `amount` |
| status | `status` |
| data_criacao | `createdAt` |
| Pendente, Processando, Finalizado | `Pending`, `Processing`, `Completed` |

Erros usam ProblemDetails com um `code` estável, como `validation_error` ou
`order_not_found`. O contrato completo está na
[spec](docs/specs/backend/orders-core.md).

### Problemas comuns

- **`required variable JWT_SIGNING_KEY is missing`:** o `.env` é anterior à autenticação. Copie as
  duas variáveis `JWT_` do `.env.example`.
- **Porta em uso:** altere a porta no `.env`. Ao mudar `API_PORT`, ajuste também
  `NEXT_PUBLIC_API_URL` e suba com `--build`, pois essa URL é incorporada ao
  front-end durante o build.
- **Front-end aberto, mas sem conectar à API:** confira se o endereço no
  navegador é igual a `WEB_ORIGIN`. Ao mudar `WEB_PORT`, ajuste também
  `WEB_ORIGIN`.
- **"Tempo real indisponível" com a API no ar:** a rede ou um proxy pode estar
  bloqueando WebSocket. A tela continua se atualizando por consultas.
- **Senha alterada no `.env` sem efeito:** PostgreSQL, RabbitMQ e pgAdmin só
  leem as credenciais ao criar seus volumes. `docker compose down -v` recria os
  volumes e **apaga todos os dados** da stack.

## Arquitetura

```mermaid
flowchart LR
    browser[Navegador<br/>telas do Next.js] -->|cria e consulta pedidos| api[Api]
    api -.->|aviso de mudança<br/>SignalR| browser
    api -.->|pergunta e totais<br/>só com chave de IA| openai[OpenAI]
    browser -->|registro, login e renovação<br/>da sessão| api
    api -->|pedido, histórico e outbox<br/>em uma transação| db[(PostgreSQL)]
    api -->|usuários e sessões| db
    db -->|mensagens pendentes| relay[Relay]
    relay -->|OrderCreated| queue[[Fila de pedidos]]
    relay -->|OrderStatusChanged| notifications[[Fila de avisos]]
    notifications --> api
    queue --> consumer[Consumidor]
    consumer -->|Processando, 5 s, Finalizado<br/>e eventos na outbox| db
    consumer -.->|falha temporária| retry[[Filas de retry]]
    retry -.->|após o intervalo| queue
    consumer -.->|falha definitiva| failed[[Fila de falhas]]
    subgraph worker [Worker]
        relay
        consumer
    end
    subgraph rabbit [RabbitMQ]
        queue
        retry
        failed
        notifications
    end
```

### Processamento de um pedido

1. A API grava o pedido, o histórico inicial e a mensagem `OrderCreated` na
   outbox, em uma única transação. Ela não depende do RabbitMQ.
2. O relay publica a mensagem e só a marca como publicada depois que o broker
   confirma.
3. O consumidor grava `Processing`, espera 5 segundos sem transação aberta e
   grava `Completed` junto com a conclusão da mensagem. Só então a reconhece.
4. Cada mudança de status grava também um evento na outbox. O relay o publica, a API o
   consome e avisa as telas, que releem o pedido por HTTP.

| Situação | O que acontece |
| --- | --- |
| Broker fora | os pedidos continuam sendo aceitos e são processados quando ele volta |
| Mensagem entregue mais de uma vez | a inbox e a versão do pedido impedem efeitos repetidos |
| Worker cai no meio | o broker entrega a mensagem de novo, e o pedido é retomado de onde parou |
| Falha temporária | até 5 tentativas, com intervalos de 5 s, 30 s, 2 min e 10 min |
| Falha definitiva ou tentativas esgotadas | a mensagem vai para a fila de falhas, e o pedido mantém o status |

A entrega é "pelo menos uma vez": mensagens podem se repetir, mas seus efeitos
não. Para processar com mais de um worker:

```powershell
docker compose up -d --scale worker=2
```

Para consultar as falhas, abra a fila `orderflow.order-processing.failed` no
painel do RabbitMQ e use **Get messages**, mantendo a opção de devolver a
mensagem à fila. Os headers `orderflow-failure-reason` e `orderflow-attempt`
informam o motivo e a tentativa. Se a mensagem derrubou o worker 20 vezes, quem
a move é o próprio broker, e o motivo aparece em `x-last-death-reason` como
`delivery_limit`. O reprocessamento é manual.

## Decisões técnicas

| ADR | Decisão |
| --- | --- |
| [0001](docs/adr/0001-executaveis-separados-com-nucleo-compartilhado.md) | Executáveis separados com um núcleo compartilhado |
| [0002](docs/adr/0002-rabbitmq-com-cliente-oficial.md) | RabbitMQ com o cliente oficial |
| [0003](docs/adr/0003-outbox-transacional-e-consumidor-idempotente.md) | Outbox transacional e consumidor idempotente |
| [0004](docs/adr/0004-signalr-com-fallback-por-polling.md) | SignalR com fallback por polling |
| [0005](docs/adr/0005-assistente-de-ia-com-ferramentas-fixas.md) | Assistente de IA com ferramentas fixas |
| [0006](docs/adr/0006-ambiente-de-execucao-com-docker-compose.md) | Ambiente de execução com Docker Compose |
| [0007](docs/adr/0007-contrato-http-de-pedidos.md) | Contrato HTTP de pedidos |
| [0008](docs/adr/0008-topologia-retry-e-relay.md) | Topologia de filas, retry e coordenação do relay |
| [0009](docs/adr/0009-cors-com-origem-unica.md) | Acesso do navegador à API com CORS de origem única |
| [0010](docs/adr/0010-base-do-front-end.md) | Base do front-end |
| [0011](docs/adr/0011-entrega-das-mudancas-de-status-ao-navegador.md) | Entrega das mudanças de status ao navegador |
| [0012](docs/adr/0012-tracing-com-opentelemetry-e-contexto-na-outbox.md) | Tracing com OpenTelemetry e contexto na outbox |
| [0013](docs/adr/0013-openai-como-provedor-do-assistente.md) | OpenAI como provedor do assistente |
| [0014](docs/adr/0014-autenticacao-com-jwt-e-refresh-token-rotacionado.md) | Autenticação com JWT e refresh token rotacionado |

### Testes e observabilidade

| Tecnologia | Por quê |
| --- | --- |
| OpenTelemetry e Jaeger | padrão aberto, com suporte nativo no ASP.NET Core, no Npgsql e no cliente RabbitMQ |
| Testcontainers | PostgreSQL e RabbitMQ reais, criados e descartados a cada execução |
| Golden tests | respostas, mensagens, avisos e OpenAPI comparados com arquivos aprovados à mão; o front-end valida seus contratos com eles |

### Autenticação e senhas

| Tecnologia | Por quê |
| --- | --- |
| `JwtBearer`, do ASP.NET Core | valida o token nas rotas e no hub, sem código próprio de criptografia |
| `PasswordHasher`, do ASP.NET Core | PBKDF2 com salt, e o custo gravado em cada hash permite aumentá-lo depois |

O Worker não participa: quem está autorizado é verificado só na API, e as mensagens não levam usuário.

### Assistente de IA

| Tecnologia | Por quê |
| --- | --- |
| OpenAI, modelo `gpt-5.4-mini` | modelo pequeno com suporte a ferramentas, que acertou as consultas na verificação; cada pergunta custa menos de US$ 0,001 |
| SDK oficial `OpenAI` | contratos, novas tentativas e cancelamento prontos, isolados em um adapter da API |

### Front-end

| Tecnologia | Por quê |
| --- | --- |
| Next.js e TypeScript | rotas, build e imagem de produção prontos, com tipos em todo o código |
| TanStack Query | cache, cancelamento e polling sem código próprio para isso |
| SignalR (`@microsoft/signalr`) | tempo real integrado ao ASP.NET Core; só notifica, e o polling é o fallback |
| React Hook Form e Zod | erros por campo, e as respostas da API também são validadas |
| Tailwind CSS e shadcn/ui | componentes acessíveis, com o código no repositório |
| Inter e JetBrains Mono (Fontsource) | fontes do design, instaladas com o `npm ci` e servidas pela própria aplicação |
| Vitest e Testing Library | testes rápidos de regras e componentes |
| Playwright e axe | fluxo real no navegador, em desktop e celular, e acessibilidade |

## Premissas

- "Tempo médio para aprovar" é medido de Pendente até Finalizado, pelo
  histórico de status, pois não existe status Aprovado.
- Datas gravadas em UTC; "hoje" e "este mês" calculados em
  `America/Sao_Paulo`.
- Sem chave de IA o sistema funciona; só o assistente fica desativado.

## Desenvolvimento e testes

Rodar o projeto só exige Docker. Para desenvolver, são necessários o SDK
.NET 10 e o Node 24.

Back-end, a partir de `backend/` (os testes de integração usam o Docker):

```powershell
dotnet build OrderFlow.slnx
dotnet test OrderFlow.slnx
dotnet format OrderFlow.slnx --verify-no-changes
```

Front-end, a partir de `web/`:

```powershell
npm ci
npm run format:check
npm run lint
npm run typecheck
npm run test
```

`npm run dev` e `npm run build` precisam de `NEXT_PUBLIC_API_URL`. Fora do
Docker, defina-a em `web/.env.local` (ignorado pelo Git):

```text
NEXT_PUBLIC_API_URL=http://localhost:8080
```

Os testes no navegador usam a stack em execução, criam usuários e pedidos nela e não os
apagam. Na primeira vez, instale o Chromium:

```powershell
npx playwright install chromium
npm run test:e2e
```

Dois deles esperam um token expirar de verdade e só rodam com uma API de tokens curtos:

```powershell
$env:JWT_LIFETIME_MINUTES = '1'; docker compose up -d --no-deps --wait api
$env:E2E_SHORT_TOKENS = 'true'; npx playwright test expiration
Remove-Item Env:JWT_LIFETIME_MINUTES, Env:E2E_SHORT_TOKENS; docker compose up -d --no-deps --wait api
```

O CI executa essas verificações e também sobe a stack completa.

## Assistente de IA (opcional)

O assistente responde perguntas em linguagem natural sobre os pedidos. Para ativá-lo, crie uma
chave na [plataforma da OpenAI](https://platform.openai.com/api-keys), coloque-a em
`AI_API_KEY`, no `.env`, e atualize a API:

```powershell
docker compose up -d api
```

O assistente aparece em um painel ao lado dos pedidos. Em janelas com menos de 1280px, ele fica em
uma gaveta, aberta pelo botão **Perguntar sobre os pedidos**. Sem chave, nada disso existe, e todo
o resto funciona igual.

O modelo só interpreta a pergunta e redige a resposta. Os números vêm de quatro consultas fixas,
executadas pela API no PostgreSQL; ele nunca escreve SQL:

| Consulta | Períodos | Exemplo |
| --- | --- | --- |
| Pedidos criados | hoje, este mês ou todos | Quantos pedidos temos hoje? |
| Pedidos por status | agora | Quantos pedidos estão pendentes? |
| Tempo médio de aprovação | hoje, este mês ou todos | Qual o tempo médio para aprovar os pedidos? |
| Valor total finalizado | hoje, este mês ou todos | Qual o valor total de pedidos finalizados este mês? |

- A tela mostra os dados consultados abaixo do texto. Se os dois divergirem, valem os dados.
- Uma pergunta fora dessas consultas, como a de um cliente ou a de ontem, recebe uma explicação do
  que pode ser perguntado.
- A OpenAI recebe a pergunta e os totais, nunca a lista de pedidos, clientes ou produtos.
- Cada pergunta é cobrada do dono da chave: em média, US$ 0,0008 na verificação. O limite é de 10 por minuto, somando todos os usuários.
- Se o assistente falhar, o log da API mostra o motivo, como `invalid_api_key` ou
  `insufficient_quota`.

Para usar outro modelo, informe `AI_MODEL`; o `gpt-6-luna`, por exemplo, tem preço menor, mas não
foi verificado aqui. O contrato e os limites estão na
[spec](docs/specs/shared/assistant.md).

## Estrutura do repositório

```text
backend/       solução .NET: núcleo OrderFlow.Core, executáveis Api,
               Worker e Migrator (src/) e testes (tests/)
web/           front-end Next.js e seus testes
docs/          enunciado, specs, ADRs e referência visual
compose.yaml   orquestração do ambiente
.env.example   variáveis de ambiente de exemplo
```
