# ADR 0009: acesso do navegador à API com CORS de origem única

## Status

Aceito em 2026-12-15. Substituído em parte pelo
[ADR 0014](0014-autenticacao-com-jwt-e-refresh-token-rotacionado.md), quanto às credenciais.

## Contexto

O front-end chama a API direto do navegador, sem BFF. Os dois são servidos em portas
diferentes, portanto em origens diferentes, e o navegador bloqueia as chamadas se a API não
as autorizar.

## Decisão

- A API libera uma única origem, lida de `Cors:WebOrigin`. No Compose, o valor vem de
  `WEB_ORIGIN`.
- São liberados `GET`, `POST` e o cabeçalho `Content-Type`, sem credenciais, pois a aplicação
  não usa cookies nem autenticação.
- Sem a configuração, nenhuma origem é liberada. Com valor inválido, inclusive `*`, a API não
  inicia.
- O CORS é aplicado antes do tratamento de erros, para que respostas 4xx e 5xx também cheguem
  ao front-end com o `code`.

## Alternativas

- **Qualquer origem (`*`):** dispensa configuração, mas deixa qualquer site aberto no mesmo
  navegador ler e criar pedidos.
- **Lista de origens:** sem uso com um único front-end.
- **Proxy no Next.js ou proxy reverso:** evita CORS, mas acrescenta uma camada que as
  diretrizes excluem e que também precisaria transportar o SignalR.

## Consequências

- `WEB_ORIGIN` precisa acompanhar `WEB_PORT`. `localhost` e `127.0.0.1` são origens
  diferentes, e só a configurada funciona.
- CORS protege a leitura por outros sites no navegador; não substitui autenticação.
- O cliente SignalR envia credenciais por padrão. A fase que o introduzir precisa desligar
  essa opção ou rever esta decisão.
