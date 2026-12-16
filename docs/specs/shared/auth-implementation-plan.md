# Fase 9: autenticação — plano de implementação

Status: aprovado em 2026-12-16.
Spec: [auth.md](auth.md).
Branch: `phase/9-auth`, a partir de `main` com a fase 8 integrada.

## ADR

**Não exige outro ADR.** O
[ADR 0014](../../adr/0014-autenticacao-com-jwt-e-refresh-token-rotacionado.md) já decidiu JWT,
refresh token rotacionado em cookie, token do hub na query string e CORS com credenciais. Ele
delega a esta spec os detalhes restantes, e todos estão nela. O pacote novo é consequência do JWT.

Uma mudança que contrarie o ADR 0014, como guardar o token em `localStorage` ou usar um BFF,
exigiria outro.

## Dependência nova

| Pacote | Versão | Projeto | Uso |
| --- | --- | --- | --- |
| `Microsoft.AspNetCore.Authentication.JwtBearer` | 10.0.16 | só Api | validar o JWT |

A emissão usa `Microsoft.IdentityModel.JsonWebTokens`, que vem com ele. O hash de senha usa
`PasswordHasher<T>`, que já faz parte do ASP.NET Core. `OrderFlow.Core` e o front-end não recebem
pacotes.

## Decisões técnicas

### Divisão entre Core e Api

Como no assistente, o Core tem as regras, e a Api, os adapters.

- **Core, `Modules/Auth/`:** `User` e `Session` no domínio; casos de uso de registro, login,
  renovação e saída; persistência; abstração `IPasswordHasher`. Não conhece JWT, cookie nem HTTP.
- **Api, `Modules/Auth/Infrastructure/`:** configuração e emissão do JWT, validação e hash de senha.
- **Api, `Modules/Auth/Presentation/`:** controller, contratos, cookie e limite de login.

O Worker referencia o Core e, portanto, carrega o assembly com as classes do módulo, mas não
registra nem usa nenhuma. Pacotes e configuração ficam na Api. Testes garantem isso.

### Persistência

`AuthDbContext` próprio, no schema `auth`, com histórico de migrations no mesmo schema. Sem isso, os
dois contextos dividiriam a tabela de histórico.

| Tabela | Colunas |
| --- | --- |
| `users` | `id`, `name`, `email` (único), `password_hash`, `created_at` |
| `sessions` | `id`, `user_id`, `created_at`, `expires_at`, `revoked_at`, `version` |
| `refresh_tokens` | `token_hash` (chave), `session_id`, `created_at`, `used_at` |

- `Session` é o agregado que decide o resultado da renovação. `version` é o token de concorrência:
  de duas renovações simultâneas, uma grava, e a outra relê e encontra o token já trocado.
- E-mail repetido em registros simultâneos é barrado pelo índice único e vira `409`.
- O login remove as sessões vencidas do mesmo usuário, para que não se acumulem.
- O registro do módulo tem duas partes: persistência, usada por Api e Migrator, e casos de uso, só
  na Api. `AddPostgres` passa a aceitar ser chamado pelos dois módulos.
- O Migrator aplica os dois contextos, primeiro Orders e depois Auth.

### Validação do token

- `MapControllers` e o hub exigem autenticação; só o controller de Auth é anônimo. Não há política
  global de fallback, que transformaria `404` em `401`. Um teste lista todos os endpoints e falha se
  um novo ficar público.
- Ordem: CORS, erros, checagem de origem, autenticação, autorização, limite de requisições. Assim,
  o `401` é legível pelo front-end e não consome o limite do assistente.
- O corpo do `401` sai de `ApiProblems`. O cabeçalho `WWW-Authenticate` não leva o motivo.
- A validade é conferida com `TimeProvider`, sem tolerância, o que também permite testar a expiração
  com relógio fixo.
- O token na query string só é lido em `/hubs/orders`. `CloseOnAuthenticationExpiration` encerra a
  conexão na expiração.

### Cookie e origem

- `UseWebOriginCheck`, hoje só do hub, passa a cobrir `/auth/refresh` e `/auth/logout`. Login e
  registro ficam fora, para que o Scalar consiga obter um token.
- A renovação não tem corpo nem cabeçalho próprio. Por isso dispensa a consulta de CORS e pode usar
  `keepalive`: ela termina, e o cookie novo é gravado, mesmo se a página for recarregada no meio.

### Limite de login

`PartitionedRateLimiter` do próprio .NET, com o e-mail normalizado como chave, consultado pelo
controller depois da validação e antes do hash. O middleware não serve aqui, pois age antes de o
corpo ser lido.

### Front-end

- **`src/lib/auth/`:** sessão em memória, renovação e avisos entre abas. Fica em `lib` porque o
  cliente HTTP, o hub e a feature a utilizam. Sem biblioteca de estado: `useSyncExternalStore`.
- **Renovação única:** uma promessa compartilhada na aba e Web Locks entre abas. Se a API recusou um
  token que outra chamada já trocou, a chamada só é repetida.
- **`api-client`:** acrescenta o cabeçalho, trata o `401` de rotas protegidas e repete uma vez. As
  rotas `/auth` usam uma função separada, com credenciais e sem renovação.
