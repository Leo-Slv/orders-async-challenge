# Fase 3: mensageria e processamento de pedidos — plano de implementação

Status: aprovado em 2026-12-15.
Spec: [messaging.md](messaging.md).
Branch: `phase/3-messaging`, a partir de `origin/main` com a fase 2 integrada.

## ADR

A fase cria o **ADR 0008: topologia de filas, retry e coordenação do relay**, escrito
pelo agente principal. Ele fecha os detalhes que os ADRs 0002 e 0003 deixaram em aberto:
nomes e tipo das filas, dead-lettering, intervalos, leases e espera após retomada. Os dois
continuam válidos.

## Topologia RabbitMQ

| Objeto | Nome | Função |
| --- | --- | --- |
| Exchange topic | `orderflow.events` | recebe todos os eventos |
| Routing key | `orders.order-created` | `OrderCreated` |
| Fila | `orderflow.order-processing` | consumida pelo Worker |
| Filas de retry | `orderflow.order-processing.retry.5s`, `.30s`, `.2m`, `.10m` | seguram a mensagem pelo TTL e a devolvem à fila principal |
| Fila de falhas | `orderflow.order-processing.failed` | falhas definitivas, sem consumidor |

- Tudo é durável e todas as filas são **quorum**. O Worker declara a topologia a cada
  conexão; a operação é idempotente.
- Filas principal e de retry usam `x-dead-letter-strategy=at-least-once` com
  `x-overflow=reject-publish`: a mensagem só sai da origem quando o destino confirma.
- A fila principal usa `x-delivery-limit=20` e dead-letter para a fila de falhas. Sem
  esse destino, o RabbitMQ 4 descartaria a mensagem ao atingir o limite.
- A fila de falhas usa `x-delivery-limit=-1`, pois não tem um destino seguinte (ajuste feito
  após a revisão independente).
- Cada intervalo tem sua fila, pois mensagens só expiram ao chegar à frente dela.
- O intervalo faz parte do nome porque os argumentos de uma fila não podem ser alterados.

**Já verificado** em um container RabbitMQ 4.3.9, a mesma imagem da stack: o TTL combinado
com `at-least-once` em fila quorum reteve a mensagem enquanto o destino não existia e a
entregou depois, com identificadores e headers preservados. O limite de entregas a levou à
fila de falhas.

## Modelo de dados

Uma migration, `AddMessageDelivery`, no schema `orders`.

**`outbox_messages`**, colunas novas:

| Coluna | Tipo | Regra |
| --- | --- | --- |
| `published_at` | `timestamptz` | nulo enquanto pendente |
| `claim_id` | `uuid` | nulo; identifica a reivindicação atual |
| `locked_until` | `timestamptz` | nulo; fim do lease ou da pausa após uma falha |
| `publish_attempts` | `integer` | não nulo, padrão 0 |

Índice parcial em `(occurred_at, id)` onde `published_at IS NULL`. As linhas existentes
ficam pendentes.

**`inbox_messages`**: `consumer` `varchar(100)`, `message_id` `uuid` e `processed_at`
`timestamptz`, com chave primária `(consumer, message_id)`. Só guarda conclusões.

## Decisões técnicas

### Conexão

- A recuperação automática do `RabbitMQ.Client` será desligada. Ela não cobre a primeira
  conexão nem canais fechados por erro, e um segundo mecanismo disputaria com ela.
  `RabbitMqConnection` passa a reabrir a conexão quando a encontra fechada, e relay e
  consumidor têm um laço que recria canal, topologia e assinatura.
- Heartbeat de 15 segundos, para perceber um broker travado mais cedo.
- Canais de publicação e de consumo separados.

### Relay

- Só reivindica com o canal aberto; assim, broker fora não consome tentativas.
- Ciclo: reivindica até 50 mensagens em um único `UPDATE ... FOR UPDATE SKIP LOCKED ...
  RETURNING`, já confirmado; publica com `mandatory` e espera os confirms; marca
  `published_at` onde `claim_id` ainda é o seu.
- Lease de 60 segundos e limite de 10 para publicar o lote. Consulta a cada segundo quando
  não há trabalho e imediatamente após um lote cheio.
- Em nack, retorno ou timeout, libera a reivindicação com pausa de 5 segundos, dobrando até
  1 minuto.
