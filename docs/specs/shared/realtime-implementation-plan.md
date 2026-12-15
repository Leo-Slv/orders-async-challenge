# Fase 5: status em tempo real — plano de implementação

Status: aprovado em 2026-12-15.
Spec: [realtime.md](realtime.md).
Branch: `phase/5-realtime`, a partir de `origin/main` com a fase 4 integrada.

## ADR

Escrito pelo agente principal:

- **ADR 0011: entrega das mudanças de status ao navegador.** Evento e fila de avisos, hub só
  com WebSocket, verificação de origem e conferência a cada 30 segundos. Fecha os detalhes que
  o ADR 0004 deixou em aberto e complementa os ADRs 0008 (nova fila) e 0009 (origem em
  WebSockets). Os três continuam válidos.

## Dependências novas

Versões conferidas no npm e no NuGet em 2026-12-15.

| Pacote | Versão | Uso |
| --- | --- | --- |
| `@microsoft/signalr` (web) | 10.0.11 | cliente do hub; linha 10, a mesma do servidor, e não a 11, a mais recente |
| `Microsoft.AspNetCore.SignalR.Client` (só testes) | 10.0.16 | conectar ao hub real nos testes de integração |

No servidor, o SignalR já faz parte do ASP.NET Core.

## Decisões técnicas

### Evento

- `StartOrderProcessingUseCase` e `CompleteOrderProcessingUseCase` enfileiram
  `OrderStatusChanged` na outbox somente no ramo em que o pedido muda, antes do
  `SaveChanges` que já existe. Em um conflito, tudo é desfeito junto.
- `occurredAt` e `version` vêm do agregado após a transição.
- Não há migration: a outbox já comporta o novo tipo.

### Fila de avisos

- `orderflow.order-notifications`, ligada à exchange atual pela routing key
  `orders.order-status-changed`. Durável, quorum, com `x-message-ttl` de 60 segundos e sem
  dead-letter.
- O Worker também a declara, junto com a topologia atual. Sem uma fila de destino, o relay não
  conseguiria publicar enquanto a API nunca tivesse subido, e os eventos ficariam pendentes.
- A API declara só a exchange e essa fila, não as de processamento.

### Consumidor

- A parte comum de `MessageConsumer` (sessão, assinatura, reconhecimento e encerramento) passa
  a uma classe base. O consumidor de pedidos mantém retry e fila de falhas; o de avisos
  registra a falha em log e reconhece a mensagem.
- O de avisos processa até 10 mensagens por vez, valor fixo no código. A ordem não importa,
  pois a versão resolve.
- Sem inbox: repetir um aviso não tem efeito persistente.

### Hub

- `OrdersHub` não tem métodos. O handler do evento envia a mensagem por `IHubContext`.
- `MapHub` aceita só WebSocket, com keep-alive de 5 segundos.
- A verificação de origem fica junto do CORS e usa a mesma configuração já validada. Ela roda
  antes do hub: com cabeçalho `Origin` diferente do configurado, ou sem origem configurada,
  responde 403. Clientes sem `Origin`, que não são navegadores, passam.
- A opção `AllowedOrigins` do ASP.NET Core não serve: vazia, ela libera qualquer origem.

### Front-end

- Um provider da feature Orders, no layout, mantém a conexão e expõe seu estado: `connecting`,
  `connected` ou `disconnected`.
- Cliente com `skipNegotiation`, transporte WebSocket e `serverTimeout` de 15 segundos. O
  `withAutomaticReconnect` do SignalR não cobre a primeira conexão, então as novas tentativas
  ficam em um único ciclo próprio, com os intervalos da spec.
- A mensagem recebida é validada com Zod. Fora do contrato, é ignorada.
- As funções de intervalo de `lib/polling.ts` passam a receber o estado da conexão. Os valores
  ficam em `lib/constants/polling.ts`.
- `invalidateQueries` cancela a consulta em andamento; em uma rajada, nenhuma terminaria. Um
  agrupador por consulta espera a atual terminar e faz só mais uma.
- Com a aba oculta, o aviso é ignorado, pois a volta do foco já atualiza os dados.

## Arquivos e responsáveis

### backend-engineer

| Arquivo (em `backend/`) | Conteúdo |
| --- | --- |
| `src/OrderFlow.Core/Modules/Orders/Contracts/IntegrationEvents/OrderStatusChanged.cs` | evento |
| `src/OrderFlow.Core/Modules/Orders/Application/{Start,Complete}OrderProcessingUseCase.cs` | gravação do evento na outbox |
| `src/OrderFlow.Api/Cors/WebOriginCors.cs` | verificação de origem do hub |
| `src/OrderFlow.Api/Program.cs` | chamada da extensão de tempo real e da verificação de origem |
| `tests/OrderFlow.UnitTests/Orders/` | eventos por transição |
| `tests/OrderFlow.IntegrationTests/Orders/` | atomicidade, conflito e golden da mensagem |

### messaging-engineer

| Arquivo (em `backend/`) | Conteúdo |
| --- | --- |
| `src/OrderFlow.Core/Modules/Messaging/Infrastructure/RabbitMq/RabbitMqTopology.cs` | rota e fila de avisos |
| `src/OrderFlow.Core/Modules/Messaging/Infrastructure/RabbitMq/` | classe base, `MessageConsumer` e `NotificationConsumer` |
| `src/OrderFlow.Core/Modules/Messaging/MessagingDependencyInjection.cs` | registro e health check do consumidor de avisos |
| `src/OrderFlow.Api/Modules/Orders/Presentation/Realtime/` | hub, handler e extensão de registro |
| `tests/OrderFlow.IntegrationTests/Realtime/` | caminho completo até um cliente SignalR |
| `tests/OrderFlow.IntegrationTests/Worker/`, `Api/HealthEndpointsTests.cs` | ajustes: agora há três mensagens por pedido e um item a mais na saúde |
| `Directory.Packages.props`, `OrderFlow.IntegrationTests.csproj` | cliente SignalR dos testes |

