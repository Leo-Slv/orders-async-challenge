# ADR 0003: Outbox transacional e consumidor idempotente

## Status

Aceito em 2026-12-14.

## Contexto

Criar um pedido exige persisti-lo e publicar uma mensagem, mas PostgreSQL e
RabbitMQ não compartilham transação. O desafio exige consumidor idempotente e
lista a outbox como bônus. O worker leva o pedido a Processando e, após 5
segundos, a Finalizado; ele pode parar no meio do caminho.

## Decisão

Outbox:

- `POST /orders` grava o pedido, o histórico inicial e o registro da outbox
  em uma única transação, sem chamar o broker.
- Somente o relay, no Worker, publica os registros da outbox. Ele marca
  sucesso após um confirm válido e mantém o MessageId ao republicar.
- As instâncias do relay se coordenam pelo PostgreSQL, sem transação aberta
  durante a publicação.

Consumidor:

- Início e conclusão são transações curtas e separadas. A espera de 5
  segundos não mantém transação aberta.
- A inbox é única por consumidor e MessageId. Sua conclusão é gravada junto
  com Finalizado, o histórico e o evento de status; o ACK vem depois.
- A reentrega de um pedido em Processando o retoma. A de um pedido Finalizado
  é reconhecida sem repetir efeitos.
- `Version` garante concorrência otimista entre workers.

Os registros de outbox e inbox usam o DbContext do módulo dono dos efeitos.

## Alternativas

- **Publicar direto na requisição:** criar pedidos dependeria do broker, e
  uma falha entre as duas gravações poderia perder a mensagem.
- **Transação distribuída entre PostgreSQL e RabbitMQ:** excluída pelas
  diretrizes do back-end.
- **Marcar a mensagem como tratada no início:** uma queda durante a espera
  deixaria o pedido preso em Processando.
- **Locks em memória:** não dão garantia entre processos.

## Consequências

- Pedidos podem ser criados com o broker fora e são publicados depois.
- Uma mensagem pode ser publicada mais de uma vez; o consumidor absorve isso.
- O relay atrasa a publicação, e as duas tabelas exigem migrations.
- Os testes precisam cobrir duplicatas, queda no processamento, broker fora e
  mensagem que sempre falha.

Detalhes em aberto: se a retomada reinicia os 5 segundos ou espera o restante
(exige aprovação); estratégia de reivindicação do relay (leases recuperáveis
são uma opção); colunas da outbox e da inbox; intervalo do relay.