- O lease usa o relógio do PostgreSQL, e não `TimeProvider`: é o único comum a todas as
  instâncias.

### Consumidor

- Prefetch e concorrência de 20 por instância, configuráveis em
  `Messaging:ConsumerConcurrency` (mínimo 2). Como cada pedido espera 5 segundos, isso dá
  cerca de 4 pedidos por segundo por instância.
- O transporte fica no Core e conhece apenas um contrato de handler. O handler de
  `OrderCreated` fica no Worker e só chama casos de uso.
- Início e conclusão usam escopos de DI separados. Isso resolve a pendência da fase 2 sobre
  recarregar o pedido no mesmo DbContext, e não mantém conexão durante a espera.
- A duração de 5 segundos e o cálculo do tempo restante ficam no Core, junto das regras de
  pedido. O handler apenas espera o que o caso de uso informa.
- **Conflitos:** `OrdersUnitOfWork` converte `DbUpdateConcurrencyException` e a violação de
  unicidade (23505) do histórico ou da inbox em `ConcurrencyConflictException`. O handler
  relê e decide, até 3 vezes; depois, trata como falha temporária.
- **Retry:** republica com confirm na fila do intervalo, com o header
  `orderflow-attempt`, e só então envia o ACK. Se a transferência falhar, devolve a
  mensagem com `basic.nack` após 1 segundo; nack não conta para o limite de entregas.
- Na fila de falhas, os headers levam motivo, tentativas, instante e tipo da exceção. A
  mensagem da exceção fica só no log, pois pode conter detalhes internos.
- **Encerramento:** cancela a assinatura e as esperas e devolve as entregas com
  `basic.nack`. Como a retomada só espera o restante, nada se perde.

### Módulos

- Messaging não acessa a infraestrutura de Orders. Ele define `IOutboxStore` e `IInbox` em
  `Contracts`, e Orders os implementa sobre o próprio `OrdersDbContext`.
- Relay e consumidor só são registrados no Worker, por extensões separadas. A API não os
  executa.

## Arquivos e responsáveis

### messaging-engineer

| Arquivo (em `backend/`) | Conteúdo |
| --- | --- |
| `src/OrderFlow.Core/Modules/Messaging/Contracts/` | `OutboxMessage` com as colunas novas, `InboxMessage`, `IOutboxStore`, `IInbox`, contrato de handler e exceção de falha definitiva |
| `src/OrderFlow.Core/Modules/Messaging/Infrastructure/RabbitMq/` | conexão, topologia, envelope, publicação com confirms, host do consumidor e retry |
| `src/OrderFlow.Core/Modules/Messaging/Infrastructure/Outbox/` | relay |
| `src/OrderFlow.Core/Modules/Messaging/MessagingDependencyInjection.cs` | registros e health checks |
| `src/OrderFlow.Worker/` | handler de `OrderCreated`, `Program.cs` e `appsettings.json` |
| `tests/OrderFlow.UnitTests/Messaging/`, `tests/OrderFlow.IntegrationTests/Messaging/` e `Worker/` | testes da mensageria |

### backend-engineer

| Arquivo (em `backend/`) | Conteúdo |
| --- | --- |
| `src/OrderFlow.Core/Modules/Orders/Domain/Order.cs` | duração do processamento e tempo restante |
| `src/OrderFlow.Core/Modules/Orders/Application/` | `StartOrderProcessingUseCase`, `CompleteOrderProcessingUseCase` e `ConcurrencyConflictException` |
| `src/OrderFlow.Core/Modules/Orders/Infrastructure/Persistence/` | `OrdersOutboxStore`, `OrdersInbox`, configurações, conversão de conflitos e migration |
| `src/OrderFlow.Core/Modules/Orders/OrdersDependencyInjection.cs` | registros |
| `tests/OrderFlow.UnitTests/Orders/`, `tests/OrderFlow.IntegrationTests/Orders/` e `Migrator/` | testes dos casos de uso, da persistência e da migration |

### Agente principal

| Arquivo | Conteúdo |
| --- | --- |
| `docs/adr/0008-topologia-retry-e-relay.md` | decisão acima |
| `.github/workflows/ci.yml` | na stack: pedido até `Completed`, com dois Workers e após religar o broker |
| `README.md` | estado do projeto, fluxo de processamento, diagrama, garantias e consulta à fila de falhas |

