# Fase 5: status em tempo real

Status: aprovada em 2026-12-15.
Plano: [realtime-implementation-plan.md](realtime-implementation-plan.md).

> **Atualização da fase 9:** o hub exige token, e a API encerra a conexão quando ele expira. A tela
> reconecta com outro, e o indicador só muda se isso falhar ou levar mais de 2 segundos. Veja
> [autenticação](auth.md).

## O que

As telas passam a ser avisadas quando o status de um pedido muda, em vez de perguntar à API a
cada 2 segundos:

1. O Worker grava a mudança de status e, na mesma transação, o evento `OrderStatusChanged` na
   outbox. O relay o publica no RabbitMQ.
2. A API consome o evento em uma fila própria e avisa os navegadores conectados por SignalR.
3. O navegador, ao receber o aviso, relê os dados por HTTP.

Sem SignalR, as telas usam o polling da [fase 4](orders-web.md).

## Por quê

- Atualização em tempo real com fallback é um diferencial do enunciado (+3).
- O polling mostra cada mudança com até 2 segundos de atraso e consulta a lista inteira mesmo
  quando nada mudou.
- **Critério central:** o status muda sem recarregar a página, com e sem SignalR.

## Evento

Segue o envelope da [fase 3](../backend/messaging.md):

```json
{
  "messageId": "0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c49",
  "correlationId": "0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c47",
  "eventType": "OrderStatusChanged",
  "occurredAt": "2026-12-15T13:45:31.123456Z",
  "payload": {
    "orderId": "0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c47",
    "status": "Processing",
    "version": 2
  }
}
```

- Há um evento para `Processing` e outro para `Completed`. A criação continua representada
  por `OrderCreated`.
- `occurredAt` é o instante gravado no histórico.
- Só uma mudança gravada gera evento. Reentregas, retomadas e disputas perdidas não geram.
- A fila da API é separada da fila de pedidos: uma não atrasa a outra.
- Um aviso antigo não tem utilidade. Os que a API não consumir em 1 minuto são descartados, e
  um aviso que falhar não é repetido. Nenhum dado se perde, pois o estado está no banco.

## Conexão com o navegador

| Item | Valor |
| --- | --- |
| Endereço | `/hubs/orders`, na API |
| Mensagem | `OrderStatusChanged`, com `{ "orderId": "...", "version": 2 }` |
| Transporte | somente WebSocket |
| Sentido | só da API para o navegador; o hub não aceita comandos |

- A mensagem não leva o status: ela diz o que reler, e a API HTTP continua sendo a fonte de
  verdade.
- O CORS não protege WebSockets. Por isso, a API confere a origem e recusa com 403 uma página
  que não seja a de `WEB_ORIGIN`. Sem `WEB_ORIGIN`, recusa todas.
- As regras de CORS da fase 4 não mudam.
- O endereço vem de `NEXT_PUBLIC_API_URL`. Não há variável de ambiente nova.

## Comportamento das telas

Uma única conexão atende a lista e o detalhe e continua aberta ao navegar entre eles.

### Ao receber um aviso

- A lista e o detalhe daquele pedido são atualizados.
- Se a tela já tem a mesma versão do pedido, ou uma mais nova, o aviso é ignorado.
- Avisos em sequência não disparam uma consulta cada: há no máximo uma em andamento por tela
  e, se algo chegou durante ela, mais uma ao final.
- Com a aba em segundo plano, nada é consultado. Ao voltar, os dados são atualizados na hora,
  como hoje.
- Destaque e anúncio das mudanças seguem as regras da fase 4.

### Quando consultar

| Situação | Intervalo |
| --- | --- |
| Conectado, e a última consulta funcionou | 30 segundos, como conferência |
| Conectando, desconectado ou última consulta com falha | os da fase 4: 2 ou 10 segundos |
| Detalhe de um pedido finalizado ou não encontrado | não consulta, com ou sem conexão |

A conferência existe porque a conexão não prova que os avisos estão chegando. Com o RabbitMQ
fora, o SignalR segue conectado, mas a API não recebe os eventos. Ela também mostra pedidos
criados em outra tela enquanto o Worker está parado.

### Queda e reconexão

- As telas não esperam a conexão para carregar: ela é aberta em paralelo.
- Ao conectar, e a cada reconexão, os dados são atualizados na hora, pois um aviso pode ter
  sido perdido.
