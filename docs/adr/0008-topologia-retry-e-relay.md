# ADR 0008: Topologia de filas, retry e coordenação do relay

## Status

Aceito em 2026-12-15.

## Contexto

O ADR 0002 escolheu o RabbitMQ com o cliente oficial, e o ADR 0003, a outbox e o
consumidor idempotente. Os dois deixaram em aberto os nomes e o tipo das filas, as
garantias de dead-lettering, os intervalos de retry, a coordenação do relay e a espera
após uma retomada.

O critério a atender é que o pedido chegue a Finalizado mesmo com reentrega, queda do
Worker ou broker fora. Nenhuma passagem entre filas pode perder a mensagem.

## Decisão

### Filas

- Uma exchange topic, `orderflow.events`. `OrderCreated` usa a routing key
  `orders.order-created`.
- `orderflow.order-processing` é a fila do Worker. Cada intervalo de retry tem a própria
  fila, com o intervalo no nome: `.retry.5s`, `.retry.30s`, `.retry.2m` e `.retry.10m`.
  As falhas definitivas ficam em `orderflow.order-processing.failed`.
- Todas são filas quorum. A principal e as de retry usam dead-lettering `at-least-once`
  com `reject-publish`: a mensagem só sai da origem quando o destino confirma.
- A fila principal limita a 20 as entregas interrompidas por queda. Ao atingir o limite,
  o broker envia a mensagem à fila de falhas.
- A fila de falhas não tem esse limite (`x-delivery-limit=-1`). Sem um destino seguinte, o
  broker descartaria a mensagem ao atingir o padrão de 20.
- O Worker declara a topologia a cada conexão e também quando uma cópia não encontra a fila de
  destino, para recriar filas apagadas.

### Retry

- São 5 tentativas, com intervalos de 5 s, 30 s, 2 min e 10 min. A contagem vai em um
  header próprio.
- O consumidor publica a cópia na fila de destino, espera o confirm e só então reconhece
  a original.
- Mensagens ilegíveis, de tipo desconhecido ou de pedido inexistente vão direto à fila de
  falhas. O pedido mantém o status em que estava.

### Relay

- As instâncias se coordenam por leases na própria tabela da outbox, reivindicados com
  `FOR UPDATE SKIP LOCKED`. O prazo é medido pelo relógio do PostgreSQL.
- Uma mensagem só é marcada como publicada após o confirm e por quem ainda detém a
  reivindicação.

### Retomada e conexão

- A espera de 5 segundos conta a partir do instante gravado em Processando. Uma retomada
  aguarda só o restante.
- A recuperação automática do cliente RabbitMQ fica desligada. O projeto reabre conexão,
  canais e assinatura por um único mecanismo, que também cobre a primeira conexão.

## Alternativas

- **Retry nativo das filas quorum:** o RabbitMQ 4.3 permite atrasar a reentrega sem filas
  extras. Exige menos objetos, mas o atraso cresce de forma linear, e as diretrizes do
  projeto pedem filas TTL com dead-letter.
- **Uma só fila de retry com TTL por mensagem:** uma mensagem de 10 minutos à frente
  atrasaria as de 5 segundos, pois a expiração ocorre na frente da fila.
- **Filas clássicas:** o dead-lettering delas não espera confirmação e pode perder
  mensagens.
- **Eleger um único relay ativo:** dispensa leases por mensagem, mas exige detectar a
  queda do líder.
- **Reiniciar os 5 segundos a cada retomada:** não depende dos relógios, mas atrasa mais o
  pedido a cada queda.

## Consequências

- Uma falha em qualquer transferência pode duplicar a mensagem, nunca perdê-la. A
  inbox e a versão do pedido absorvem a duplicata.
- Os argumentos de uma fila não podem ser alterados. Mudar um intervalo cria outra fila,
  e mudar os demais exige recriar a fila existente.
- Se o banco ficar fora por mais de cerca de 12 minutos, mensagens chegam à fila de
  falhas. O reprocessamento é manual.
- Relógios muito divergentes entre Workers podem alterar a espera de uma retomada, que
  fica sempre entre 0 e 5 segundos.
- O código de reconexão é do projeto e precisa de testes com broker parado, religado e
  congelado.
