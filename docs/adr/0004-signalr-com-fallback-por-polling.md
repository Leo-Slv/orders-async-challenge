# ADR 0004: SignalR com fallback por polling

## Status

Aceito em 2026-12-14.

## Contexto

O desafio exige feedback visual para mudanças de status e dá bônus para
atualização em tempo real com fallback. As mudanças acontecem no Worker,
enquanto o navegador se conecta à Api, que é outro processo (ADR 0001).

## Decisão

Enviar as mudanças de status por SignalR e usar polling na API HTTP quando
ele estiver indisponível.

- Caminho: Worker, outbox, RabbitMQ, Api, SignalR, navegador.
- A Api consome os eventos de status em fila própria. O Worker e os casos de
  uso nunca acessam o hub.
- Só mudanças persistidas são notificadas, com OrderId e Version.
- O SignalR apenas notifica: o navegador invalida a lista e o detalhe e relê
  o estado por HTTP, que continua sendo a fonte de verdade.
- O front-end mantém uma conexão compartilhada pela feature Orders e ignora
  eventos mais antigos que a versão que já possui.
- O polling, via TanStack Query, cobre falha da conexão inicial, desconexão e
  reconexão. Ao reconectar, o front-end atualiza os dados e para o polling.
- A interface mostra em texto o modo de atualização atual.
- A configuração inicial considera uma única instância da Api.

## Alternativas

- **Somente polling:** mais simples, mas não atende ao bônus de tempo real.
- **SignalR sem fallback:** a tela pararia de atualizar com a conexão fora, e
  o bônus pede fallback.
- **Notificar direto do Worker:** quebra a regra de que Api e Worker se
  comunicam somente por RabbitMQ e banco.
- **Backplane do SignalR:** desnecessário com uma instância da Api; adotá-lo
  exige aprovação.

## Consequências

- Notificações duplicadas, atrasadas ou fora de ordem não corrompem a tela,
  porque o estado sempre vem por HTTP.
- Cada notificação gera leituras HTTP adicionais.
- Com o broker fora, o SignalR pode seguir conectado sem receber eventos; a
  conexão, sozinha, não prova que os dados estão atualizados.
- Executar várias instâncias da Api exige uma nova decisão.

Detalhes em aberto, a definir na spec compartilhada:

- Rota do hub, nome do evento e payload completo.
- Intervalo do polling.
- Se o polling também cobre o hub conectado com o broker fora.
