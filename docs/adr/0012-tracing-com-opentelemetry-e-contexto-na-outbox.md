# ADR 0012: tracing com OpenTelemetry e contexto na outbox

## Status

Aceito em 2026-12-16.

## Contexto

Um pedido passa pela API, pela outbox, pelo Worker e volta à API como aviso. O relay publica a
mensagem depois da requisição, em outro processo e às vezes muito mais tarde (ADR 0003). Sem
guardar o contexto, o trace terminaria na gravação do pedido.

O ADR 0002 previa o contexto de trace nas mensagens, e o Jaeger já estava na stack (ADR 0006).

## Decisão

- **Contexto:** a outbox guarda o `traceparent` W3C da operação que gerou o evento, em uma coluna
  opcional. O relay o usa como pai da publicação, e ele segue no header da mensagem. O corpo do
  envelope não muda.
- **Um trace por pedido:** quem consome é filho de quem publicou. Retries, reentregas e avisos
  ficam no mesmo trace.
- **Instrumentação:** a nativa do ASP.NET Core, do Npgsql e do RabbitMQ.Client. Só o relay tem um
  span próprio, que liga a publicação à outbox.
- **Exportação:** OTLP para o Jaeger, sem amostragem. `OTEL_EXPORTER_OTLP_ENDPOINT` vazia desliga
  o tracing. O Jaeger não é dependência de nenhum serviço nem entra nos health checks.
- **Fora dos traces:** health checks, conexão do SignalR, busca periódica do relay e Migrator.
- **Dados:** os spans não levam dados do pedido além do id, parâmetros de SQL nem mensagens de
  exceção do processamento.
- **Métricas:** não são exportadas.

## Alternativas

- **Links entre traces separados:** indicados quando uma operação consome um lote. Aqui cada
  mensagem é tratada sozinha, e seguir um pedido exigiria navegar entre traces.
- **Contexto no corpo do evento:** misturaria dado técnico com o contrato de negócio.
- **Spans próprios para publicar e consumir:** repetiriam o que o cliente RabbitMQ já faz.
- **Pacote `RabbitMQ.Client.OpenTelemetry`:** só tem versões RC, e registrar as fontes do cliente
  basta.
- **Prometheus para métricas:** mais um serviço, sem requisito que o use. O Jaeger não armazena
  métricas.

## Consequências

- O trace de um pedido é encontrado no Jaeger pelo id do pedido, no atributo
  `messaging.message.conversation_id`.
- Mensagens gravadas antes da coluna, ou sem contexto válido, são processadas em outro trace.
- Com o Jaeger fora, os traces do período se perdem, e os pedidos seguem normalmente.
- O Jaeger guarda os traces em memória. Um ambiente com mais volume exigiria armazenamento
  próprio e amostragem.
- Quem chama a API pode enviar um `traceparent`, e o trace continua o de quem chamou.
- Os ADRs 0002, 0003 e 0008 continuam válidos; este os complementa.
