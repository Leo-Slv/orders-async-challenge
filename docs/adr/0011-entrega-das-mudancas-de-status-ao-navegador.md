# ADR 0011: entrega das mudanças de status ao navegador

## Status

Aceito em 2026-12-15.

## Contexto

O ADR 0004 escolheu SignalR com fallback por polling e deixou em aberto a rota, a mensagem e o
que fazer quando a conexão está ativa, mas o broker está fora. O relay só conclui uma
publicação se houver uma fila de destino (ADR 0008), e o CORS de origem única (ADR 0009) não
protege WebSockets.

## Decisão

- **Evento:** cada mudança de status grava `OrderStatusChanged` na outbox, na mesma transação.
- **Fila:** `orderflow.order-notifications`, durável e do tipo quorum, com validade de 1 minuto
  por mensagem. Worker e API a declaram, para que a publicação não dependa de a API já ter
  subido.
- **Falhas:** um aviso que falha é registrado em log e descartado, sem retry nem fila de
  falhas.
- **Hub:** `/hubs/orders`, só com WebSocket e sem métodos que o navegador possa chamar. O aviso
  leva `orderId` e `version`; o navegador relê os dados por HTTP.
- **Origem:** a API recusa com 403 conexões de páginas fora de `WEB_ORIGIN`. Sem essa
  configuração, recusa todas as páginas.
- **Conferência:** com a conexão ativa, as telas ainda consultam a API a cada 30 segundos. Sem
  ela, valem os intervalos do ADR 0010.

## Alternativas

- **Transportes padrão do SignalR:** funcionam onde WebSocket é bloqueado, mas exigem liberar
  mais cabeçalhos e métodos no CORS e criam um segundo fallback além do polling.
- **Fila temporária, criada pela API:** não acumula avisos, mas sem a API no ar os eventos não
  teriam destino e ficariam pendentes na outbox.
- **Retry e fila de falhas, como nos pedidos:** repetiriam avisos que já perderam a utilidade.
- **Nenhuma consulta com a conexão ativa:** com o broker fora, a tela ficaria parada sem
  avisar.
- **Enviar o pedido completo no aviso:** menos consultas, mas duas fontes de verdade.

## Consequências

- Um aviso pode se perder. A tela se corrige na conferência ou na reconexão.
- Com o broker fora e a conexão ativa, uma mudança pode levar cerca de 30 segundos para
  aparecer.
- Cada pedido passa a gerar três mensagens na outbox.
- Todos os navegadores recebem todos os avisos. Isso e a fila única supõem uma só instância da
  API; com várias, é preciso rever a fila e adotar um backplane.
- Os ADRs 0004, 0008, 0009 e 0010 continuam válidos; este os complementa.
