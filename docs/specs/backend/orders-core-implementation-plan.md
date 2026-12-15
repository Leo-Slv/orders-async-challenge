# Fase 2: núcleo de pedidos — plano de implementação

Status: aprovado em 2026-12-15.
Spec: [orders-core.md](orders-core.md).
Branch: `phase/2-orders`.

## ADR

A fase cria o **ADR 0007: contrato HTTP de pedidos**, escrito pelo agente
principal. Ele registra o JSON em inglês, sua correspondência com os nomes do
enunciado e o formato único de erros com `code`, pois o front-end dependerá
disso.

A outbox já está decidida no ADR 0003. As colunas desta fase seguem o plano
abaixo, que resolve parte dos detalhes deixados em aberto ali.

## Arquivos e responsáveis

### messaging-engineer

| Arquivo (em `backend/src/OrderFlow.Core/Modules/Messaging/`) | Conteúdo |
| --- | --- |
| `Contracts/IntegrationEvent.cs` | base dos eventos: `MessageId`, `CorrelationId`, `EventType`, `OccurredAt` |
| `Contracts/IOutbox.cs` | `Enqueue(IntegrationEvent)`, sem gravar por conta própria |
| `Contracts/OutboxMessage.cs` | registro da outbox e sua criação a partir do evento, com o conteúdo em JSON |

Com testes unitários em `tests/OrderFlow.UnitTests/Messaging/`.

### backend-engineer

| Arquivo (em `backend/`) | Conteúdo |
| --- | --- |
| `src/OrderFlow.Core/Modules/Orders/Domain/` | `Order`, `OrderStatus`, `OrderStatusChange` e exceção de transição inválida |
| `src/OrderFlow.Core/Modules/Orders/Application/` | `CreateOrderUseCase`, `ListOrdersUseCase`, `GetOrderUseCase`, validação, DTOs e abstrações |
| `src/OrderFlow.Core/Modules/Orders/Contracts/IntegrationEvents/OrderCreated.cs` | evento |
| `src/OrderFlow.Core/Modules/Orders/Infrastructure/Persistence/` | modelos, configurações, mapper, repositório, consultas, outbox e migration |
| `src/OrderFlow.Core/Modules/Orders/OrdersDependencyInjection.cs` | registros |
| `src/OrderFlow.Api/Modules/Orders/Presentation/` | controller, request, responses e presenter |
| `src/OrderFlow.Api/Errors/` | ProblemDetails com `code` e handler de exceções |
| `src/OrderFlow.Api/Program.cs` | controllers, erros e OpenAPI |
| `.csproj` dos testes de integração | golden files copiados para a saída |
| `tests/` | testes da seção abaixo |

### Agente principal

| Arquivo | Conteúdo |
| --- | --- |
| `docs/adr/0007-contrato-http-de-pedidos.md` | decisão acima |
| `.github/workflows/ci.yml` | no job da stack, criar um pedido e lê-lo de volta |
| `README.md` | endpoints, exemplo de uso, correspondência com os nomes do enunciado e estado atual do projeto |

Não há mudança em `web/`, Compose, Dockerfiles ou `.env.example`.

## Modelo de dados

Uma migration, `AddOrders`, no schema `orders`.

**`orders`**

| Coluna | Tipo | Regra |
| --- | --- | --- |
| `id` | `uuid` | PK, UUID v7 gerado pela aplicação |
| `customer` | `varchar(200)` | não nulo |
| `product` | `varchar(200)` | não nulo |
| `amount` | `numeric(18,2)` | não nulo, `CHECK (amount > 0)` |
| `status` | `varchar(20)` | não nulo, `CHECK` com os três valores |
| `created_at` | `timestamptz` | não nulo |
| `version` | `integer` | não nulo, começa em 1, token de concorrência |

**`order_status_history`**

| Coluna | Tipo | Regra |
| --- | --- | --- |
| `order_id` | `uuid` | FK para `orders` |
| `status` | `varchar(20)` | mesmo `CHECK` |
| `occurred_at` | `timestamptz` | não nulo |

A chave primária `(order_id, status)` impede status repetidos e atende à busca
do histórico por pedido.

**`outbox_messages`**

| Coluna | Tipo | Regra |
| --- | --- | --- |
| `id` | `uuid` | PK, é o `MessageId` |
| `correlation_id` | `uuid` | não nulo |
| `event_type` | `varchar(100)` | não nulo |
| `payload` | `jsonb` | não nulo |
| `occurred_at` | `timestamptz` | não nulo |

- Status gravado como texto em inglês (`Pending`, `Processing`, `Completed`),
  legível no pgAdmin e igual ao do JSON. A tradução para português fica no
  front-end.
- Sem outros índices: a listagem lê a tabela inteira, e ainda não há consulta
  por status. Eles entram com as consultas que os justificarem.
- As colunas de publicação, reivindicação e trace entram com o relay e o
  tracing. Toda linha existente será tratada como pendente.

## Decisões técnicas

- **Agregado:** `Order.Create(...)`, `StartProcessing(instante)` e
  `Complete(instante)`. A reidratação usa outro método, que não gera histórico
  nem evento.
- **Atomicidade:** pedido, histórico e outbox são adicionados ao mesmo
  `OrdersDbContext` e gravados em um único `SaveChanges`, que o EF Core executa
  em uma transação.
