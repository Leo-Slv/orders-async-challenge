# Fase 6: qualidade e observabilidade — plano de implementação

Status: aprovado em 2026-12-16.
Spec: [quality.md](quality.md).
Branch: `phase/6-quality`, a partir de `main` com a fase 5 integrada.

## ADR

Escrito pelo agente principal:

- **ADR 0012: tracing com OpenTelemetry e contexto na outbox.** Contexto gravado com a mensagem,
  relação de pai e filho, instrumentação nativa do RabbitMQ.Client, exportação OTLP opcional e
  ausência de métricas. Complementa os ADRs 0002, 0003 e 0008, que continuam válidos.

## Dependências novas

Versões conferidas no NuGet em 2026-12-16. O front-end não recebe pacotes.

| Pacote | Versão | Projeto | Uso |
| --- | --- | --- | --- |
| `OpenTelemetry.Extensions.Hosting` | 1.22.0 | Core | registro e encerramento junto com o host |
| `OpenTelemetry.Exporter.OpenTelemetryProtocol` | 1.22.0 | Core | envio ao Jaeger |
| `Npgsql.OpenTelemetry` | 10.0.4 | Core | spans de SQL; mesma versão do Npgsql em uso |
| `OpenTelemetry.Instrumentation.AspNetCore` | 1.21.0 | Api | spans HTTP |

`RabbitMQ.Client.OpenTelemetry` não entra: só há versões RC, e o cliente 7.3.0 já cria os spans
e propaga o `traceparent`. Basta registrar suas fontes.

## Decisões técnicas

### Contexto na outbox

- Nova coluna `trace_parent`, `varchar(55)`, opcional, em `orders.outbox_messages`. Linhas
  existentes ficam nulas.
- `OrdersOutbox.Enqueue` grava o contexto da atividade atual. Domínio e casos de uso não mudam.
- `tracestate` não é gravado: não o usamos, e seu conteúdo viria de fora.

### Mensagens

- O relay abre um span próprio por mensagem, da fonte `OrderFlow.Messaging`, com o contexto da
  outbox como pai. Sem ele, os spans do cliente não teriam ligação com a requisição.
- Publicação e entrega vêm das fontes `RabbitMQ.Client.Publisher` e
  `RabbitMQ.Client.Subscriber`. No cliente 7.3.0, quem publica já é o pai de quem consome, por
  padrão. A fonte de conexões não é registrada.
- `QueueConsumer` trata as próprias falhas, e o cliente não as vê. Por isso ele marca o span da
  entrega com erro e o tipo da exceção, sem a mensagem. Interrupção por encerramento não é erro.
- As cópias para retry e falhas são novas publicações e continuam o mesmo trace.

### Registro

- `Shared/Tracing` no Core tem a parte comum: nome do serviço, fontes, Npgsql e exportação. Cada
  executável a chama no `Program.cs`; a Api acrescenta o ASP.NET Core, que o Core não pode
  referenciar.
- Sem endpoint configurado, nada é registrado.
- O filtro do Npgsql descarta comandos sem atividade atual, o que elimina a busca periódica do
  relay. Na Api, o filtro HTTP descarta `/health` e `/hubs`, junto com o SQL que eles geram.
- As regras de arquitetura passam a proibir `OpenTelemetry` em Domain e Application.

### Logs

Escopos do console habilitados no `appsettings.json` da Api e do Worker. O ASP.NET Core já
coloca o `TraceId` neles.

### Compose

`api` e `worker` recebem `OTEL_EXPORTER_OTLP_ENDPOINT`, com vazio permitido. Nenhum dos dois
espera pelo Jaeger. Portas e imagens não mudam.

### Consulta ao Jaeger nos testes

Verificado com a imagem da stack, em 2026-12-16: a busca antiga, `/api/traces?service=...`,
responde 404 na versão 2.23. O teste usa `/api/v3/traces` com `query.attributes`, que encontrou
um trace pelo `messaging.message.conversation_id`.

## Arquivos e responsáveis

### backend-engineer

| Arquivo (em `backend/`) | Conteúdo |
| --- | --- |
| `src/OrderFlow.Core/Modules/Orders/Infrastructure/Persistence/OrdersOutbox.cs` | captura do contexto |
| `src/OrderFlow.Core/Modules/Orders/Infrastructure/Persistence/Configurations/OutboxMessageConfiguration.cs`, `Migrations/` | coluna nova |
| `src/OrderFlow.Core/Shared/Postgres/PostgresDependencyInjection.cs` | filtro dos comandos |
| `src/OrderFlow.Api/Program.cs`, `OrderFlow.Api.csproj`, `appsettings.json` | registro, filtro HTTP e logs |
| `tests/OrderFlow.IntegrationTests/Orders/` | contexto gravado e golden do OpenAPI |
| `tests/OrderFlow.IntegrationTests/Migrator/OrdersMigrationTests.cs` | banco da fase 5 com mensagem pendente |
| `tests/OrderFlow.ArchitectureTests/LayerRules.cs` | regra do OpenTelemetry |

### messaging-engineer