- **Proteção:** um componente no layout de `(app)` só monta consultas e hub com sessão ativa.
  Desmontá-lo ao sair descarta o cache e fecha a conexão.
- **Saída entre abas:** `BroadcastChannel`, só com o aviso, sem dados.
- **Hub:** `accessTokenFactory` renova antes de conectar, pois o navegador não informa o motivo de
  uma recusa de WebSocket. A perda de uma conexão estável só muda o indicador depois de 2 segundos.

## Arquivos

### Back-end (em `backend/`)

| Arquivo | Conteúdo |
| --- | --- |
| `src/OrderFlow.Core/Modules/Auth/` | domínio, casos de uso, persistência, migration e registro |
| `src/OrderFlow.Core/Shared/Postgres/PostgresDependencyInjection.cs` | registro repetível |
| `src/OrderFlow.Api/Modules/Auth/` | JWT, hash de senha, controller, contratos, cookie e limite |
| `src/OrderFlow.Api/Modules/Orders/Presentation/Realtime/OrderRealtime.cs` | exigência de token e fim na expiração |
| `src/OrderFlow.Api/Modules/*/Presentation/*Controller.cs` | `401` documentado |
| `src/OrderFlow.Api/Cors/WebOriginCors.cs` | credenciais, `Authorization`, cache de 1 hora e rotas de cookie |
| `src/OrderFlow.Api/Errors/ApiProblems.cs` | erros novos |
| `src/OrderFlow.Api/Program.cs`, `OrderFlow.Api.csproj`, `Directory.Packages.props` | registro, ordem e pacote |
| `src/OrderFlow.Migrator/Program.cs` | segundo contexto |
| `tests/OrderFlow.UnitTests/Auth/` | sessão, validação e casos de uso |
| `tests/OrderFlow.IntegrationTests/Auth/` | rotas, cookie, renovação, reuso, limite e proteção |
| `tests/OrderFlow.IntegrationTests/` (existentes) | chave de teste, cliente autenticado, CORS, hub e Migrator |
| `tests/OrderFlow.IntegrationTests/Orders/Goldens/` | `OpenApi.json` e respostas de Auth, revisados à mão |
| `tests/OrderFlow.ArchitectureTests/` | Worker sem autenticação |

### Front-end (em `web/`)

| Arquivo | Conteúdo |
| --- | --- |
| `src/lib/auth/` | sessão, renovação e abas |
| `src/lib/http/api-client.ts` | cabeçalho, renovação e chamadas de `/auth` |
| `src/features/auth/` | api, schemas, envio dos formulários, proteção e menu do usuário |
| `src/features/orders/realtime/connection.ts` | token e espera de 2 segundos |
| `src/features/errors/lib/error-message.ts` | mensagens dos códigos novos |
| `src/app/(app)/layout.tsx`, `src/app/(auth)/` | proteção e textos |
| `src/components/site-header.tsx`, `src/lib/routes/index.ts` | nome, **Sair** e retorno após o login |
| `src/test/` | sessão falsa para os testes |
| `e2e/fixtures.ts` e specs existentes | um usuário por teste e endereço do hub com token |
| `e2e/auth.spec.ts`, `e2e/session.spec.ts` | formulários e ciclo da sessão |

### Raiz

| Arquivo | Conteúdo |
| --- | --- |
| `compose.yaml`, `.env.example` | as duas variáveis, só na `api` |
| `.github/workflows/ci.yml` | chamadas com token, `401` sem token e e2e com expiração real |
| `README.md` | acesso, `.env` existente, PowerShell com token, limitações e segurança |
| `CLAUDE.md`, `backend/CLAUDE.md`, `web/CLAUDE.md`, `.claude/agents/backend-engineer.md` | módulo Auth, seu responsável e `src/lib/auth/` |
| `docs/specs/web/design.md`, `assistant.md`, `realtime.md`, `orders-web.md`, `orders-core.md` | nota apontando para esta spec onde o acesso mudou |

## Etapas

1. Domínio, casos de uso e persistência de Auth, com a migration e o Migrator.
2. JWT, cookie, rotas, limite e proteção na Api, com CORS e OpenAPI.
3. Hub com token e fim da conexão na expiração.
4. Adaptação dos testes existentes do back-end.
5. Compose e `.env.example`.
6. Sessão, cliente HTTP e hub no front-end.
7. Login, registro, proteção, cabeçalho e saída.
8. Playwright contra a stack, inclusive com expiração real.
9. CI, README, diretrizes e notas nas specs.
10. Revisão independente por quality-reviewer e correção dos achados.
11. Apresentação do resultado e pedido de autorização de commit.

Como nas fases 6, 7 e 8, proponho que o agente principal execute as etapas e delegue só a revisão. É
uma exceção à delegação do `CLAUDE.md`, para economizar a recarga de contexto.

## Testes

