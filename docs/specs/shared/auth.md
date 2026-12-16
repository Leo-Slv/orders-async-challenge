# Fase 9: autenticação

Status: aprovada em 2026-12-16.
Plano: [auth-implementation-plan.md](auth-implementation-plan.md).

## O que

1. Uma pessoa cria a conta ou entra com e-mail e senha, e só então vê e cria pedidos.
2. `/orders`, o hub do SignalR e o assistente passam a exigir um token de acesso (JWT) de curta
   duração.
3. A sessão se renova sozinha, com um refresh token trocado a cada uso, e termina ao sair.
4. O login limita tentativas repetidas.

## Por quê

- Hoje a API é aberta, e as telas de login e registro só mostram o visual
  ([fase 8](../web/design.md)).
- O [ADR 0014](../../adr/0014-autenticacao-com-jwt-e-refresh-token-rotacionado.md) já definiu o
  modelo. Esta spec fecha o que ele deixou em aberto: rotas protegidas, contratos, cookie, CSRF,
  reuso do refresh token, conexão do hub, senha e limite de tentativas.
- **Critério central:** o fluxo completo funciona no navegador, com SignalR e polling autenticados.

## Quais rotas exigem token

| Rota | Acesso |
| --- | --- |
| `POST /orders`, `GET /orders`, `GET /orders/{id}` | com token |
| `GET /assistant`, `POST /assistant/questions` | com token |
| `/hubs/orders` | com token |
| `POST /auth/register`, `/auth/login`, `/auth/refresh`, `/auth/logout` | público |
| `GET /health/live`, `GET /health/ready` | público |
| `/openapi/v1.json`, `/scalar` | público: descrevem a API, sem dados |

- Token ausente, malformado, adulterado ou expirado recebe `401`, com o mesmo corpo.
- A API não tolera atraso de relógio: o token vale até o instante exato da expiração.
- Um endereço inexistente continua respondendo `404`.
- Todo usuário autenticado vê todos os pedidos, como define o ADR 0014.

## Contrato HTTP

### Registro e login

`POST /auth/register`, que responde `201`:

```json
{ "name": "Maria Silva", "email": "maria@example.com", "password": "uma senha longa" }
```

`POST /auth/login`, que responde `200`:

```json
{ "email": "maria@example.com", "password": "uma senha longa" }
```

As duas abrem uma sessão: gravam o cookie do refresh token e devolvem o mesmo corpo.

```json
{ "accessToken": "eyJ...", "expiresIn": 900, "user": { "name": "Maria Silva" } }
```

- `expiresIn` é a validade em segundos. Assim, o front-end não depende de o relógio do navegador
  estar certo.
- O refresh token nunca aparece no corpo.
- As respostas das rotas `/auth` levam `Cache-Control: no-store`.

| Campo | Regra | Mensagem |
| --- | --- | --- |
| `name` | texto não vazio, até 100 caracteres, sem caracteres de controle | as do padrão de Pedidos |
| `email` | texto não vazio, com formato de e-mail, até 254 caracteres | Informe um e-mail válido, como voce@empresa.com. |
| `password` | no registro, de 8 a 128 caracteres; espaços contam | A senha deve ter pelo menos 8 caracteres. |

- O e-mail é comparado e gravado sem espaços nas pontas e em minúsculas.
- No login, a API exige os dois campos preenchidos e os mesmos tamanhos máximos, para não calcular o
  hash de textos enormes. O tamanho mínimo da senha não é citado.

### Renovação

`POST /auth/refresh`, sem corpo, usa só o cookie. Responde `200` com o mesmo corpo do login e um
novo cookie.

### Saída

`POST /auth/logout`, sem corpo, encerra no servidor a sessão do cookie e o apaga. Responde `204`,
inclusive sem cookie ou com sessão já encerrada.

### Erros

Seguem o ProblemDetails existente.

