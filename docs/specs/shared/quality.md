# Fase 6: qualidade e observabilidade

Status: aprovada em 2026-12-16.
Plano: [quality-implementation-plan.md](quality-implementation-plan.md).

## O que

1. Cada pedido gera um único trace, que começa no `POST /orders`, passa pelo Worker e termina
   no aviso de `Finalizado` enviado pela API às telas. O trace é consultado no Jaeger.
2. Os testes passam a cobrir o tracing e os contratos que ainda não têm golden file.
3. O CI comprova o trace na stack completa.

## Por quê

- Tracing ponta a ponta (+2), golden tests (+2) e testes de integração com dependências reais
  (+1) são diferenciais do enunciado.
- O Jaeger está na stack desde a fase 1, mas não recebe nada.
- Hoje, para saber por que um pedido demorou, é preciso cruzar logs de dois processos.
- **Critério central:** um único trace vai da API ao Worker, e o CI passa.

## Situação atual

| Item | Já existe | Falta |
| --- | --- | --- |
| Tracing | container do Jaeger e `OTEL_EXPORTER_OTLP_ENDPOINT`, sem uso | toda a instrumentação |
| Golden tests | respostas de pedidos, dois erros, mensagens e envelopes dos dois eventos | aviso do SignalR e documento OpenAPI |
| Integração (Testcontainers) | API, migrations, outbox, retry, recuperação, concorrência e tempo real | tracing e atualização do banco da fase 5 |
| Playwright | criação, lista, detalhe, tempo real, fallback, queda de rede, layout e acessibilidade | pedido criado na tela até o trace no Jaeger |
| CI | build, testes, formatação, stack completa, Playwright e quedas de broker e Worker | verificação do trace |

Os cenários já cobertos não são reescritos.

## Trace de um pedido

```text
POST /orders                          orderflow-api
├─ comandos SQL da criação            orderflow-api
└─ relay de OrderCreated              orderflow-worker
   └─ publicação                      orderflow-worker
      └─ processamento (cerca de 5 s) orderflow-worker
         ├─ comandos SQL              orderflow-worker
         └─ relay de OrderStatusChanged, uma vez por mudança
            └─ publicação             orderflow-worker
               └─ entrega do aviso    orderflow-api
```

- A outbox guarda o contexto de trace junto com a mensagem. Por isso o trace continua mesmo que
  a publicação ocorra depois, por outra instância ou após a volta do broker.
- O contexto segue o padrão W3C e viaja no header `traceparent` da mensagem. O corpo do
  envelope não muda.
- Cada nova tentativa ou reentrega aparece como outro processamento no mesmo trace. Uma
  tentativa que falha aparece com erro.
- `TraceId` e `CorrelationId` são diferentes: o primeiro identifica a execução, e o segundo, o
  pedido. Os spans de mensagens levam o id do pedido no atributo
  `messaging.message.conversation_id`, que permite encontrar o trace no Jaeger.
- Mensagens sem contexto, ou com contexto inválido, são processadas normalmente e iniciam outro
  trace. Isso inclui as que já estavam na outbox antes desta fase.

### O que não gera trace

- Health checks e a conexão do SignalR, que fica aberta por tempo indeterminado.
- A busca periódica do relay na outbox, que ocorre a cada segundo em cada Worker.

### Dados nos traces

Os traces não contêm cliente, produto, valor, corpo de mensagens, parâmetros de SQL, senhas
nem mensagens de exceção do processamento. O texto dos comandos SQL aparece, sem os valores.

### Configuração e falhas

- `OTEL_EXPORTER_OTLP_ENDPOINT` define o destino. Vazia ou ausente, o tracing fica desligado e o
  sistema funciona igual. Com valor inválido, API e Worker não iniciam e informam o nome da
  variável.
- Com o Jaeger fora, pedidos são criados e processados normalmente. Os traces do período se
  perdem. Ele não entra nos health checks da API nem do Worker.
- Todos os traces são gravados, sem amostragem. O Jaeger os mantém em memória: reiniciá-lo
  apaga o histórico.

### Logs

Os logs da API e do Worker passam a mostrar o `TraceId` quando houver um, para ir do log ao
trace.

## Golden tests

| Arquivo novo | Contrato fixado |
| --- | --- |
| `Order_status_notification.json` | aviso enviado pelo SignalR; também lido pelos testes do front-end |
| `OpenApi.json` | documento OpenAPI completo, para que nenhuma mudança de contrato passe despercebida |

Os arquivos aprovados continuam mudando somente à mão.

## Fora do escopo

- Métricas e exportação de logs (decisão 2).
- Tracing no navegador e no Migrator (decisão 3).
- Dashboards, alertas e armazenamento durável de traces.
- Mudanças no contrato HTTP, no corpo das mensagens ou nas telas.
- Testes de carga, medição de cobertura e assistente de IA.

## Critérios de aceitação

1. **Na stack completa**, um pedido criado pela tela tem um único trace no Jaeger, com spans de
   `orderflow-api` e `orderflow-worker`: requisição, relay, publicação, processamento e entrega
   dos dois avisos.
2. O trace é encontrado pelo id do pedido, e cada span tem seu pai no mesmo trace.
3. **Broker fora:** um pedido criado nesse período mantém o trace da sua requisição quando é
   processado.
4. **Retry:** as tentativas de uma mensagem ficam no mesmo trace, e as que falham têm erro.
5. Mensagens sem `traceparent`, ou com valor inválido, são processadas.
6. Uma mensagem pendente no banco da fase 5 é publicada depois da migration.
7. Com o Jaeger parado, ou com o tracing desligado, pedidos chegam a `Finalizado`, e
   `/health/ready` responde `Healthy`.
8. Health checks, a conexão do hub e um Worker ocioso não geram traces.
9. Nenhum span contém cliente, produto, valor, senha ou mensagem interna de exceção.
10. Os dois golden files novos são comparados com a saída real, e o do aviso também é validado
    pelo schema do front-end.
11. Os testes das fases anteriores continuam passando, e o CI verifica o critério 1.

## Decisões aprovadas

As recomendações abaixo foram aprovadas com a spec.

| # | Questão | Recomendação | Alternativa |
| --- | --- | --- | --- |
| 1 | Ligação entre quem publica e quem consome | pai e filho: um único trace, como pede o critério da fase | links entre traces separados, sugeridos pelo OpenTelemetry para lotes: exigiriam navegar entre traces |
| 2 | Métricas | não incluir: o enunciado não pede, e o Jaeger não as armazena; `backend/CLAUDE.md` passa a dizer isso | incluir Prometheus: mais um serviço, sem requisito que o use |
| 3 | Tracing no Migrator | não incluir: ele não participa de um pedido e roda antes de o Jaeger estar pronto | incluir: traces seriam perdidos, ou a subida da stack esperaria o Jaeger |
| 4 | Golden do OpenAPI completo | incluir: revela qualquer mudança de contrato | manter só os testes atuais: evitam revisar o arquivo quando um pacote muda o formato gerado |
