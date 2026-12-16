# ADR 0014: autenticação com JWT e refresh token rotacionado

## Status

Aceito em 2026-12-16.

## Contexto

Até a fase 8, a API é aberta, e as telas de login e registro são só visuais. A fase 9 inclui
registro e login. O enunciado não pede autenticação: ela é uma decisão do projeto.

O navegador chama a API direto, de outra origem e sem BFF (ADR 0009). Por isso, não há um servidor
do front-end para guardar a sessão. O hub aceita só WebSocket (ADR 0011), e o navegador não permite
enviar o cabeçalho `Authorization` ao abrir essa conexão.

## Decisão

- **Token de acesso:** JWT com validade de 15 minutos, enviado no cabeçalho `Authorization`. O
  front-end o mantém só em memória, nunca em `localStorage`, `sessionStorage` ou cookie legível.
- **Refresh token:** fica em cookie `HttpOnly`, fora do alcance do JavaScript. Cada uso o troca por
  um novo e invalida o anterior. O banco guarda só o hash.
- **Senhas:** guardadas com hash de algoritmo adaptativo, com salt por senha e custo ajustável.
  Nunca em texto puro nem com hash rápido, como SHA-256.
- **Usuário:** entidade de autenticação, não um módulo de gestão de clientes. O cliente continua
  sendo um atributo do pedido.
- **Pedidos:** sem vínculo com o usuário. O pedido não registra quem o criou, e as consultas não
  filtram por usuário.
- **SignalR:** o token de acesso segue por query string, aceito apenas na rota do hub,
  `/hubs/orders`. Nas demais rotas, só vale o cabeçalho.
- **CORS:** a origem continua única, mas a API passa a aceitar credenciais e o cabeçalho
  `Authorization`. Isto substitui, no ADR 0009, a regra "sem credenciais".
- **Fora do escopo:** confirmação de e-mail, recuperação de senha, perfis e permissões, login
  social, BFF e painel admin.

## Alternativas

- **Token em `localStorage`:** sobrevive à recarga da página, mas pode ser copiado por qualquer
  script injetado nela.
- **Só um JWT de longa duração:** dispensa o refresh token, mas não pode ser revogado sem consultar
  o banco a cada requisição, e um vazamento valeria por muito tempo.
- **Sessão no servidor, só com cookie:** revogação imediata, inclusive no hub, sem token na query
  string. Exige consultar a sessão a cada requisição e proteger todas as escritas contra CSRF.
- **BFF guardando os tokens:** nenhum token chega ao navegador, mas acrescenta uma camada que as
  diretrizes excluem e que também precisaria transportar o SignalR.
- **Refresh token sem rotação:** mais simples com várias abas, mas um token copiado valeria até
  expirar.
- **Pedidos por usuário:** exigiria mudar o contrato, os dados existentes, os avisos e as consultas
  do assistente, sem requisito que o peça.

## Consequências

- Ao recarregar a página, o token de acesso se perde, e o front-end pede outro com o cookie.
- Depois de sair, um token de acesso já emitido continua válido por até 15 minutos.
- O JavaScript não lê o refresh token, mas um script injetado ainda pode agir em nome do usuário
  enquanto a página estiver aberta.
- O navegador envia o cookie sozinho. As rotas que o usam precisam de proteção contra CSRF.
- Com a rotação, duas abas ou requisições simultâneas podem usar o mesmo refresh token. O
  front-end e a API precisam tratar essa disputa sem encerrar a sessão por engano.
- Query strings costumam aparecer em logs. O token do hub não pode ir para logs nem traces.
- Todo usuário autenticado vê todos os pedidos e recebe todos os avisos. O login identifica quem
  acessa, mas não separa dados.
- A chave de assinatura do JWT é um novo segredo, lido de variável de ambiente só pela API.
- Surgem tabelas de usuários e de refresh tokens, com migration.
- Os ADRs 0004, 0010 e 0011 continuam válidos. O 0009 também, exceto quanto às credenciais.

Detalhes em aberto, a definir na spec compartilhada:

- Quais rotas exigem login.
- Algoritmo de hash de senha e seus parâmetros.
- Validade do refresh token e o que fazer quando um token já trocado reaparece.
- Atributos do cookie (`Secure`, `SameSite`, `Path`) e proteção contra CSRF.
- O que acontece com a conexão do hub quando o token expira.
- Limite de tentativas de login.
- Rotas, campos e códigos de erro.
