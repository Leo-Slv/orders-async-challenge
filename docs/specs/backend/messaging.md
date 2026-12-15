# Fase 3: mensageria e processamento de pedidos

Status: aprovada em 2026-12-15.
Plano: [messaging-implementation-plan.md](messaging-implementation-plan.md).

## O que

Todo pedido criado passa a ser processado sozinho:

1. O relay, no Worker, publica no RabbitMQ as mensagens `OrderCreated` gravadas
   na outbox.
2. O consumidor, também no Worker, leva o pedido a `Processando`, espera 5
   segundos e o leva a `Finalizado`.
3. Falhas temporárias são repetidas com intervalos crescentes. O que não puder
   ser processado vai para uma fila de falhas, sem se perder.

Os pedidos criados na fase 2, ainda em `Pendente`, também são processados.

## Por quê

- Publicar, consumir e atualizar o status são requisitos do enunciado, assim
  como a idempotência do consumidor.
- Mensageria e confiabilidade valem 20% da avaliação.
- **Critério central:** o pedido chega a `Finalizado` mesmo com reentrega, queda
  do Worker ou broker fora, sem repetir efeitos.

## Mensagem

O corpo é JSON, com os nomes pedidos pelo enunciado em camelCase:

```json
{
  "messageId": "0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c48",
  "correlationId": "0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c47",
  "eventType": "OrderCreated",
  "occurredAt": "2026-12-15T13:45:30.123456Z",
  "payload": { "orderId": "0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c47" }
}
```

- `correlationId` é igual ao `id` do pedido.
- `messageId` é o mesmo em republicações, retries e na fila de falhas.
- Os três identificadores também vão nas propriedades da mensagem, para aparecerem
  no painel do RabbitMQ. O consumidor usa os do corpo.

## Publicação

- Uma mensagem só é marcada como publicada depois que o broker confirma que a
  recebeu e a encaminhou a uma fila.
- Com o broker fora, as mensagens esperam na outbox e são publicadas quando ele
  volta, sem intervenção. Não há limite de tentativas.
- Com vários Workers, cada mensagem é reivindicada por um de cada vez. Se ele cair,
  a reivindicação expira e outro assume.
- Uma queda entre a confirmação e a marcação causa uma segunda publicação. O
  consumidor a absorve.
- Uma mensagem que não pode ser publicada não impede as outras.

## Processamento

| Situação do pedido na entrega | Ação |
| --- | --- |
| Mensagem já concluída (na inbox) | reconhece, sem efeito |
| `Pendente` | leva a `Processando`, espera, conclui |
| `Processando` | retoma: espera o que falta dos 5 segundos e conclui |
| `Finalizado`, sem registro na inbox | registra a conclusão e reconhece |
| Pedido inexistente | fila de falhas |

- A passagem a `Processando` é gravada, e visível na API, antes da espera.
- Nenhuma transação fica aberta durante a espera.
- `Finalizado`, seu histórico e a conclusão na inbox são gravados juntos. Só depois
  a mensagem é reconhecida.
- Cada instância processa vários pedidos ao mesmo tempo.
- Duas entregas simultâneas da mesma mensagem não duplicam transição nem histórico:
  a que perde a disputa relê o pedido e segue a tabela. Isso não conta como falha.

### Espera após uma retomada

A espera é contada a partir do instante gravado em `Processando`. Se o Worker cair
após 3 segundos, a nova entrega espera os 2 restantes; se já se passaram 5, conclui
de imediato. A espera nunca passa de 5 segundos, mesmo com relógios divergentes.

## Retry e fila de falhas

- **Falha temporária** (banco indisponível, erro inesperado): até 5 tentativas. As
  quatro repetições ocorrem após 5 segundos, 30 segundos, 2 minutos e 10 minutos.
- **Falha definitiva** (mensagem ilegível, tipo desconhecido, `correlationId`
  diferente do pedido, pedido inexistente): vai direto à fila de falhas.
- **Tentativas esgotadas:** vai à fila de falhas, com identificadores, conteúdo,
  número de tentativas, motivo e instante.
- **Mensagem que derruba o Worker:** depois de 20 entregas interrompidas por perda de
  conexão, o próprio broker a envia à fila de falhas. Encerramento normal não conta.