- **Fronteira entre módulos:** Orders usa só `Messaging/Contracts`. A
  implementação de `IOutbox` fica em Orders, sobre seu próprio DbContext.
- **Validação:** manual, na camada Application, sem nova dependência. Reúne
  todos os erros, identificados pelo nome do campo no JSON.
- **Caracteres de controle:** recusados porque o PostgreSQL rejeita `\0` em
  texto, o que viraria erro 500.
- **Precisão das datas:** o instante é truncado para microssegundos, a precisão
  do PostgreSQL. Sem isso, POST e GET devolveriam valores diferentes.
- **Casas decimais:** `amount` é normalizado para duas casas, para que 10 saia
  como `10.00` também no POST.
- **Leitura numérica estrita:** a configuração padrão do ASP.NET Core aceita
  números entre aspas; ela será desligada, pois a spec exige número JSON.
- **OpenAPI e JSON:** controllers e gerador do OpenAPI leem opções de JSON
  diferentes no ASP.NET Core. As duas recebem a mesma configuração, para que o
  documento não descreva `amount` ou `status` de outra forma.
- **Datas na resposta:** convertidas para UTC de modo a sair com `Z`, e não com
  `+00:00`.
- **Erros de JSON:** o ASP.NET Core identifica o campo como `$.amount` e inclui
  detalhes internos na mensagem. A Api remove o prefixo e usa mensagem própria.
- **Listagem:** projeção direta, sem rastreamento e sem carregar o histórico.
  Ordem por `created_at` e, em empate, por `id`, ambos decrescentes.
- **Instante atual:** sempre por `TimeProvider`.

## Etapas

1. **messaging-engineer:** contratos da outbox e testes unitários.
2. **backend-engineer:** domínio, aplicação, persistência, migration, Api e
   testes.
3. **Agente principal:** ADR 0007, CI e README.
4. **Agente principal:** verificação em clone limpo, em projeto Compose próprio,
   e atualização a partir de um banco da fase 1.
5. **quality-reviewer:** revisão independente; correções e nova revisão, se
   houver achado impeditivo.
6. Apresentação do resultado e pedido de autorização de commit.

As etapas 1 e 2 são sequenciais, pois a segunda depende dos contratos da
primeira. A etapa 3 pode começar junto com a 2.

## Testes

| Critério da spec | Evidência |
| --- | --- |
| 1, 5, 6 e 7 | integração: API real e PostgreSQL via Testcontainers |
| 2 | integração: uma falha provocada na gravação da outbox desfaz tudo |
| 3 | integração com o broker inacessível |
| 4 | unitários de cada regra e limite; integração para JSON malformado, número entre aspas, `\0`, Unicode inválido e campos ignorados |
| 8 | integração de cada linha da tabela de erros, inclusive banco fora |
| 9 | unitários com todas as combinações de status e transição, inclusive relógio atrasado |
| 10 | integração: duas gravações a partir da mesma versão, por DbContexts distintos, e status repetido no histórico |
| 11 | integração sobre o documento OpenAPI; execução pelo Scalar no navegador |
| 12 | integração: aplicar a partir do zero e da migration anterior, reverter e reaplicar |
| 13 | golden tests com comparador próprio |
| 14 | stack em clone limpo e job da stack no CI |

- Os testes de arquitetura de Domain e Application, hoje ignorados, passam a
  rodar. A condição que os ignora será removida, para que nunca voltem a ser
  pulados em silêncio.
- `MigratorTests` hoje espera exatamente uma migration e será ajustado.
- Golden files usam datas e identificadores fixos, para comparar o JSON real e
  não valores mascarados. Em divergência, o teste falha; nunca aceita o novo
  resultado sozinho.

## Riscos

| Risco | Tratamento |
| --- | --- |
| Relay futuro precisar de colunas não previstas | nova migration; as linhas atuais continuam válidas como pendentes |
| `GET /orders` crescer sem limite | aceito, pois o enunciado pede todos; registrado no README |
| Documento OpenAPI divergir do JSON real | teste compara os campos do documento com os do contrato |
| Conflito de concorrência ainda sem caso de uso que o trate | a proteção do banco é testada agora; o tratamento entra com o processamento, na fase 3 |
| Pedidos parados em `Pendente` parecerem defeito | README informa que o processamento entra na fase 3 |

## Dependências externas

Nenhuma. O plano original previa o pacote `Verify.XunitV3`, mas a versão 33.9.0 só
compila com uma declaração de licença ou isenção no projeto. Por decisão de
2026-12-15, os golden tests usam um comparador próprio, em
`tests/OrderFlow.IntegrationTests/Orders/Golden.cs`. Os arquivos aprovados só mudam
à mão.

## Pendências para a fase 3

Não afetam esta fase, pois nenhum caso de uso atualiza pedidos ainda:

- **Recarga do pedido:** `OrderRepository.FindAsync`, chamado de novo no mesmo
  DbContext, devolve o histórico novo com a versão antiga. O token de versão
  impede a sobrescrita, mas os conflitos se repetiriam. Usar um escopo por
  transação ou ignorar o que já está rastreado, com teste de recarga.
- **Conflito de concorrência:** quando dois processos fazem a mesma transição, o
  EF Core pode lançar `DbUpdateException` (status repetido, código 23505) em vez
  de `DbUpdateConcurrencyException`. O Worker deve tratar as duas como conflito.