- A reconexão é tentada de imediato e depois após 2, 5 e 10 segundos, seguindo a cada 10
  segundos, sem limite. Vale também para a primeira conexão.
- Uma conexão que cai sem avisar, como em uma queda de rede, é percebida em até 15 segundos.

### Indicador

O texto atual do indicador passa a dizer o modo:

| Situação | Texto |
| --- | --- |
| Conectado | "Atualização em tempo real ativa." |
| Primeira conexão em andamento | "Atualização automática ativa." |
| Sem conexão | "Tempo real indisponível. Os dados são consultados periodicamente." |
| Última consulta com falha | o aviso atual de dados desatualizados |
| Detalhe de um pedido finalizado | o texto atual |

A troca de modo é anunciada a leitores de tela, sem mover o foco.

## Saúde da API

`/health/ready` passa a informar também o consumidor de avisos (`order-notifications`). Fora,
ele resulta em `Degraded`, ainda com 200: a API continua atendendo, e as telas consultam.

## Fora do escopo

- Várias instâncias da API. Cada aviso chega a uma só, e as telas conectadas às outras
  dependeriam da conferência (ADR 0004).
- Transportes alternativos do SignalR, como long polling.
- Autenticação do hub e avisos por cliente ou por pedido: todos os navegadores recebem todos.
- Tracing e assistente de IA.
- Mudanças no contrato HTTP ou no banco.

## Critérios de aceitação

1. **Com SignalR:** no navegador, contra a stack real, um pedido passa por `Processando` e
   chega a `Finalizado` sem recarregar a página e sem o polling de 2 segundos, na lista e no
   detalhe.
2. **Sem SignalR:** com a conexão bloqueada, o mesmo acontece pelo polling, e o indicador
   informa o modo.
3. Se a conexão cai durante o processamento, o polling assume. Quando ela volta, os dados são
   atualizados, e o polling de 2 segundos para.
4. Cada mudança efetiva grava um único evento na mesma transação. Se a gravação falha, nem a
   mudança nem o evento existem. Reentrega, retomada e disputa não geram eventos extras.
5. A mensagem publicada tem o formato definido, com `correlationId` igual ao `id` do pedido.
6. A API avisa todos os navegadores conectados, e os eventos não passam pela fila de pedidos.
7. **API parada:** pedidos continuam sendo processados e seus eventos, publicados. Ao voltar,
   as telas se reconectam e se atualizam sozinhas.
8. **Broker fora com o navegador conectado:** uma mudança gravada aparece em até 30 segundos,
   mais o tempo da consulta. Quando o broker volta, os avisos voltam sem reiniciar a API.
9. Um evento ilegível ou de tipo desconhecido é descartado com registro em log, e os seguintes
   são entregues.
10. Avisos repetidos, atrasados ou fora de ordem não fazem a tela regredir nem geram consultas
    desnecessárias. Uma rajada respeita o limite de consultas.
11. Uma página de outra origem não consegue se conectar ao hub; a de `WEB_ORIGIN` consegue.
12. Há uma única conexão por aba, inclusive ao navegar entre lista e detalhe.
13. `/health/ready` da API reflete o consumidor de avisos e volta a `Healthy` sozinho.
14. Os testes das fases anteriores continuam passando, e o CI executa os critérios 1, 2 e 3.

## Decisões aprovadas

As recomendações abaixo foram aprovadas com a spec.

| # | Questão | Recomendação | Alternativa |
| --- | --- | --- | --- |
| 1 | Transporte | só WebSocket: dispensa a negociação HTTP e mantém o CORS restrito; onde ele não passar, o polling já cobre | transportes padrão do SignalR: exigem liberar mais cabeçalhos e métodos no CORS e criam um segundo fallback |
| 2 | Polling com a conexão ativa | conferência a cada 30 segundos, que cobre o broker fora | nenhum: menos consultas, mas a tela poderia ficar parada em `Processando` sem avisar |
| 3 | Avisos não entregues | fila durável com validade de 1 minuto, sem retry nem fila de falhas | o mesmo retry da fila de pedidos: repetiria avisos que já não servem |
| 4 | Conteúdo do aviso | `orderId` e `version`; a tela relê por HTTP | enviar o pedido completo: menos consultas, mas duas fontes de verdade |
