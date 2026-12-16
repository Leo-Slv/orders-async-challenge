# OrderFlow — Arquitetura do back-end

Leia `../CLAUDE.md` e `../docs/challenge.md`.
As regras globais de negócio, workflow, segurança e Git estão na raiz.
A decisão de arquitetura está em
`../docs/adr/0001-executaveis-separados-com-nucleo-compartilhado.md`.

## Stack e organização

.NET 10 (versão fixada em `global.json`), ASP.NET Core, EF Core,
PostgreSQL, RabbitMQ.Client oficial (sem MassTransit ou NServiceBus),
SignalR, OpenTelemetry, OpenAPI nativo e Scalar.
Referência somente leitura: `../refs/OrderCore`.

Executáveis separados que compartilham um núcleo:

```text
backend/
├── OrderFlow.slnx
├── src/
│   ├── OrderFlow.Core/      biblioteca: domínio, casos de uso, persistência,
│   │                        migrations e mensageria comum
│   ├── OrderFlow.Api/       executável: REST, OpenAPI, SignalR, assistente de IA
│   ├── OrderFlow.Worker/    executável: consumidor de pedidos e outbox relay
│   └── OrderFlow.Migrator/  executável: aplica as migrations e encerra
└── tests/
    ├── OrderFlow.UnitTests/
    ├── OrderFlow.IntegrationTests/
    └── OrderFlow.ArchitectureTests/
```

Referências permitidas:

- Api, Worker e Migrator referenciam Core.
- Core não referencia nenhum executável.
- Executáveis não se referenciam entre si.
- Testes de arquitetura garantem essas regras e a direção das camadas.

Organização do Core:

- `Modules/Orders/`: domínio, histórico, processamento e consultas.
- `Modules/Messaging/`: transporte, outbox, inbox, host de consumidores
  e retries comuns aos executáveis.
- `Modules/Assistant/`: ferramentas analíticas e abstração do provedor
  de LLM.
- `Modules/Auth/`: usuários, sessões e refresh tokens. Não conhece JWT,
  cookie nem HTTP.
- `Shared/`: componentes técnicos realmente compartilhados.

Estrutura de cada módulo do Core:

- `Domain/`: entidades, enums, eventos, exceções e invariantes.
- `Application/`: use cases, DTOs, validações e abstrações.
- `Infrastructure/`: persistência, adapters e integrações.
- `Contracts/`: contratos públicos e eventos de integração.
- `<Modulo>DependencyInjection.cs`: arquivo na raiz do módulo com o
  registro de dependências.

Presentation fica nos executáveis. Na Api,
`Modules/<Modulo>/Presentation/` contém controllers, requests,
responses, presenters e o hub SignalR. Os executáveis não contêm
regras de pedido nem transições de status: endpoints e consumidores
apenas chamam os use cases do Core.

Não crie projetos por camada ou diretórios vazios sem necessidade.

## Dependências e DI

Presentation → Application → Domain.
Infrastructure implementa abstrações das camadas internas.

Domain e Application não dependem de HTTP, ASP.NET Core, EF Core,
RabbitMQ ou camadas externas.
Application não depende de implementações concretas de Infrastructure.
Módulos não acessam diretamente Domain ou Infrastructure de outros.

Contratos públicos pertencem ao módulo que os fornece.
Adapters traduzem contratos sem compartilhar entidades de domínio.

Cada módulo expõe `Add<Module>Module()`. Cada executável tem seu
`Program.cs`, sua configuração e só registra o que usa.

- `OrderFlow.Api/Program.cs` e `OrderFlow.Migrator/Program.cs`:
  backend-engineer.
- `OrderFlow.Worker/Program.cs`: messaging-engineer.
- Hub e consumidor de notificações da Api: arquivo de extensão próprio
  de messaging-engineer, chamado pelo Program.cs da Api.
- Mudanças no Core que afetem mais de um executável exigem
  coordenação entre os dois agentes.

Não capture serviços scoped em singletons.

## Persistência e transações

- Utilize DbContext por módulo que possui persistência.
- Organize PersistenceModels, Mappers, Configurations e Repositories
  em Infrastructure/Persistence.
