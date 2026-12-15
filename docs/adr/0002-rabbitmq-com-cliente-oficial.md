# ADR 0002: RabbitMQ com o cliente oficial

## Status

Aceito em 2026-12-14.

## Contexto

O desafio exige uma mensagem quando um pedido é criado e um worker que a
consome. O serviço de mensageria é escolha do candidato e deve ser
justificado no README. As mensagens devem conter `CorrelationId = OrderId` e
`EventType = OrderCreated`.

Api e Worker são executáveis separados que se comunicam somente pelo broker
e pelo banco (ADR 0001).

## Decisão

Usar RabbitMQ com o `RabbitMQ.Client` oficial, sem framework de mensageria.

- A entrega é at-least-once; não se promete exactly-once.
- Exchanges e filas são duráveis; mensagens são persistentes.
- O envelope leva MessageId, CorrelationId, EventType e contexto de trace
  W3C.
- A publicação usa publisher confirms e a flag mandatory, e trata mensagens
  não roteáveis.
- Os consumidores usam ACK manual, com prefetch e concorrência efetiva
  maiores que 1.
- O processamento de pedidos e as notificações da Api usam filas
  independentes.
- Os retries são limitados e usam filas TTL com dead-letter routing;
  mensagens esgotadas ou irrecuperáveis vão para uma fila de falhas.
- Broker indisponível aparece como Degraded (HTTP 200) no `/health/ready`
  da Api.

## Alternativas

- **MassTransit ou NServiceBus:** excluídos pelas diretrizes do projeto.
  Forneceriam parte do comportamento de transporte listado acima, ao custo
  de mais uma dependência de framework.

Não há comparação registrada com outros brokers.

## Consequências

- Topologia, confirms, retries e tratamento de falhas ficam explícitos no
  código, e o projeto precisa implementá-los e testá-los.
- Os testes de integração precisam de um RabbitMQ real, via Testcontainers.
- Os consumidores precisam tolerar entregas duplicadas (ADR 0003).

Detalhes em aberto, a definir na spec ou no plano de implementação:

- Nomes de exchanges, filas e routing keys.
- Tipo de fila e suas garantias de dead-lettering.
- Limite de retries e valores de TTL, prefetch e concorrência.