Não há mudança prevista em `web/`, `OrderFlow.Api`, `compose.yaml`, Dockerfiles ou
`.env.example`, nem pacotes novos.

## Etapas

1. **messaging-engineer:** contratos de Messaging.
2. **backend-engineer:** domínio, casos de uso, persistência, migration e testes.
3. **messaging-engineer:** conexão, topologia, relay, consumidor, Worker, saúde e testes.
4. **Agente principal:** ADR 0008, CI e README.
5. **Agente principal:** verificação na stack em clone limpo, em projeto Compose próprio,
   com dois Workers, queda forçada e broker parado, e atualização a partir de um banco da
   fase 2.
6. **quality-reviewer:** revisão independente; correções e nova revisão, se necessário.
7. Apresentação do resultado e pedido de autorização de commit.

As etapas 1 a 3 são sequenciais, pois compilam o mesmo `OrderFlow.Core`. A etapa 4 pode
acontecer junto com a 3.

## Testes

PostgreSQL e RabbitMQ reais, via Testcontainers. Cada teste usa banco e virtual host
próprios.

| Critério da spec | Evidência |
| --- | --- |
| 1 | integração com API e Worker reais e a espera real de 5 segundos |
| 2 | golden test da mensagem lida da fila |
| 3 | integração: cópias simultâneas, em dois Workers, e após a conclusão |
| 4 | integração: conexão do consumidor derrubada durante a espera e outra instância ativa; na stack, `docker compose kill worker` |
| 5 | integração: broker parado, POST, broker religado |
| 6 | integração: handler que sempre falha e mensagem saudável; unitário dos intervalos reais |
| 7 | integração de cada falha definitiva; unitário da classificação |
| 8 | integração: exchange sem fila vinculada e fila que recusa publicações |
| 9 e 11 | integração: falha injetada entre a gravação e o passo seguinte |
| 10 | integração: dois relays simultâneos e lease vencido; quem perdeu a reivindicação não consegue marcar |
| 12 | integração: pedidos simultâneos em `Processando`, com um e dois Workers |
| 13 | integração: consulta a `pg_stat_activity` durante a espera |
| 14 | integração: fila de destino indisponível durante a transferência |
| 15 | `WorkerHealthTests` ampliado |
| 16 | integração: do zero, a partir da fase 2, reversão e reaplicação |
| 17 | stack em clone limpo e job da stack no CI |

- Unitários do tempo restante: início, meio, já vencido e relógio atrasado ou adiantado.
- Intervalos de retry e espera são reduzidos apenas pelo host de teste. Os valores reais são
  fixos no código e conferidos por teste.
- Esperas sempre por condição, com limite; nunca por tempo fixo.
- `WorkerHealthTests` passa a usar um banco com migrations, pois o relay depende delas.

## Riscos

| Risco | Tratamento |
| --- | --- |
| Banco fora por mais de 12 minutos enche a fila de falhas | aceito nesta fase; nenhuma mensagem se perde, e o README explica como consultar |
| Conexão reaberta manualmente esconder uma falha | testes de broker parado, religado e congelado; saúde mostra consumidor e relay |
| A mudança em `RabbitMqConnection` também afeta o health check da API | os testes de saúde existentes, da API e do Worker, devem continuar passando |
| Mudar um argumento de fila exige recriá-la | intervalo no nome; nomes e argumentos registrados no ADR |
| Destino de dead-letter ausente atrasa a entrega (cerca de 3 minutos no teste) | a topologia é declarada por completo antes do consumo |
| Relógios divergentes entre Workers encurtarem a espera | limite entre 0 e 5 segundos; na stack, os containers usam o mesmo relógio |
| Outbox e inbox crescerem sem limpeza | aceito; o índice parcial mantém a busca por pendentes rápida |
| Testes lentos no CI | intervalos reduzidos, containers compartilhados e só um teste com a espera real |

## Dependências externas

Nenhuma. `RabbitMQ.Client` 7.3.0 e `Testcontainers.RabbitMq` já estão no projeto. Foi
conferido na documentação do pacote instalado que ele acompanha os confirms e sinaliza nack
e mensagem não roteável por exceção.
