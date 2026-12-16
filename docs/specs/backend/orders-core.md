# Fase 2: núcleo de pedidos

Status: aprovada em 2026-12-15.
Plano: [orders-core-implementation-plan.md](orders-core-implementation-plan.md).

> **Atualização da fase 9:** as três rotas exigem token e, sem ele, respondem `401`. Veja
> [autenticação](../shared/auth.md).

## O que

A API passa a criar, listar e detalhar pedidos, gravados no PostgreSQL:

| Método | Rota | Resultado |
| --- | --- | --- |
| POST | `/orders` | cria um pedido em `Pendente` |
| GET | `/orders` | lista todos os pedidos |
| GET | `/orders/{id}` | detalha um pedido, com o histórico de status |

Cada criação grava também o histórico inicial e a mensagem `OrderCreated` na
outbox, na mesma transação. A mensagem ainda não é publicada: isso entra na
próxima fase, com o relay e o Worker. Até lá, os pedidos ficam em `Pendente`.

## Por quê

- São os endpoints obrigatórios do enunciado e a base das demais fases.
- Gravar a outbox já nesta fase evita que existam pedidos sem mensagem. Os
  pedidos criados agora serão processados quando o relay existir.
- As regras de transição pertencem ao domínio. Com elas prontas e testadas, o
  Worker só precisará chamá-las.

## Contrato HTTP

### Campos

O JSON usa nomes e valores em inglês, em camelCase. A correspondência com o
enunciado é:

| Campo | Enunciado | Tipo | Observação |
| --- | --- | --- | --- |
| `id` | id | UUID | gerado pelo servidor |
| `customer` | cliente | texto | |
| `product` | produto | texto | |
| `amount` | valor | número | BRL, com duas casas decimais |
| `status` | status | texto | ver tabela abaixo |
| `createdAt` | data_criacao | data e hora | ISO 8601 em UTC, com sufixo `Z` |
| `version` | — | inteiro | começa em 1 e cresce a cada transição |
| `history` | — | lista | só no detalhe; itens com `status` e `occurredAt`, do primeiro ao último |

| `status` no JSON | Enunciado e interface |
| --- | --- |
| `Pending` | Pendente |
| `Processing` | Processando |
| `Completed` | Finalizado |

`version` permite ao front-end descartar notificações mais antigas que o estado
que já possui, como define o ADR 0004.

O front-end exibe os nomes em português. Neste documento, as regras usam os
nomes do enunciado.

### POST /orders

```json
{ "customer": "Maria Silva", "product": "Teclado", "amount": 199.90 }
```

Responde 201, com `Location: /orders/{id}` e o pedido criado:

```json
{
  "id": "0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c47",
  "customer": "Maria Silva",
  "product": "Teclado",
  "amount": 199.90,
  "status": "Pending",
  "createdAt": "2026-12-15T13:45:30.123456Z",
  "version": 1
}
```

Regras de entrada:

- `customer` e `product`: obrigatórios, de 1 a 200 caracteres depois de remover
  espaços das pontas, sem caracteres de controle.
- `amount`: obrigatório, número JSON maior que zero, até 999.999.999,99 e com no
  máximo duas casas decimais. Casas a mais são recusadas, não arredondadas;
  zeros à direita não contam (`10.000` equivale a `10.00`).
- Outros campos enviados, como `id` ou `status`, são ignorados: quem os define
  é o servidor.
- Todos os campos inválidos são informados na mesma resposta.

### GET /orders

Responde 200 com uma lista dos mesmos objetos, do mais recente ao mais antigo.
Sem pedidos, a lista é vazia. Não há paginação, pois o enunciado pede todos.

### GET /orders/{id}

Responde 200 com o pedido e seu histórico:

```json
{
  "id": "0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c47",
  "customer": "Maria Silva",
  "product": "Teclado",
  "amount": 199.90,
  "status": "Pending",
  "createdAt": "2026-12-15T13:45:30.123456Z",
  "version": 1,
  "history": [
    { "status": "Pending", "occurredAt": "2026-12-15T13:45:30.123456Z" }
  ]
}
```

### Erros

Todo erro usa ProblemDetails (`application/problem+json`) com o campo `code`.
Clientes devem decidir pelo `code`, nunca pelo texto.

| Situação | HTTP | `code` |
| --- | --- | --- |
| Campo inválido, corpo ausente ou JSON malformado | 400 | `validation_error` |
| `id` que não é UUID | 400 | `validation_error` |
| Pedido inexistente | 404 | `order_not_found` |
| Rota inexistente | 404 | `not_found` |
| Método não suportado na rota | 405 | `method_not_allowed` |
| Tipo de conteúdo diferente de JSON | 415 | `unsupported_media_type` |
| Falha inesperada, inclusive banco fora | 500 | `internal_error` |