| Critério da spec | Evidência |
| --- | --- |
| 1 | integração: cada rota sem token, com token adulterado, de outra chave, sem assinatura e expirado; lista de endpoints públicos |
| 2 | Playwright, em desktop e celular |
| 3 | Playwright na stack com `JWT_LIFETIME_MINUTES=1`, esperando a expiração; integração com relógio fixo |
| 4 | integração com PostgreSQL real e relógio fixo, dos dois lados dos 10 segundos |
| 5 | integração: renovações em paralelo; Playwright: duas abas no mesmo navegador |
| 6 | integração: WebSocket real com e sem token e fim na expiração; Playwright: tempo real e polling autenticados |
| 7 | integração: renovar após sair; Playwright: cookie, histórico e segunda aba |
| 8 | Vitest por tipo de falha; Playwright com a API inacessível |
| 9 e 10 | integração, comparando as respostas e conferindo que o hash também roda para e-mail desconhecido |
| 11 | integração: atributos e origem; Playwright: cookie enviado entre as duas portas |
| 12 | integração: conteúdo das tabelas, logs e spans após o fluxo completo, inclusive o hub |
| 13 | arquitetura: Worker sem uso do módulo nem do pacote; testes atuais do Worker sem configuração nova |
| 14 | Playwright com axe e percursos por teclado |
| 15 | CI, a partir do `.env.example` |

- O teste com expiração real roda em uma etapa própria: recria só a `api` com validade de 1 minuto.
  O restante da suíte usa 15. A renovação também é testada sem espera, trocando o cabeçalho por um
  inválido, para que a API real responda `401`.
- Cada teste do Playwright registra seu usuário. Compartilhar uma sessão faria os testes derrubarem
  uns aos outros, por causa da rotação.
- Testes existentes de pedidos, tempo real e assistente só mudam para se autenticar e pelo endereço
  do hub. Há uma exceção prevista: o teste unitário que espera o indicador mudar no instante da
  queda passa a esperar os 2 segundos. Qualquer outro ajuste será relatado.

### Sua lista de conferência

| Item | Como será demonstrado |
| --- | --- |
| `GET /orders` sem token retorna 401 | integração e `curl` no CI |
| O token expira e o front renova | Playwright com validade de 1 minuto |
| Reutilizar um refresh antigo falha | integração: `409` até 10 segundos, `401` e revogação depois |
| SignalR logado e polling de reserva | Playwright, specs de tempo real |
| Sair limpa a sessão e volta ao login | Playwright |
| Tentativas erradas são limitadas | integração e Playwright com a mensagem na tela |
| `git log -1` sem co-author | conferido após o commit que você autorizar |

## Riscos

| Risco | Tratamento |
| --- | --- |
| Seu `.env` atual não tem as variáveis, e a stack não sobe | o Compose nomeia a que falta; README explica. Não altero o seu `.env` sem pedir |
| Chave fictícia do `.env.example` usada fora do ambiente local | README mostra como gerar outra; as portas só são publicadas em `127.0.0.1` |
| Resposta da renovação se perde, e o cookie antigo permanece | `keepalive` reduz os casos; nos demais, a pessoa entra de novo |
| Navegador sem Web Locks | as abas podem renovar juntas; o `409` e a segunda tentativa resolvem |
| `AddDbContext` novo cria histórico em um schema que ainda não existe | conferido no teste do Migrator com banco vazio e com banco da fase 8 |
| Token do hub na query string aparece em algum log | teste inspeciona logs e spans; o tracing já ignora o hub |
| Muitos testes existentes dependem da API aberta | autenticação centralizada nas fábricas de teste, e não em cada teste |
| Página aberta durante a atualização da stack | recebe `401` e vai ao login |

## Ajustes na implementação

- **Pacote a mais:** `JwtBearer` traz `Microsoft.Bcl.Cryptography` 10.0.2, que tem uma
  vulnerabilidade alta conhecida (GHSA-jhxf-6qff-p2jg). A Api referencia a 10.0.16, corrigida, só
  para substituí-la.
- **Limite de login:** é consultado pelo caso de uso, e não pelo controller, por trás da abstração
  `ILoginLimit`. Assim, a ordem validação, limite e hash fica em um lugar só e é testada sem HTTP.
- **Goldens de Auth:** só o `OpenApi.json` mudou. As respostas de `/auth` levam tokens aleatórios, e
  seus campos e erros são conferidos nos testes de integração.
- **`request.ts`:** a requisição em si saiu do `api-client.ts`, porque a renovação a usa sem passar
  pelo tratamento de `401`.
- **Testes existentes:** além da exceção prevista em `connection.spec.ts`, o teste de polling de
  `realtime-provider.spec.tsx` conta os 2 segundos a partir da recusa da reconexão, e não da queda,
  pela mesma regra. Em `connection.spec.ts` (e2e), só os `POST` de pedidos são contados, já que a
  renovação também é um `POST`. Na navegação por teclado, **Sair** entrou na sequência.
- **Saída em outra aba:** a escuta do aviso acompanha a sessão, e não a tela. Na revisão, uma aba que
  tinha voltado ao login não recebia o aviso e continuava com a sessão em memória.
- **Falha ao sair:** o aviso tem o botão **Fechar**, porque fica por cima da página.

## Dependências externas

NuGet, durante a implementação e o build. Nenhum serviço novo na stack.