O `Program.cs` do Worker, `compose.yaml`, `.env.example` e os Dockerfiles não mudam.

### frontend-engineer

| Arquivo (em `web/`) | Conteúdo |
| --- | --- |
| `package.json`, `package-lock.json` | `@microsoft/signalr` |
| `src/app/layout.tsx` | provider da conexão |
| `src/features/orders/realtime/` | conexão, novas tentativas, agrupador e provider |
| `src/features/orders/schemas/` | contrato do aviso |
| `src/features/orders/lib/polling.ts`, `src/lib/constants/polling.ts` | intervalos conforme a conexão |
| `src/features/orders/hooks/use-order.ts`, `use-orders.ts` | uso do estado da conexão |
| `src/features/orders/components/sync-indicator.tsx`, `orders-view.tsx`, `order-view.tsx` | indicador do modo |
| `e2e/` | fluxos com e sem SignalR, queda e reconexão |

### Agente principal

| Arquivo | Conteúdo |
| --- | --- |
| `docs/adr/0011-*.md` | decisão acima |
| `backend/CLAUDE.md`, `web/CLAUDE.md` | exceção ao retry nos avisos e polling de conferência |
| `.github/workflows/ci.yml` | espera pela saúde completa da API, que agora inclui o consumidor |
| `README.md` | tempo real, fallback, diagrama, limitações e problemas comuns |

## Etapas

1. **backend-engineer:** evento, casos de uso e verificação de origem, com testes.
2. **messaging-engineer:** topologia, consumidores e tempo real na API.
3. **backend-engineer:** ligação no `Program.cs` da API.
4. **messaging-engineer:** testes de integração do caminho completo e ajustes dos existentes.
5. **frontend-engineer:** conexão, agrupador, intervalos e indicador, com testes isolados.
6. **frontend-engineer:** Playwright contra a stack.
7. **Agente principal:** ADR, guias, CI e README.
8. **Agente principal:** verificação em clone limpo, em projeto Compose próprio, com queda da
   API, do broker e do Worker.
9. **quality-reviewer:** revisão independente; correções e nova revisão, se necessário.
10. Apresentação do resultado e pedido de autorização de commit.

As etapas 1 a 4 são sequenciais. A 5 pode ocorrer em paralelo com elas, pois o contrato está na
spec e os arquivos são outros. A 6 depende das anteriores, e a 7 pode ocorrer junto com a 5.

## Testes

| Critério da spec | Evidência |
| --- | --- |
| 1 | Playwright: mudanças na lista e no detalhe, aviso recebido pelo WebSocket e contagem de consultas abaixo da que o polling faria |
| 2 | Playwright com o WebSocket bloqueado (`routeWebSocket`) |
| 3 | Playwright fechando e liberando o WebSocket; unitários do ciclo de conexão com relógio simulado |
| 4 | unitários dos casos de uso; integração com falha no commit, reentrega e entregas simultâneas |
| 5 | golden da mensagem e do envelope |
| 6 | integração: dois clientes SignalR com API, Worker e RabbitMQ reais; fila de pedidos sem o evento |
| 7 | integração: eventos publicados antes de a API subir; na stack, `docker compose stop api` |
| 8 | unitário dos intervalos; integração com o broker parado e religado; na stack, broker parado durante `Processando` |
| 9 | integração: mensagem ilegível seguida de uma válida |
| 10 | unitários do agrupador e da comparação de versões, com rajada e ordem trocada |
| 11 | integração: origem permitida, outra origem, sem `Origin` e sem configuração |
| 12 | Playwright: contagem de WebSockets ao navegar |
| 13 | integração: saúde com o broker parado e religado |
| 14 | suítes completas e CI |

- O consumidor de pedidos é refatorado sem mudar seus testes de retry e recuperação, que
  servem de proteção.
- Nos testes de componentes, a conexão é substituída por uma falsa. Nos de integração e no
  Playwright, é a real.

## Riscos

| Risco | Tratamento |
| --- | --- |
| Refatorar o consumidor de pedidos, já validado | os testes existentes de retry e recuperação não mudam; a etapa termina só com eles aprovados |
| O relay consulta a outbox a cada segundo, o que atrasa o aviso | até cerca de 1 segundo, aceito; o atraso total será medido na stack e informado no README |
| Três mensagens por pedido na outbox, em vez de uma | o lote atual é de 50; a verificação cria vários pedidos ao mesmo tempo |
| Proxy ou rede que bloqueia WebSocket | o polling assume, e o indicador informa |
| O navegador registra no console cada tentativa de conexão que falha | o teste que proíbe erros no console passa a aceitar só as falhas do endereço do hub |
| Conexão duplicada pela dupla montagem do React em desenvolvimento | o provider encerra a conexão ao desmontar, com teste |
| Um Worker da fase 4 rodando junto com um da fase 5 não conhece a rota do evento | o evento fica pendente e é publicado pelo novo; só ocorre durante uma atualização |

## Dependências externas

Acesso ao npm e ao NuGet. Para apenas rodar o projeto, o Docker continua bastando.