- Não mapeie entidades de domínio diretamente com EF Core.
- Separe criação de reidratação; reidratar não gera eventos.
- Utilize Version como token de concorrência otimista.
- Incremente Version em alterações efetivas.
- ApplyChanges copia a versão atual, preservando a original rastreada.
- Configure identificadores atribuídos pelo domínio.
- Valores em BRL como `numeric(18,2)`; datas como `timestamptz`.
- Obtenha o instante atual por `TimeProvider`, nunca `DateTime.UtcNow`.
- Defina índices conforme as consultas reais.
- Utilize projeções de leitura, I/O assíncrono e CancellationToken.
- Utilize Unit of Work para operações com múltiplas gravações atômicas.

Outbox e inbox são mecanismos de Messaging, mas seus registros
participam do DbContext e da transação do módulo proprietário dos
efeitos de negócio quando a atomicidade exigir.

Não utilize um DbContext independente para esses registros se isso
quebrar a atomicidade.

Não utilize transações distribuídas entre PostgreSQL e RabbitMQ.
Separe início e conclusão do processamento em transações curtas.
Recarregue o agregado após a espera ou conflito de concorrência.

## Migrations e executáveis

Utilize migrations do EF Core, nunca alterações manuais de schema
ou EnsureCreated como substituto. As migrations ficam no Core, junto
dos DbContexts.

- Api: servidor HTTP, OpenAPI, SignalR, assistente de IA e consumidor
  dos eventos de mudança de status.
- Worker: consumidor de pedidos e outbox relay.
- Migrator: aplica as migrations e encerra com código de saída.

Api e Worker não aplicam migrations durante sua inicialização.
Api e Worker se comunicam somente por RabbitMQ e banco.

Cada executável lê só as variáveis de ambiente que usa; a chave de IA
existe apenas na Api.

## Mensageria

Utilize RabbitMQ.Client oficial e entrega at-least-once.

- Eventos públicos em Contracts/IntegrationEvents.
- Envelope com MessageId, CorrelationId, EventType e trace context.
- Exchanges e filas duráveis; mensagens persistentes.
- Somente o relay, no Worker, publica eventos registrados na outbox.
- Publisher confirms e tratamento de mensagens não roteáveis.
- Coordenação persistente entre instâncias de relay.
- ACK manual após confirmação dos efeitos persistentes.
- Escopo de DI independente por entrega.
- Inbox com unicidade por consumidor e MessageId.
- Conclusão da inbox atômica com os efeitos finais.
- Retries limitados com filas TTL e dead-letter routing.
- Fila de falhas definitivas.
- Transferências para retry/falhas não podem descartar mensagens.

Não utilize locks em memória como garantia entre processos.
Não prometa exactly-once.

## Tempo real

Orders define os contratos de mudança de status.
Messaging implementa a entrega; a Api consome os eventos e notifica
via SignalR.

O hub fica em `OrderFlow.Api/Modules/Orders/Presentation/Realtime`,
sob responsabilidade de messaging-engineer.

O hub e o consumidor de notificações são registrados por um arquivo
de extensão próprio da Api, em
`OrderFlow.Api/Modules/Orders/Presentation/Realtime`, mantido por
messaging-engineer. O Program.cs da Api apenas chama essa extensão.

Utilize uma fila independente para notificações da API.
Uma notificação que falha ou expira é descartada, sem retry, fila de
falhas ou inbox: o estado está no banco (ADR 0011).
Notifique somente mudanças persistidas, incluindo OrderId e Version.
Não acesse o hub a partir do Worker ou dos use cases.

SignalR notifica; a API HTTP permanece a fonte de verdade.
A configuração inicial considera uma única instância da API.

## API e erros

Controllers finos delegam operações a use cases.

Preserve POST /orders, GET /orders e GET /orders/{id}, sem prefixo /api.
GET /orders retorna todos os pedidos, sem paginação obrigatória.
POST retorna 201 com Location; consultas retornam DTOs diretamente.
Não exponha PersistenceModels nem envelopes genéricos de sucesso.