| Arquivo (em `backend/`, salvo indicação) | Conteúdo |
| --- | --- |
| `Directory.Packages.props`, `OrderFlow.Core.csproj`, `OrderFlow.IntegrationTests.csproj` | pacotes |
| `src/OrderFlow.Core/Shared/Tracing/` | registro comum |
| `src/OrderFlow.Core/Modules/Messaging/Contracts/OutboxMessage.cs` | contexto da mensagem |
| `src/OrderFlow.Core/Modules/Messaging/Infrastructure/Outbox/OutboxRelay.cs` | span do relay |
| `src/OrderFlow.Core/Modules/Messaging/Infrastructure/RabbitMq/QueueConsumer.cs` | erro no span da entrega |
| `src/OrderFlow.Worker/Program.cs`, `appsettings.json` | registro e logs |
| `tests/OrderFlow.UnitTests/Messaging/`, `tests/OrderFlow.IntegrationTests/Tracing/` | testes do trace |
| `tests/OrderFlow.IntegrationTests/Realtime/` | golden do aviso |
| `tests/OrderFlow.IntegrationTests/Worker/RetryTests.cs` | `traceparent` válido no teste atual |
| `compose.yaml`, `.env.example` (raiz) | variável da Api e do Worker |

### frontend-engineer

| Arquivo (em `web/`) | Conteúdo |
| --- | --- |
| `e2e/tracing.spec.ts` | pedido criado na tela até o trace no Jaeger |
| `src/features/orders/schemas/order-status-changed.spec.ts` | schema contra o golden do aviso |

### Agente principal

| Arquivo | Conteúdo |
| --- | --- |
| `docs/adr/0012-*.md` | decisão acima |
| `backend/CLAUDE.md` | observabilidade conforme as decisões 2 e 3 |
| `.github/workflows/ci.yml` | pedido processado com o Jaeger parado |
| `README.md` | como ver o trace de um pedido, variável e limitações |

O teste do trace entra no CI sem passo novo, pois o job da stack já executa o Playwright.

## Etapas

1. Registro comum, pacotes, coluna e migration.
2. Contexto na outbox, span do relay e erro na entrega, com testes unitários e de integração.
3. Registro na Api e no Worker, filtros, logs e Compose.
4. Golden files novos e o teste do schema no front-end.
5. Playwright contra a stack, com inspeção do trace na interface do Jaeger.
6. ADR, guia, CI e README.
7. Verificação em clone limpo, em projeto Compose próprio, com Jaeger e broker parados.
8. **quality-reviewer:** revisão independente; correções e nova revisão, se necessário.
9. Apresentação do resultado e pedido de autorização de commit.

As etapas são sequenciais e pequenas, e quase todas tocam os mesmos arquivos. Proponho que o
agente principal as execute diretamente, seguindo os guias de cada área, e delegue só a revisão.
É uma exceção à delegação do `CLAUDE.md`, que economiza a recarga de contexto por três agentes.

## Testes

| Critério da spec | Evidência |
| --- | --- |
| 1 e 2 | Playwright com consulta ao Jaeger real: um só trace, dois serviços, spans esperados e nenhum pai ausente. Integração: hierarquia dos spans com API, Worker, PostgreSQL e RabbitMQ reais |
| 3 | integração: pedido criado com o broker parado e processado após a volta |
| 4 | integração: handler que falha e depois conclui |
| 5 | integração: `traceparent` ausente e inválido |
| 6 | integração: mensagem gravada no schema da fase 5, migrada e publicada |
| 7 | CI: pedido concluído com o Jaeger parado; integração: suítes atuais, que rodam sem endpoint, e valor inválido |
| 8 | integração: nenhum span após health checks, conexão ao hub e Worker ocioso |
| 9 | integração: busca dos valores do pedido, da senha e da mensagem de exceção em todos os spans |
| 10 | golden tests no back-end e Vitest no front-end |
| 11 | suítes completas e CI |

- Nos testes de integração, API e Worker rodam no mesmo processo. Eles comprovam a hierarquia;
  os dois serviços distintos só são comprovados na stack.
- O teste do Playwright não usa página em celular: roda só no perfil desktop.

## Riscos

| Risco | Tratamento |
| --- | --- |
| As fontes de spans são globais no processo: um teste com tracing afeta os que rodam em paralelo | cada teste filtra pelo próprio `TraceId`; o do critério 8 roda isolado |
| `RetryTests` usa `traceparent = "original"`, que o cliente substitui quando há tracing ativo | passa a usar um valor válido e a conferir o `TraceId`, que é o que deve ser preservado |
| Spans de abertura de conexão do Npgsql não passam pelo filtro de comandos | conferir no teste do critério 8; se aparecerem, desligar com `EnablePhysicalOpenTracing(false)` |
| Os spans chegam ao Jaeger em lotes, com alguns segundos de atraso | o teste espera pelo trace completo, com limite de tempo |
| O golden do OpenAPI muda ao atualizar o ASP.NET Core | a versão é fixa, e a diferença é revisada à mão |
| Um Worker da fase 5 junto com um da 6 publica sem contexto | o pedido é processado, com trace separado; só ocorre durante uma atualização |
| Quem chama a API pode enviar seu próprio `traceparent` | aceito: o trace continua o de quem chamou; o valor só é usado para correlação |

## Ajustes na implementação

- `OpenTelemetry.Exporter.InMemory` não foi necessário: os testes usam um gravador próprio, seguro
  com API e Worker no mesmo processo.
- Os testes de tracing rodam todos isolados dos demais. Por isso `RetryTests` não mudou.
- Só um `traceparent` no formato W3C é gravado na outbox. Um header inválido poderia gerar um id
  maior que a coluna e impedir a criação do pedido.

## Dependências externas

Acesso ao NuGet. Para apenas rodar o projeto, o Docker continua bastando.
