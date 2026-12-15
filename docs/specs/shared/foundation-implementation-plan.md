# Fase 1: fundação — plano de implementação

Status: aprovado em 2026-12-15.
Spec: [foundation.md](foundation.md).
Branch: `phase/1-foundation`.

## ADR

A fase cria o **ADR 0006: ambiente de execução com Docker Compose**, escrito
pelo agente principal. Ele registra o que os ADRs 0001 a 0005 não cobrem:

- API e Worker não dependem do RabbitMQ para iniciar;
- portas publicadas só em `127.0.0.1`;
- URL pública da API fixada no build do front-end;
- health checks por HTTP dentro dos containers;
- CI que sobe a stack completa.

## Arquivos e responsáveis

### Agente principal

| Arquivo | Conteúdo |
| --- | --- |
| `.gitattributes` | texto sempre com LF; sem isso, clones no Windows quebram o `dotnet format` e o Prettier |
| `.gitignore` | ajustes, se necessários |
| `.github/workflows/ci.yml` | três jobs (seção CI) |
| `docs/adr/0006-ambiente-de-execucao-com-docker-compose.md` | decisão acima |
| `README.md` | execução, endereços, testes e solução de problemas |
| `CLAUDE.md`, `backend/CLAUDE.md`, `web/CLAUDE.md` | comandos confirmados e localização do `global.json` |

### backend-engineer

| Arquivo (em `backend/`) | Conteúdo |
| --- | --- |
| `global.json` | SDK `10.0.100` com `rollForward: latestFeature` |
| `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig` | net10.0, nullable, avisos como erro, versões centralizadas, LF |
| `.config/dotnet-tools.json` | `dotnet-ef` local |
| `OrderFlow.slnx` e os sete `.csproj` | quatro projetos e três de testes |
| `src/OrderFlow.Core/Modules/Orders/` | `OrdersDbContext`, migration inicial e `OrdersDependencyInjection.cs` |
| `src/OrderFlow.Core/Shared/` | `PostgresHealthCheck` e o DTO da resposta de saúde |
| `src/OrderFlow.Api/` | `Program.cs`, rotas de saúde, OpenAPI e Scalar |
| `src/OrderFlow.Migrator/` | `Program.cs` e a execução das migrations |
| `tests/OrderFlow.ArchitectureTests/` | regras do ADR 0001 |
| `tests/OrderFlow.IntegrationTests/Api/`, `Migrator/` | testes da API, do banco e das migrations |

### messaging-engineer

| Arquivo | Conteúdo |
| --- | --- |
| `backend/src/OrderFlow.Core/Modules/Messaging/` | opções, conexão RabbitMQ, health check e registro no DI |
| `backend/src/OrderFlow.Worker/` | `Program.cs` com host mínimo e rotas de saúde |
| `backend/tests/OrderFlow.UnitTests/Messaging/` | validação das opções |
| `backend/tests/OrderFlow.IntegrationTests/Messaging/`, `Worker/` | broker e Worker |
| `backend/Dockerfile`, `backend/.dockerignore` | targets `api`, `worker` e `migrate` |
| `web/Dockerfile`, `web/.dockerignore` | build e execução do Next.js |
| `compose.yaml`, `.env.example` | stack e variáveis |

### frontend-engineer

| Arquivo (em `web/`) | Conteúdo |
| --- | --- |
| `package.json`, `package-lock.json` | dependências e scripts |
| `next.config.ts`, `tsconfig.json`, `eslint.config.mjs`, `.prettierrc`, `.prettierignore`, `postcss.config.mjs`, `vitest.config.mts` | configuração |
| `src/app/` | `layout.tsx`, `page.tsx` e `globals.css` |
| `src/lib/env.ts` | leitura e validação de `NEXT_PUBLIC_API_URL` |
| `*.spec.ts(x)` | testes de `env.ts` e da página |

## Decisões técnicas

### Back-end

- **Versões:** pacotes Microsoft e Npgsql na linha 10.x, compatível com o
  .NET 10. A mais recente no NuGet já é a 11. RabbitMQ.Client 7.x.
- **Core sem ASP.NET Core:** contém só os `IHealthCheck`. Api e Worker mapeiam
  as rotas, o que repete poucas linhas, mas permite ao Migrator usar a imagem
  `runtime`, sem servidor web.
- **Configuração:** `ConnectionStrings__OrderFlow` e
  `RabbitMq__{Host,Port,Username,Password}`, validadas na inicialização.
- **Conexão RabbitMQ:** singleton, aberta sob demanda e reutilizada. A
  recuperação automática do cliente só atua após a primeira conexão; por isso,
  se a abertura falhar, a próxima verificação tenta de novo.
- **Tempo limite:** 3 segundos por verificação, executadas em paralelo, para
  responder dentro dos 5 segundos da spec.
- **Migrator:** encerra após `MigrateAsync`, com o código de saída da spec. Sem
  retry próprio, pois o Compose garante o banco pronto.
- **Scalar:** sem a barra comercial, o chat de IA e os demais serviços externos
  que ele mostra por padrão; o chat se confundiria com o assistente do projeto.
- **Testes:** xUnit v3, AwesomeAssertions, NetArchTest e Testcontainers, com as
  mesmas imagens do Compose. Verify só entra com o primeiro golden test.
- **Dois hosts no mesmo projeto de testes:** `WebApplicationFactory` usa uma
  classe marcadora por executável, evitando conflito entre as classes
  `Program`.

### Front-end