Centralize erros em ProblemDetails com extensão code em snake_case.
Utilize 400 para validação, 404 para ausência, 409 para concorrência
e 500 para falhas inesperadas, sem detalhes internos em produção.

Os códigos específicos e campos serializados pertencem à spec.
Documente as respostas reais no OpenAPI e disponibilize Scalar.
Configure CORS para as origens explícitas do front-end.

## Assistant

Ferramentas analíticas, use case e abstração do provedor de LLM ficam
no Core; o adapter do provedor, sua configuração e o endpoint ficam
na Api, em `Modules/Assistant/Infrastructure` e `Presentation` (ADR 0013).
Pergunta, resposta, chave e mensagens do provedor não vão para logs nem traces.
Consuma contratos de leitura de Orders.
Valide argumentos de ferramentas e trate perguntas e resultados
como entradas não confiáveis.
Não disponibilize ferramentas de escrita ou execução arbitrária.
Calcule agregações no PostgreSQL quando possível.
Não invente resultados em caso de falha ou ausência de dados.

## Auth

O Core decide sobre usuários e sessões. JWT, hash de senha e limite de
login ficam na Api, em `Modules/Auth/Infrastructure`; cookie, contratos e
endpoints, em `Presentation` (ADR 0014 e `docs/specs/shared/auth.md`).

- Todo controller e o hub exigem token. `[AllowAnonymous]` só no
  controller de Auth; um teste lista os endpoints públicos.
- O Worker não registra o módulo nem recebe pacote ou configuração dele.
- Senha, tokens, cookie e e-mail não vão para logs nem traces.
- O refresh token só é gravado como hash e nunca volta no corpo.
- Os dados ficam no schema `auth`, com histórico de migrations próprio.

## Observabilidade e saúde

Utilize OpenTelemetry para traces, com nomes de serviço distintos para Api
e Worker. O Migrator não tem tracing, e métricas não são exportadas (ADR 0012).
Os logs levam o TraceId. Traces não levam dados do pedido além do id.
Persista e propague contexto W3C pelas mensagens até o Jaeger.
Não confunda TraceId com CorrelationId.

- Api `/health/live`: verifica só o processo.
- Api `/health/ready`: PostgreSQL indisponível = Unhealthy; RabbitMQ
  indisponível = Degraded, ainda com HTTP 200.
- O healthcheck do Compose da Api usa `/health/ready`.
- O Worker usa um host ASP.NET Core mínimo que expõe somente os
  health checks, em porta interna não publicada, com suas dependências
  e o estado operacional do consumidor. Nenhum outro endpoint HTTP.

Falha do broker não impede POST /orders enquanto o banco funciona.
IA opcional não bloqueia readiness.

## Testes e comandos

- Unit: domínio, use cases, mappers e comportamentos isolados.
- Integration: hosts reais e dependências reais via Testcontainers.
  No máximo 4 testes por vez (`xunit.runner.json`): cada um cria as próprias
  filas quorum, e muitas ao mesmo tempo derrubam a eleição de líder no broker.
- Architecture: referências entre projetos, fronteiras de módulos e
  direção das dependências.
- Golden: contratos e resultados determinísticos relevantes.

Bibliotecas: xUnit, AwesomeAssertions, NetArchTest e Testcontainers.
Golden tests usam o comparador `Golden`, dos testes de integração; os
arquivos aprovados só mudam à mão.

Não substitua PostgreSQL ou RabbitMQ por mocks em testes que
precisam comprovar suas garantias reais.

Comandos executados a partir de backend/:

- `dotnet restore OrderFlow.slnx`
- `dotnet build OrderFlow.slnx`
- `dotnet test OrderFlow.slnx`
- `dotnet format OrderFlow.slnx --verify-no-changes`

Migrations, após `dotnet tool restore`:

```text
dotnet ef migrations add <Nome> --context <Modulo>DbContext --project src/OrderFlow.Core --startup-project src/OrderFlow.Migrator --output-dir Modules/<Modulo>/Infrastructure/Persistence/Migrations
```