- A mensagem original só é reconhecida depois que o broker confirma a cópia no
  destino. Uma falha nessa transferência pode duplicá-la, nunca perdê-la.
- Enquanto uma mensagem aguarda retry, as demais são processadas.

Um pedido cuja mensagem foi para a fila de falhas permanece no status em que estava.
A fila é consultada pelo painel do RabbitMQ.

## Recuperação e encerramento

- O Worker inicia sem broker e sem banco, e se recupera quando eles voltam.
- Ao encerrar, para de receber mensagens, interrompe as esperas e devolve à fila o que
  não terminou.

## Saúde do Worker

`/health/ready` passa a informar também o consumidor (`order-consumer`) e o relay
(`outbox-relay`). Qualquer item fora resulta em 503. `/health/live` não muda.

## Fora do escopo

- Evento de mudança de status, consumidor de notificações na API e SignalR.
- Tracing, contexto W3C nas mensagens e métricas.
- Reprocessamento da fila de falhas por API ou tela.
- Limpeza de registros antigos da outbox e da inbox.
- Qualquer mudança no contrato HTTP ou no front-end.

## Critérios de aceitação

1. Um pedido criado pela API chega a `Finalizado`, passando por `Processando`, com
   pelo menos 5 segundos entre os dois instantes do histórico.
2. A mensagem publicada tem o formato definido, com `correlationId` igual ao `id` do
   pedido e `eventType` igual a `OrderCreated`.
3. **Reentrega:** cópias da mesma mensagem, simultâneas ou após a conclusão, resultam em
   uma entrada por status no histórico, uma conclusão na inbox e nenhuma mensagem na
   fila de falhas.
4. **Queda do Worker** durante a espera: outra instância, ou a mesma reiniciada,
   finaliza o pedido sem repetir efeitos. A inbox só registra a conclusão no fim.
5. **Broker fora:** `POST /orders` responde 201, a mensagem fica pendente e, quando o
   broker volta, o pedido é finalizado sem reiniciar API ou Worker.
6. **Mensagem que sempre falha:** passa pelos intervalos definidos e termina na fila de
   falhas com os mesmos identificadores, sem conclusão na inbox, enquanto uma mensagem
   saudável é processada.
7. Falhas definitivas vão à fila de falhas sem retry.
8. Uma mensagem não confirmada ou não roteável continua pendente na outbox.
9. Queda do relay após publicar e antes de marcar resulta em republicação com o mesmo
   `messageId`, sem efeito duplicado.
10. Dois relays simultâneos não detêm a mesma reivindicação válida, e uma reivindicação
    abandonada é recuperada.
11. Queda após gravar `Finalizado` e antes do reconhecimento não repete efeitos.
12. Dois ou mais pedidos ficam em `Processando` ao mesmo tempo, em uma e em duas
    instâncias.
13. Não há transação aberta no banco durante a espera.
14. Uma falha ao transferir para retry ou fila de falhas não perde a mensagem.
15. `/health/ready` do Worker reflete banco, broker, consumidor e relay, e volta a 200
    sozinho.
16. A migration é aplicada em banco vazio e no banco da fase 2, e pode ser revertida; os
    pedidos pendentes da fase 2 são processados.
17. Na stack, um pedido é finalizado com uma e com duas instâncias do Worker, e também
    após parar e religar o RabbitMQ.

## Decisões aprovadas

As recomendações abaixo foram aprovadas com a spec.

| # | Questão | Recomendação | Alternativa |
| --- | --- | --- | --- |
| 1 | Espera após retomada | só o tempo restante, contado do histórico | reiniciar os 5 segundos: não depende dos relógios, mas atrasa cada retomada |
| 2 | Retentativas | 5 tentativas (5 s, 30 s, 2 min, 10 min), que cobrem cerca de 12 minutos de banco fora | menos tentativas: falha visível mais cedo, mas uma queda curta do banco deixaria pedidos parados |
| 3 | Evento de mudança de status | criar na fase do SignalR, quando houver quem o consuma | publicar já: sem fila de destino, ficaria pendente na outbox |
| 4 | Pedido na fila de falhas | mantém o status; o enunciado só permite três | criar um status de erro, fora do enunciado |