| Status | `code` | Quando |
| --- | --- | --- |
| 400 | `validation_error` | campos inválidos no registro ou ausentes no login, com a mensagem de cada um |
| 401 | `unauthenticated` | rota protegida sem token válido |
| 401 | `invalid_credentials` | login recusado |
| 401 | `session_expired` | renovação recusada; o cookie é apagado |
| 409 | `email_already_registered` | registro com e-mail já usado |
| 409 | `refresh_conflict` | refresh token trocado há menos de 10 segundos |
| 429 | `login_rate_limited` | tentativas demais para o mesmo e-mail |

**Credenciais inválidas não revelam se o e-mail existe.** E-mail desconhecido e senha errada
recebem o mesmo status e o mesmo corpo, "E-mail ou senha incorretos.". A API calcula o hash também
para o e-mail desconhecido, para que o tempo de resposta não denuncie a diferença. O limite de
tentativas vale igual para os dois casos.

**O registro revela.** Sem confirmação por e-mail, que está fora do escopo, não há como recusar um
e-mail repetido sem dizer que ele já existe.

## Sessão e refresh token

- O refresh token é um valor aleatório de 256 bits. O banco guarda só o SHA-256 dele. Um hash
  rápido basta aqui, pois não há como adivinhar um valor desse tamanho; para senhas, não.
- Uma sessão dura 7 dias a partir do login, sem prorrogação. Renovar troca o token, não o prazo.
- Cada aparelho ou navegador tem sua própria sessão. Encerrar uma não afeta as outras.

| Refresh token apresentado | Resposta | Efeito na sessão |
| --- | --- | --- |
| atual | `200`, com novo par de tokens | continua |
| já trocado, há menos de 10 segundos | `409 refresh_conflict` | continua |
| já trocado, há 10 segundos ou mais | `401 session_expired` | **é revogada**, inclusive o token mais novo |
| ausente, desconhecido, vencido ou de sessão encerrada | `401 session_expired` | nada a fazer |

**Um token já trocado nunca rende outro**, nem dentro dos 10 segundos. Esse intervalo só evita
confundir um roubo com duas abas renovando ao mesmo tempo: nesse caso, o cookie novo já está no
navegador, e repetir o pedido funciona.

A revogação impede novas renovações. Um token de acesso já emitido vale até expirar, no máximo 15
minutos, como aceita o ADR 0014.

## Cookie, CORS e CSRF

O site fica em `localhost:3000` e a API em `localhost:8080`. São **origens** diferentes, por isso o
CORS é necessário. Mas são o mesmo **site**, pois a porta não conta, e por isso `SameSite=Strict`
não bloqueia o cookie entre elas.

| Atributo | Valor | Motivo |
| --- | --- | --- |
| Nome | `orderflow_refresh` | |
| `HttpOnly` | sim | fora do alcance do JavaScript |
| `SameSite` | `Strict` | outros sites não conseguem enviá-lo |
| `Path` | `/auth` | não vai para pedidos, hub nem páginas |
| `Secure` | quando `WEB_ORIGIN` é `https` | em `http://localhost`, o Safari recusa cookies `Secure` |
| `Domain` | ausente | só o host da API o recebe |
| Validade | o fim da sessão | |

- **CORS:** a origem continua única. Passam a ser aceitos credenciais e o cabeçalho
  `Authorization`. Só as chamadas a `/auth` enviam o cookie.
- O cabeçalho `Authorization` faz o navegador consultar a permissão de CORS antes das leituras. A
  API permite guardar essa resposta por 1 hora, para que o polling não dobre de requisições.
- **CSRF:** além do `SameSite`, `/auth/refresh` e `/auth/logout` recusam com `403` requisições de
  outra origem, como o hub já faz. Isso cobre o que `SameSite` não cobre: outra aplicação em
  `localhost`, em outra porta. Login e registro só aceitam JSON, que outra origem não consegue
  enviar sem a permissão do CORS.
