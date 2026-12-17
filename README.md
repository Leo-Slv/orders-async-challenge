# OrderFlow

Sistema de pedidos com processamento assíncrono: a API registra o pedido, um
worker o processa via RabbitMQ e a tela acompanha o status.

Também é possível fazer perguntas sobre os pedidos a um assistente de IA, que é
opcional.

- [Demonstração](#demonstração)
- [Como rodar](#como-rodar)
- [Uso](#uso)
- [Arquitetura](#arquitetura)
- [Tecnologias e decisões](#tecnologias-e-decisões)
- [Requisitos do desafio](#requisitos-do-desafio)
- [Premissas e limitações](#premissas-e-limitações)
- [Desenvolvimento e testes](#desenvolvimento-e-testes)
- [Estrutura do repositório](#estrutura-do-repositório)

## Demonstração

**Lista de pedidos, com o assistente de IA.** Os status mudam sozinhos, e a resposta traz os dados
consultados no banco. O painel do assistente só aparece com uma chave de IA.

![Lista com dois pedidos em Processando e os demais Finalizados; ao lado, o assistente informa o valor total de pedidos finalizados no mês](docs/images/pedidos.png)

**Detalhe de um pedido.** A linha do tempo mostra quando cada status começou, com os 5 segundos de
processamento.

![Detalhe de um pedido finalizado, com os horários de Pendente, Processando e Finalizado](docs/images/detalhe.png)

**Trace do pedido acima, no Jaeger.** Da requisição na API aos avisos de mudança de status, passando
pelo relay e pelo worker. Veja [como encontrar um trace](#trace-de-um-pedido).

![Trace com 17 etapas da API e do worker, em 5,4 segundos](docs/images/trace.png)

**Filas no RabbitMQ, com vários pedidos criados de uma vez.** O worker processa 20 ao mesmo tempo
(*Unacked*), e os demais esperam (*Ready*). Há filas separadas para novas tentativas, falhas e avisos.

![Painel do RabbitMQ com sete filas; a de pedidos tem 20 mensagens em processamento e 20 em espera](docs/images/filas.png)

## Como rodar

Pré-requisitos: Git e Docker com Docker Compose 2.23.1 ou superior. Não é preciso ter .NET, Node
nem PostgreSQL.

1. Baixe o projeto, crie o `.env` e suba a stack:

   ```powershell
   git clone https://github.com/Leo-Slv/orders-async-challenge.git
   cd orders-async-challenge
   Copy-Item .env.example .env
   docker compose up --build
   ```

   No Linux ou macOS, use `cp .env.example .env`. A primeira subida demora mais, pois baixa as
   imagens e compila tudo. Os valores de exemplo já funcionam.

2. Em outro terminal, na mesma pasta, confira a stack. Ela está pronta quando todos os serviços
   aparecem como `healthy`:

   ```powershell
   docker compose ps
   ```

3. Abra <http://localhost:3000> e clique em **Criar conta**: não há usuário pronto nem confirmação
   por e-mail.
4. Clique em **Novo pedido**. Ele passa de Pendente a Processando e, 5 segundos depois, a
   Finalizado, sem recarregar a página.

O assistente de IA é opcional e exige uma chave: veja [como ativá-lo](#assistente-de-ia).

### Parar e recomeçar

| Comando | Efeito |
| --- | --- |
| `Ctrl+C` ou `docker compose stop` | para a stack |
| `docker compose down` | remove os containers e mantém os dados |
| `docker compose down -v` | remove também os volumes e **apaga todos os dados** |

Para subir de novo, use `docker compose up`.

### Endereços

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

### Problemas comuns

- **`required variable JWT_SIGNING_KEY is missing`:** o `.env` é anterior à autenticação. Copie as
  duas variáveis `JWT_` do `.env.example`.
- **Porta em uso, ou `ports are not available` no Windows:** o segundo erro também ocorre quando o
  Windows reserva a porta para si, mesmo sem nenhum programa nela. Nos dois casos, altere a porta no `.env`. Ao mudar `API_PORT`, ajuste também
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

## Uso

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

O contrato completo está na [spec](docs/specs/shared/auth.md).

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

### Assistente de IA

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

## Arquitetura

### Componentes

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

### Estados de um pedido

```mermaid
stateDiagram-v2
    state "Pendente" as Pending
    state "Processando" as Processing
    state "Finalizado" as Completed
    [*] --> Pending: POST /orders
    Pending --> Processing: worker recebe a mensagem
    Processing --> Completed: após 5 segundos
    Completed --> [*]
```

Não há outra transição: o domínio recusa pular, repetir ou voltar um status.

### Processamento de um pedido

```mermaid
sequenceDiagram
    actor U as Navegador
    participant A as Api
    participant D as PostgreSQL
    participant W as Worker
    participant R as RabbitMQ
    U->>A: POST /orders
    A->>D: pedido, histórico e OrderCreated na outbox (uma transação)
    A-->>U: 201, Pendente
    W->>D: relay lê a outbox
    W->>R: publica OrderCreated
    R-->>W: confirma a publicação
    W->>D: marca como publicada
    R->>W: entrega OrderCreated
    W->>D: Processando e evento na outbox
    Note over W: espera 5 segundos, sem transação aberta
    W->>D: Finalizado, evento na outbox e inbox concluída
    W-->>R: ack
    Note over A,R: a cada mudança de status
    W->>R: relay publica OrderStatusChanged
    R->>A: entrega o aviso
    A-->>U: aviso por SignalR
    U->>A: GET dos dados atualizados
```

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

## Tecnologias e decisões

### Back-end e mensageria

| Tecnologia | Por quê | Alternativa descartada |
| --- | --- | --- |
| .NET 10 e ASP.NET Core | exigido pelo desafio; API, worker e migrator são executáveis separados sobre um núcleo comum | um executável com modos: todo processo carregaria as dependências dos outros |
| PostgreSQL 17 | exigido pelo desafio; guarda também a outbox e a inbox, na mesma transação do pedido | banco por serviço: traria sincronização sem necessidade |
| EF Core com Npgsql | mapeamento, migrations e controle de concorrência prontos; SQL explícito só onde é preciso, como no `SKIP LOCKED` do relay | SQL manual em tudo: mais código para manter |
| RabbitMQ, com o cliente oficial | filas com confirmação, reentrega, retry com intervalo e fila de falhas, além de painel próprio; é o que este fluxo pede | MassTransit ou NServiceBus: esconderiam a confiabilidade que o desafio avalia e somariam um framework |
| ProblemDetails, OpenAPI e Scalar | erros padronizados e documentação gerada do código | |

### Infraestrutura

| Tecnologia | Por quê | Alternativa descartada |
| --- | --- | --- |
| Docker Compose | sobe tudo com um comando, na ordem certa, e o CI usa o mesmo arquivo | Kubernetes: complexidade sem ganho em uma máquina |
| Serviço `migrate` | aplica as migrations uma vez, antes da API e do worker | migrations ao iniciar a API: várias instâncias as disputariam |
| pgAdmin | administração do banco, já com o servidor registrado | |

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

Para a estilização, foi descartada uma biblioteca de componentes fechada: menos código no
repositório, mas menos controle sobre a marcação e a acessibilidade.

### Assistente de IA: escolhas

| Tecnologia | Por quê |
| --- | --- |
| OpenAI, modelo `gpt-5.4-mini` | modelo pequeno com suporte a ferramentas, que acertou as consultas na verificação; cada pergunta custa menos de US$ 0,001 |
| SDK oficial `OpenAI` | contratos, novas tentativas e cancelamento prontos, isolados em um adapter da API |

Alternativa descartada: SQL escrito pelo modelo. Responderia a mais perguntas, mas executaria no
banco um texto não confiável.

### Autenticação e senhas

| Tecnologia | Por quê |
| --- | --- |
| `JwtBearer`, do ASP.NET Core | valida o token nas rotas e no hub, sem código próprio de criptografia |
| `PasswordHasher`, do ASP.NET Core | PBKDF2 com salt, e o custo gravado em cada hash permite aumentá-lo depois |

O Worker não participa: quem está autorizado é verificado só na API, e as mensagens não levam usuário.

### Testes e observabilidade

| Tecnologia | Por quê |
| --- | --- |
| OpenTelemetry e Jaeger | padrão aberto, com suporte nativo no ASP.NET Core, no Npgsql e no cliente RabbitMQ |
| Testcontainers | PostgreSQL e RabbitMQ reais, criados e descartados a cada execução |
| Golden tests | respostas, mensagens, avisos e OpenAPI comparados com arquivos aprovados à mão; o front-end valida seus contratos com eles |

### Registros de decisão (ADRs)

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

## Requisitos do desafio

Cada item do [enunciado](docs/challenge.md), como foi atendido e onde conferir.

**Tecnologias obrigatórias**

| Requisito | Como foi atendido | Evidência |
| --- | --- | --- |
| Back-end em .NET | .NET 10 | [global.json](backend/global.json) |
| Front-end em React ou Next.js | Next.js | [package.json](web/package.json) |
| PostgreSQL | PostgreSQL 17 | [compose.yaml](compose.yaml) |

**API e regras de negócio**

| Requisito | Como foi atendido | Evidência |
| --- | --- | --- |
| `POST /orders` | valida, grava e responde 201 com o pedido | [OrdersController.cs](backend/src/OrderFlow.Api/Modules/Orders/Presentation/OrdersController.cs), [CreateOrderTests.cs](backend/tests/OrderFlow.IntegrationTests/Orders/CreateOrderTests.cs) |
| `GET /orders` e `GET /orders/{id}` | lista todos; o detalhe inclui o histórico | [OrdersController.cs](backend/src/OrderFlow.Api/Modules/Orders/Presentation/OrdersController.cs), [ReadOrdersTests.cs](backend/tests/OrderFlow.IntegrationTests/Orders/ReadOrdersTests.cs) |
| Atributos do pedido | id, cliente, produto, valor, status e data de criação, com nomes em inglês no JSON | [Order.cs](backend/src/OrderFlow.Core/Modules/Orders/Domain/Order.cs), [Order_details.json](backend/tests/OrderFlow.IntegrationTests/Orders/Goldens/Order_details.json) |
| Três status, em sequência obrigatória | o domínio recusa qualquer outra transição, e a versão do pedido barra a concorrência | [Order.cs](backend/src/OrderFlow.Core/Modules/Orders/Domain/Order.cs), [OrderTests.cs](backend/tests/OrderFlow.UnitTests/Orders/OrderTests.cs), [OrderConcurrencyTests.cs](backend/tests/OrderFlow.IntegrationTests/Orders/OrderConcurrencyTests.cs) |
| Persistir e publicar ao criar | pedido, histórico e mensagem em uma transação; o relay publica em seguida | [CreateOrderUseCase.cs](backend/src/OrderFlow.Core/Modules/Orders/Application/CreateOrderUseCase.cs), [OrderAtomicityTests.cs](backend/tests/OrderFlow.IntegrationTests/Orders/OrderAtomicityTests.cs) |
| Worker: Processando e, após 5 segundos, Finalizado | consumidor em um executável próprio | [OrderCreatedHandler.cs](backend/src/OrderFlow.Worker/OrderCreatedHandler.cs), [OrderFlowTests.cs](backend/tests/OrderFlow.IntegrationTests/Worker/OrderFlowTests.cs) |
| Consumidor idempotente | inbox por `MessageId` e retomada de onde parou | [OrdersInbox.cs](backend/src/OrderFlow.Core/Modules/Orders/Infrastructure/Persistence/OrdersInbox.cs), [RecoveryTests.cs](backend/tests/OrderFlow.IntegrationTests/Worker/RecoveryTests.cs), [OrderFlowTests.cs](backend/tests/OrderFlow.IntegrationTests/Worker/OrderFlowTests.cs) |
| `CorrelationId` = `OrderId` e `EventType` = `OrderCreated` | no envelope de cada mensagem | [MessageEnvelope.cs](backend/src/OrderFlow.Core/Modules/Messaging/Infrastructure/RabbitMq/MessageEnvelope.cs), [Order_created_envelope.json](backend/tests/OrderFlow.IntegrationTests/Orders/Goldens/Order_created_envelope.json) |
| Health checks da API, do banco e da mensageria | `/health/live` e `/health/ready` | [HealthEndpoints.cs](backend/src/OrderFlow.Api/Health/HealthEndpoints.cs), [HealthEndpointsTests.cs](backend/tests/OrderFlow.IntegrationTests/Api/HealthEndpointsTests.cs) |

**Front-end**

| Requisito | Como foi atendido | Evidência |
| --- | --- | --- |
| Tabela responsiva | colunas secundárias vão para a primeira célula quando falta espaço | [orders-table.tsx](web/src/features/orders/components/orders-table.tsx), [layout.spec.ts](web/e2e/layout.spec.ts) |
| Formulário de criação | modal com erros por campo | [create-order-dialog.tsx](web/src/features/orders/components/create-order-dialog.tsx), [order-flow.spec.ts](web/e2e/order-flow.spec.ts) |
| Detalhes do pedido | dados e linha do tempo | [order-view.tsx](web/src/features/orders/components/order-view.tsx), [order-flow.spec.ts](web/e2e/order-flow.spec.ts) |
| Feedback visual das mudanças de status | cor, ícone, destaque animado e anúncio a leitores de tela | [status-badge.tsx](web/src/features/orders/components/status-badge.tsx), [status-announcer.tsx](web/src/features/orders/components/status-announcer.tsx), [order-flow.spec.ts](web/e2e/order-flow.spec.ts) |

**Infraestrutura**

| Requisito | Como foi atendido | Evidência |
| --- | --- | --- |
| Ambiente completo com um comando | `docker compose up --build`, com pgAdmin | [compose.yaml](compose.yaml), [ci.yml](.github/workflows/ci.yml) |
| Variáveis sensíveis fora do código | lidas do `.env`, que não é versionado | [.env.example](.env.example), [.gitignore](.gitignore) |
| Migrations automáticas | o serviço `migrate` as aplica antes da API e do worker | [Program.cs](backend/src/OrderFlow.Migrator/Program.cs), [MigratorTests.cs](backend/tests/OrderFlow.IntegrationTests/Migrator/MigratorTests.cs), [compose.yaml](compose.yaml) |
| Healthchecks na orquestração | em todos os serviços contínuos, com `depends_on` por condição | [compose.yaml](compose.yaml) |

**Módulo opcional e diferenciais**

| Requisito | Como foi atendido | Evidência |
| --- | --- | --- |
| Perguntas com LLM (+5) | o modelo escolhe entre consultas fixas e responde com dados reais; exige uma chave | [AskQuestionUseCase.cs](backend/src/OrderFlow.Core/Modules/Assistant/Application/AskQuestionUseCase.cs), [AssistantTests.cs](backend/tests/OrderFlow.IntegrationTests/Assistant/AssistantTests.cs) |
| Outbox (+3) | publicação com confirmação do broker, segura com várias instâncias | [OutboxRelay.cs](backend/src/OrderFlow.Core/Modules/Messaging/Infrastructure/Outbox/OutboxRelay.cs), [OutboxRelayTests.cs](backend/tests/OrderFlow.IntegrationTests/Worker/OutboxRelayTests.cs) |
| Histórico de status (+3) | estado inicial e cada transição, com horário | [OrderStatusChange.cs](backend/src/OrderFlow.Core/Modules/Orders/Domain/OrderStatusChange.cs), [status-timeline.tsx](web/src/features/orders/components/status-timeline.tsx) |
| Tempo real com fallback (+3) | SignalR; sem ele, polling | [OrdersHub.cs](backend/src/OrderFlow.Api/Modules/Orders/Presentation/Realtime/OrdersHub.cs), [realtime.spec.ts](web/e2e/realtime.spec.ts) |
| Testes de integração reais (+1) | PostgreSQL e RabbitMQ descartáveis, com Testcontainers | [PostgresServer.cs](backend/tests/OrderFlow.IntegrationTests/Orders/PostgresServer.cs), [RabbitMqServer.cs](backend/tests/OrderFlow.IntegrationTests/Messaging/RabbitMqServer.cs) |
| Tracing ponta a ponta (+2) | um único trace, da requisição aos avisos | [MessagingTracing.cs](backend/src/OrderFlow.Core/Modules/Messaging/Infrastructure/MessagingTracing.cs), [TracingTests.cs](backend/tests/OrderFlow.IntegrationTests/Tracing/TracingTests.cs) |
| Golden tests (+2) | contratos comparados com arquivos aprovados à mão | [OrdersGoldenTests.cs](backend/tests/OrderFlow.IntegrationTests/Orders/OrdersGoldenTests.cs) |

**Entrega**

| Requisito | Como foi atendido | Evidência |
| --- | --- | --- |
| Código-fonte completo | back-end, front-end, testes e infraestrutura neste repositório | [Estrutura](#estrutura-do-repositório) |
| README, justificativas e diagramas | este documento | [Como rodar](#como-rodar), [Tecnologias](#tecnologias-e-decisões), [Arquitetura](#arquitetura) |
| Exemplo das variáveis de ambiente | valores fictícios, com comentários | [.env.example](.env.example) |

Além do enunciado, o projeto tem registro e login. O motivo está no
[ADR 0014](docs/adr/0014-autenticacao-com-jwt-e-refresh-token-rotacionado.md).

## Premissas e limitações

### Premissas

- "Tempo médio para aprovar" é medido de Pendente até Finalizado, pelo
  histórico de status, pois não existe status Aprovado.
- Datas gravadas em UTC; "hoje" e "este mês" calculados em
  `America/Sao_Paulo`.
- Sem chave de IA o sistema funciona; só o assistente fica desativado.

### Limitações conhecidas

Processamento e tempo real:

- Com o RabbitMQ fora, a conexão com a tela continua ativa, mas os avisos não chegam.
  Uma mudança pode então levar cerca de 30 segundos para aparecer.
- Medido na stack local, sem outras cargas, da mudança gravada até a tela: mediana de 0,6 s
  e máximo de 1,1 s em 20 mudanças. O relay consulta a outbox a cada segundo, e um disco
  muito disputado aumenta esse tempo.
- Os avisos e os limites de login e de perguntas supõem uma única instância da API.
- A entrega é "pelo menos uma vez". Esgotadas as tentativas, a mensagem vai para a fila de falhas, o
  pedido mantém o status e o reprocessamento é manual.
- O Jaeger guarda os traces em memória.

Telas:

- A lista não tem paginação. Com 1.000 pedidos, ela aparece em menos de 1 segundo em
  um computador comum, mas a rolagem pode engasgar em aparelhos lentos enquanto
  centenas deles estiverem em andamento.
- Os testes no navegador usam o Chromium, também no perfil de celular. O Safari não
  foi verificado.
- Um endereço com codificação inválida, como `/orders/%E0%A4%A`, recebe o erro 500
  padrão do Next.js, e não a tela de pedido não encontrado.

Autenticação:

- O registro informa quando um e-mail já tem conta. O login, não.
- Depois de sair, um token de acesso já emitido ainda vale até expirar.
- Quem repetir o e-mail de outra pessoa pode bloquear o login dela por 5 minutos.
- Não há recuperação de senha.
- Todo usuário vê todos os pedidos.

Assistente:

- Responde só às quatro consultas fixas, e cada pergunta é cobrada do dono da chave.

Ambiente:

- O Compose é para uso local: sem HTTPS e com senhas de exemplo públicas.
- O CI sobe a stack no Linux, e o desenvolvimento foi feito no Windows. O macOS não foi verificado.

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

## Estrutura do repositório

```text
backend/       solução .NET: núcleo OrderFlow.Core, executáveis Api,
               Worker e Migrator (src/) e testes (tests/)
web/           front-end Next.js e seus testes
docs/          enunciado, specs, ADRs, referência visual e capturas de tela
compose.yaml   orquestração do ambiente
.env.example   variáveis de ambiente de exemplo
```