- Next.js 16, React 19, Tailwind CSS 4, TypeScript 6.0 e ESLint 9. TypeScript 7
  e ESLint 10 ficam de fora: `eslint-config-next` exige TypeScript abaixo de
  6.1, e o `eslint-plugin-react` que ele usa só aceita ESLint até a versão 9.
- `output: 'standalone'`, para uma imagem sem `node_modules` completo.
- Fontes do sistema: `next/font/google` exigiria rede durante o build.
- `typecheck` executa `next typegen` antes do `tsc`, porque `next-env.d.ts` não
  é versionado e não existe em um clone limpo.

### Imagens

| Uso | Imagem |
| --- | --- |
| build .NET | `mcr.microsoft.com/dotnet/sdk:10.0` |
| api e worker | `mcr.microsoft.com/dotnet/aspnet:10.0` |
| migrate | `mcr.microsoft.com/dotnet/runtime:10.0` |
| web | `node:24-alpine` |
| banco | `postgres:17-alpine` |
| broker | `rabbitmq:4.3-management-alpine` |
| pgAdmin | `dpage/pgadmin4:9.20` |
| Jaeger | `jaegertracing/jaeger:2.23.0` |

Imagens próprias rodam com usuário sem privilégios.

### Compose

- Nome `orderflow`, sem `container_name`, com volumes nomeados para postgres,
  rabbitmq e pgadmin.
- `hostname` fixo no RabbitMQ: o diretório de dados depende do nome do nó.
- Variáveis obrigatórias com `${VAR:?mensagem}`.
- Healthchecks:

| Serviço | Verificação |
| --- | --- |
| postgres | `pg_isready -h 127.0.0.1` |
| rabbitmq | `rabbitmq-diagnostics -q check_port_connectivity` |
| api e worker | `GET /health/ready` via `/dev/tcp` do bash, pois a imagem não tem curl |
| web, pgadmin e jaeger | `wget` na página inicial, em `/misc/ping` e na porta 13133 |

- O `-h 127.0.0.1` do `pg_isready` é necessário: no primeiro início, o
  PostgreSQL sobe um servidor temporário só em socket local. Sem a opção, ele
  seria dado como pronto cedo demais e `migrate` falharia.
- `migrate` depende de `postgres` saudável. `api` e `worker` dependem só de
  `migrate` concluído. `web` não declara dependência.
- O servidor do pgAdmin é definido por `configs` com conteúdo embutido no
  Compose, usando as variáveis do `.env`, sem a senha.
- `NEXT_PUBLIC_API_URL` é argumento de build: mudá-la exige `--build`.

### CI

| Job | Etapas |
| --- | --- |
| backend | restore, build, format e testes (Testcontainers) |
| web | `npm ci`, format:check, lint, typecheck, test e build |
| stack | copiar `.env.example`, validar e construir o Compose, subir com espera pelos healthchecks, verificar rotas e saída do `migrate`; logs em caso de falha |

Permissão somente de leitura e cancelamento de execuções substituídas.

## Etapas

1. **Agente principal:** `.gitattributes`.
2. **Em paralelo:**
   - backend-engineer cria a solução, todos os `.csproj` (inclusive o do
     Worker) e os pacotes, e depois a parte de Orders, Api e Migrator;
   - frontend-engineer cria o projeto web.
3. **messaging-engineer**, após a etapa 2: Messaging, Worker, Dockerfiles,
   Compose e `.env.example`. O registro do health check do broker na API é uma
   chamada no `Program.cs`, feita pelo backend-engineer a seguir.
4. **Agente principal:** CI, ADR 0006, README e diretrizes.
5. **Agente principal:** verificação completa em um clone limpo.
6. **quality-reviewer:** revisão independente; correções e nova revisão.
7. Apresentação do resultado e pedido de autorização de commit.

`Directory.Packages.props` e os `.csproj` pertencem ao backend-engineer na
etapa 2. Na etapa 3, só o messaging-engineer os altera.

## Testes

| Critério da spec | Evidência |
| --- | --- |
| 1, 2, 3 e 9 | execução do Compose a partir de um clone limpo e conferência no navegador |
| 4 | conexão pelo pgAdmin |
| 5 e 8 | testes de integração do Migrator e consulta ao banco da stack |
| 6 e 7 | testes de integração com containers parados e reiniciados; confirmação na stack |
| 10 | testes de arquitetura sobre as referências dos projetos |
| 11 | comandos locais; CI após push autorizado |
| 12 | inspeção do diff, de `docker history` e das respostas de saúde |

O clone limpo é verificado em uma pasta temporária, com outro nome de projeto
Compose e outras portas, para não tocar em volumes do usuário. Os arquivos
ainda sem commit são copiados para ela. As portas padrão são verificadas na
stack normal.

Os testes unitários cobrem só a validação das opções do RabbitMQ, a única
lógica isolada da fase. Não serão criados testes vazios.

## Riscos

| Risco | Tratamento |
| --- | --- |
| `docker compose up --wait` pode tratar o fim do `migrate` como falha | no CI, esperar explicitamente só pelos serviços contínuos |
| Mudar credenciais no `.env` não afeta volumes já criados | documentar no README |
| `/dev/tcp` depende do bash na imagem `aspnet` | confirmar na imagem; manter a variante Debian/Ubuntu |
| Portas padrão ocupadas na máquina do avaliador | portas configuráveis e instrução no README |
| `NEXT_PUBLIC_API_URL` divergente de `API_PORT` | comentário no `.env.example` e no README |
| Versões de xUnit v3 e do runner incompatíveis com `dotnet test` | fixar um par verificado na etapa 2 |

## Dependências externas

A implementação baixa pacotes do NuGet e do npm e as imagens listadas. Push e
execução do CI dependem de autorização própria.
