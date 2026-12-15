# Fase 1: fundação

Status: aprovada em 2026-12-15.
Plano: [foundation-implementation-plan.md](foundation-implementation-plan.md).

## O que

Um esqueleto executável do OrderFlow: a partir de um clone limpo, e só com o
Docker instalado, dois comandos sobem toda a stack saudável.

```powershell
Copy-Item .env.example .env
docker compose up --build
```

A fase entrega a solução .NET, o projeto Next.js, as imagens, o Compose, os
health checks e o CI. Não entrega nenhuma funcionalidade de pedidos.

## Por quê

- O enunciado pede ambiente orquestrado com um comando, migrations
  automáticas, healthchecks na orquestração e health checks de API, banco e
  mensageria. São a base das demais fases.
- Problemas de ambiente (portas, ordem de inicialização, variáveis, fim de
  linha) são mais baratos de resolver antes de existir regra de negócio.
- O CI desde o início impede que o clone limpo deixe de funcionar sem que
  ninguém perceba.

## Escopo

### Serviços

| Serviço | Papel nesta fase | Porta no host |
| --- | --- | --- |
| postgres | banco da aplicação | 5433 |
| rabbitmq | broker, ainda sem exchanges ou filas | 5672 e 15672 (painel) |
| migrate | aplica as migrations e encerra | nenhuma |
| api | health checks, OpenAPI e Scalar | 8080 |
| worker | somente health checks | nenhuma |
| web | página inicial mínima | 3000 |
| pgadmin | administração do banco, com o servidor registrado | 5050 |
| jaeger | no ar, ainda sem receber traces | 16686 |

Todas as portas são configuráveis no `.env` e publicadas somente em
`127.0.0.1`, pois as credenciais de exemplo são públicas.

### Inicialização

- `migrate` só inicia com o PostgreSQL pronto para conexões TCP.
- `api` e `worker` só iniciam depois que `migrate` termina com sucesso.
  Falha em `migrate` impede os dois.
- `api` e `worker` iniciam mesmo com o RabbitMQ fora e se recuperam sozinhos
  quando ele volta.
- `web` não depende da saúde da API para iniciar.
- Subir a stack novamente, com volumes existentes, também funciona e não
  reaplica migrations.
- Sem `.env`, o Compose falha com uma mensagem que indica a variável ausente.

### Health checks

| Serviço | Rota | PostgreSQL fora | RabbitMQ fora |
| --- | --- | --- | --- |
| api | `GET /health/live` | 200 | 200 |
| api | `GET /health/ready` | 503 `Unhealthy` | 200 `Degraded` |
| worker | `GET /health/live` | 200 | 200 |
| worker | `GET /health/ready` | 503 `Unhealthy` | 503 `Unhealthy` |

- `live` verifica só o processo, sem dependências.
- O broker fora deixa o Worker `Unhealthy` porque ele não tem trabalho
  possível sem mensagens. A API continua capaz de aceitar pedidos.
- O estado do consumidor entra no `ready` do Worker quando o consumidor
  existir.
- Cada resposta volta em até 5 segundos, mesmo com as dependências fora.
- A resposta é JSON com o estado geral e o de cada verificação, sem mensagens
  de exceção, endereços ou credenciais:

```json
{
  "status": "Degraded",
  "checks": [
    { "name": "postgres", "status": "Healthy" },
    { "name": "rabbitmq", "status": "Degraded" }
  ]
}
```

### Migrations

A fase cria o `OrdersDbContext` sem entidades e uma migration inicial que cria
apenas o schema `orders`. Isso comprova o caminho completo (Core, Migrator,
Compose) sem antecipar tabelas. O `migrate` encerra com código 0 em caso de
sucesso e diferente de 0 em caso de falha.

### Front-end

Uma página em pt-BR com o nome do sistema e um link para a documentação da
API, montado com `NEXT_PUBLIC_API_URL`. O link comprova que a URL pública
chega ao build. A página não chama a API.

### Integração contínua

O CI roda em pull requests e em push na `main`: build, formatação e testes do back-end;
formatação, lint, typecheck, testes e build do front-end; e build das imagens
seguido da subida da stack a partir do checkout, com verificação das rotas.

### Configuração

- Variáveis sensíveis vêm só do `.env`; nenhuma vai para imagens.
- Cada serviço recebe só as variáveis que usa.
- Mudanças no `.env.example`, que hoje impediriam o critério da fase:
  - `POSTGRES_PORT` passa de 5432 para 5433: a porta 5432 é comumente ocupada
    por um PostgreSQL instalado na máquina.
  - `PGADMIN_DEFAULT_EMAIL` passa para `admin@example.com`: o pgAdmin recusa
    domínios `.local` e encerra o container.
- As variáveis de IA, tracing e `WEB_ORIGIN` ficam no arquivo, marcadas como
  ainda não utilizadas.

## Fora do escopo

- Entidades, tabelas, endpoints ou telas de pedidos.
- Exchanges, filas, consumidores, outbox, relay e inbox.
- SignalR, CORS, cliente HTTP do front-end e assistente de IA.
- Instrumentação OpenTelemetry: o Jaeger sobe, mas só recebe traces na fase
  que tiver um fluxo para rastrear.
- shadcn/ui, TanStack Query, React Hook Form, Zod e Playwright: entram quando
  houver uso concreto.
- Golden tests, deploy e publicação de imagens.

## Critérios de aceitação

1. Em um clone limpo, com `.env` copiado do exemplo e sem volumes anteriores,
   `docker compose up --build` deixa os sete serviços contínuos `healthy` e
   `migrate` encerrado com código 0.
2. Uma segunda subida, com os volumes existentes, tem o mesmo resultado.
3. Web, Scalar, pgAdmin, painel do RabbitMQ e Jaeger abrem no navegador nas
   portas documentadas.
4. O pgAdmin lista o servidor do OrderFlow e conecta com a senha do `.env`.
5. O banco contém o schema `orders` e o registro da migration inicial.
6. As rotas de saúde respondem conforme a tabela, com dependências reais
   paradas e depois restabelecidas, sem reiniciar api ou worker.
7. A API e o Worker iniciam com o RabbitMQ parado.
8. `migrate` encerra com código diferente de 0 sem banco acessível, e nesse
   caso api e worker não iniciam.
9. `docker compose up -d --scale worker=2` mantém dois workers saudáveis.
10. Testes de arquitetura falham se o Core referenciar um executável ou se um
    executável referenciar outro.
11. Build, testes, formatação, lint e typecheck passam localmente e no CI. A
    execução no CI depende de autorização de push.
12. Nenhum segredo em arquivos versionados, imagens ou respostas de saúde.

## Decisões para aprovação

Aprovar a spec aprova as recomendações abaixo.

| # | Questão | Recomendação | Alternativa |
| --- | --- | --- | --- |
| 1 | Migration sem tabelas | criar só o schema `orders` | Migrator sem migrations até a fase de pedidos |
| 2 | Porta do PostgreSQL no host | 5433 | manter 5432 e exigir ajuste de quem tem conflito |
| 3 | Worker com o broker fora | `Unhealthy` (503) | `Degraded` (200), como na API |
| 4 | Senha do servidor no pgAdmin | pedida na primeira conexão | gravá-la em arquivo dentro do container |
| 5 | OpenTelemetry | fase posterior | configurar já a exportação, ainda sem fluxo útil |
| 6 | CI | também sobe a stack | apenas construir as imagens |