- Site e API precisam usar o mesmo nome de host. `localhost` e `127.0.0.1` já não se misturam hoje.

## Comportamento no navegador

### Entrar e permanecer

- Sem sessão, `/` e `/orders/{id}` levam ao login, que depois devolve à página pedida. O retorno só
  aceita endereços do próprio site.
- O token de acesso fica só em memória. Ao carregar a página, o front-end o obtém com o cookie;
  enquanto isso, mostra o carregamento, sem piscar a tela de login.
- O cabeçalho mostra o nome do usuário e **Sair**.
- As telas de login e registro deixam de avisar que os pedidos são abertos. Mostram o envio em
  andamento, preservam os valores em caso de falha e levam o foco ao erro.

### Renovar

1. Uma chamada recebe `401`.
2. O front-end renova o acesso **uma vez** e repete a chamada. Várias chamadas simultâneas
   compartilham a mesma renovação.
3. Se a renovação for recusada, ou se a chamada repetida receber `401` de novo, a sessão acabou: a
   memória é limpa e a tela vai para o login, com o aviso "Sua sessão terminou. Entre de novo.".

Repetir `POST /orders` nesse caso é seguro: com `401`, a API não chegou a criar o pedido.

| Resultado da renovação | O que o front-end faz |
| --- | --- |
| `200` | segue com o novo token |
| `409` | tenta mais uma vez após 1 segundo; se repetir, trata como sessão encerrada |
| `401` | sessão encerrada: vai para o login |
| sem rede, tempo esgotado ou `5xx` | **não desloga**: mantém os dados e o aviso de falha atuais, e a próxima consulta tenta de novo |

Se a API estiver fora no carregamento da página, aparece o erro de conexão com **Tentar
novamente**, e não o login.

### Várias abas

As abas dividem o cookie, e cada uma tem seu token de acesso. Elas renovam uma de cada vez. Sair em
uma aba leva todas ao login.

### Sair

Encerra a sessão no servidor, limpa o token, os dados em cache e a conexão do hub, e volta ao
login. Se a API não responder, a tela avisa que não foi possível sair e mantém a sessão: dizer que
saiu deixaria um cookie válido no navegador.

### Tempo real e polling

- O token vai na query string, aceita só em `/hubs/orders`. Antes de conectar, o front-end renova
  o token se ele estiver vencido ou prestes a vencer.
- Quando o token de uma conexão expira, a API a encerra. O front-end reconecta em seguida, com um
  token novo, e relê os dados. Se a reconexão levar até 2 segundos, o indicador não muda.
- Sem o hub, o polling continua como reserva, com as mesmas regras de renovação.

## Limite de tentativas de login

- Até 5 tentativas por e-mail a cada 5 minutos, contando acertos e erros. Da sexta em diante, `429`
  mesmo com a senha certa, até a janela terminar.
- Outros e-mails não são afetados, nem quem já está com sessão aberta.
- Não há limite por endereço IP: no Docker, todos os acessos chegam à API com o mesmo, e uma pessoa
  bloquearia as demais.
- A contagem fica na memória da API, que já supõe uma única instância (ADR 0011). Reiniciar zera.
- Alguém pode bloquear o login de outra pessoa por 5 minutos, repetindo o e-mail dela. Aceito.

## Segurança

- Senhas com PBKDF2-HMAC-SHA512, 210.000 iterações e salt de 128 bits por senha. O custo fica
  gravado junto do hash; ao aumentá-lo, cada senha é atualizada no próximo login.
- JWT assinado com HMAC-SHA256. Emissor, público, assinatura, algoritmo e validade são conferidos.
  Ele leva só o id do usuário, sem nome nem e-mail.
- Senha, tokens, cookie e e-mail não vão para logs nem traces. Isso inclui a query string do hub.

## Configuração