Em erros de campo, `errors` associa o nome do campo às mensagens, em pt-BR:

```json
{
  "title": "Dados inválidos.",
  "status": 400,
  "code": "validation_error",
  "errors": { "amount": ["O valor deve ser maior que zero."] }
}
```

Erros 500 não expõem mensagens internas, SQL, endereços ou stack traces.

## Regras de domínio

- Todo pedido nasce `Pendente`, com uma entrada no histórico no mesmo instante
  da criação.
- A única sequência é `Pendente` → `Processando` → `Finalizado`. Qualquer outra
  transição é recusada e não altera o pedido.
- Cada transição efetiva acrescenta uma entrada ao histórico e incrementa a
  versão do pedido.
- O instante de uma transição nunca é anterior ao da entrada anterior, mesmo
  que os relógios de API e Worker divirjam.
- Se duas alterações partirem da mesma versão do pedido, só a primeira é gravada;
  a outra falha sem sobrescrevê-la.
- Cada status aparece no máximo uma vez no histórico, o que o banco também
  garante.

## Mensagem OrderCreated

Cada pedido criado grava exatamente uma mensagem na outbox, com:

- `MessageId` único, mantido em qualquer republicação futura;
- `CorrelationId` igual ao `id` do pedido;
- `EventType` igual a `OrderCreated`;
- instante do evento;
- conteúdo com o `id` do pedido. O consumidor lê os demais dados no banco, que é
  a fonte de verdade.

Criar pedidos não depende do RabbitMQ: com o broker fora, o POST responde 201.

## Fora do escopo

- Relay, publicação no RabbitMQ, consumidor, inbox e processamento no Worker.
- Casos de uso de início e conclusão do processamento. Nesta fase, as
  transições existem e são testadas no domínio.
- SignalR, CORS, telas de pedidos, assistente de IA e tracing.
- Edição e exclusão de pedidos, filtros, busca e paginação.
- Proteção contra envio repetido do mesmo POST: dois envios criam dois pedidos.

## Critérios de aceitação

1. `POST /orders` válido responde 201 no formato da spec, e o endereço em
   `Location` devolve o mesmo pedido.
2. Pedido, histórico inicial e outbox são gravados juntos. Se qualquer gravação
   falhar, nenhum dos três permanece.
3. `POST /orders` responde 201 com o RabbitMQ parado.
4. Cada regra de entrada violada responde 400 com o campo em `errors`, e nada é
   gravado.
5. `GET /orders` devolve todos os pedidos na ordem definida, ou lista vazia.
6. `GET /orders/{id}` devolve o histórico em ordem, e 404 `order_not_found` para
   um pedido inexistente.
7. `amount` e datas têm a mesma representação no POST e nos GETs.
8. Todos os erros da tabela têm o formato e o `code` definidos, sem detalhes
   internos.
9. O domínio recusa toda transição fora da sequência, sem alterar o pedido.
10. O banco recusa uma alteração feita sobre uma versão desatualizada do pedido e
    um status repetido no histórico.
11. O documento OpenAPI descreve os três endpoints, com campos e respostas
    reais, e o Scalar permite executá-los.
12. A migration é aplicada em banco vazio e no banco deixado pela fase 1, e pode
    ser revertida.
13. Golden tests fixam o JSON das respostas e da mensagem `OrderCreated`.
14. A stack sobe de um clone limpo, e um pedido criado por ela é lido de volta.

## Decisões aprovadas

Já decidido: o JSON usa nomes e valores em inglês.

As recomendações abaixo foram aprovadas com a spec.

| # | Questão | Recomendação | Alternativa |
| --- | --- | --- | --- |
| 1 | Outbox | gravar desde já, sem publicar | criar só com o relay, deixando pedidos sem mensagem |
| 2 | Limite de `amount` | 999.999.999,99, exato também em JavaScript | limite da coluna, que o navegador não representa com exatidão |
| 3 | Mensagens de erro | pt-BR, prontas para a tela | inglês, traduzidas no front-end |
| 4 | Conteúdo de `OrderCreated` | só o `id` do pedido | cópia de todos os dados do pedido |
| 5 | `version` nas respostas | expor desde já, pois o ADR 0004 depende dela | incluir na fase do SignalR, mudando o contrato depois |