| Variável | Uso | No `.env.example` |
| --- | --- | --- |
| `JWT_SIGNING_KEY` | chave de assinatura, com 32 bytes ou mais | valor fictício |
| `JWT_LIFETIME_MINUTES` | validade do token de acesso, de 1 a 60 minutos | `15` |

- Só a API as recebe. Com valor ausente ou inválido, ela não inicia, e o erro diz o nome da
  variável, nunca o valor.
- Trocar a chave invalida os tokens de acesso. As sessões continuam e se renovam.
- **Quem já tem um `.env` precisa acrescentar as duas variáveis.**

**Worker e Migrator não mudam de papel.** O Worker não recebe variável, pacote, serviço nem tabela
de autenticação. O Migrator só passa a criar as tabelas novas. As mensagens não levam usuário.

## Fora do escopo

- Confirmação de e-mail, recuperação e troca de senha, perfis, permissões e login social.
- Vínculo entre pedido e usuário.
- Lista de sessões, "sair de todos os aparelhos" e bloqueio permanente de conta.
- Revogação imediata de um token de acesso já emitido.
- Proteção das páginas no servidor do Next.js: elas não contêm dados, e quem protege é a API.

## Critérios de aceitação

1. Sem token, com token adulterado ou expirado, `/orders`, o assistente e o hub respondem `401`.
   Health, autenticação e documentação respondem sem token, e nenhuma outra rota é pública.
2. No navegador: registrar, criar um pedido, acompanhá-lo até Finalizado, sair e entrar de novo.
3. Com o token expirado de verdade, a tela renova e continua, sem passar pelo login nem recarregar.
4. Um refresh token já trocado é recusado. Reapresentado após 10 segundos, derruba a sessão, e o
   token mais novo também deixa de valer.
5. Duas renovações simultâneas com o mesmo token geram um único token novo. Duas abas abertas
   continuam logadas.
6. O SignalR conecta com token e volta sozinho após a expiração. Com o hub fora, o polling
   acompanha o pedido até Finalizado.
7. Sair revoga a sessão no servidor, limpa os dados e leva ao login. Voltar no histórico ou abrir
   `/` não mostra pedidos. As outras abas também saem.
8. API fora do ar ou com erro não desloga ninguém.
9. A sexta tentativa no mesmo e-mail recebe `429`; outro e-mail continua entrando.
10. E-mail desconhecido e senha errada recebem respostas idênticas.
11. O cookie tem os atributos da tabela, o navegador o envia de `localhost:3000` para
    `localhost:8080`, e outra origem recebe `403`.
12. O banco não contém senha nem refresh token em texto puro. Logs e traces não contêm senha,
    tokens nem e-mail.
13. O Worker sobe e processa pedidos sem nenhuma configuração de autenticação.
14. Login, registro e cabeçalho funcionam por teclado e sem violações WCAG A ou AA.
15. Um clone limpo sobe com `cp .env.example .env` e `docker compose up --build`.

## Decisões aprovadas

| # | Questão | Recomendação | Alternativa |
| --- | --- | --- | --- |
| 1 | Refresh token reapresentado em menos de 10 segundos | recusar com `409`, sem revogar: evita deslogar quem usa duas abas | revogar sempre: mais rígido, mas duas abas ou uma recarga no momento errado encerram a sessão |
| 2 | Duração da sessão | 7 dias fixos desde o login | prorrogar a cada uso: quem usa sempre nunca entra de novo, mas um cookie roubado também não vence |
| 3 | Limite de login | 5 por e-mail a cada 5 minutos, em memória | acrescentar limite por IP, que no Docker seria um limite para todos juntos |
| 4 | Scalar e OpenAPI | públicos, com campo para informar o token | exigir token: esconderia a documentação de quem avalia o projeto |
| 5 | Registro | já entra, como a tela promete | voltar ao login após criar a conta |
| 6 | API fora do ar ao sair | avisar e manter a sessão | limpar só a tela: o cookie continuaria valendo |
