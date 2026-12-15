# Fase 4: telas de pedidos — plano de implementação

Status: aprovado em 2026-12-15.
Spec: [orders-web.md](orders-web.md).
Branch: `phase/4-web`, a partir de `origin/main` com a fase 3 integrada.

## ADRs

Escritos pelo agente principal:

- **ADR 0009: acesso do navegador à API com CORS de origem única.** Segurança e contrato
  entre aplicações.
- **ADR 0010: base do front-end.** Renderização no navegador, TanStack Query com polling,
  React Hook Form com Zod, shadcn/ui e Playwright. Fecha o intervalo de polling que o ADR
  0004 deixou em aberto; o 0004 continua válido.

## Dependências novas em `web/`

Todas já previstas em `web/CLAUDE.md`, exceto as marcadas com *. Versões conferidas no npm
em 2026-12-15, compatíveis com React 19, e fixadas sem intervalo, como as atuais.

| Pacote | Versão | Uso |
| --- | --- | --- |
| `@tanstack/react-query` | 5.108.7 | estado remoto e polling |
| `react-hook-form`, `@hookform/resolvers` | 7.93.0, 7.0.20 | formulário |
| `zod` | 4.6.7 | formulário e contratos HTTP |
| `radix-ui`, `class-variance-authority`, `clsx`, `tailwind-merge`, `lucide-react` | 1.8.4, 0.7.1, 2.1.1, 3.7.3, 1.92.0 | exigidas pelos componentes do shadcn/ui |
| `@playwright/test` (dev) | 1.66.0 | testes no navegador |
| `@axe-core/playwright` (dev) * | 4.14.1 | verificação automática de acessibilidade |
| `@testing-library/user-event` (dev) * | 14.6.15 | interação realista nos testes de componentes |

O CLI do shadcn só gera os arquivos e não entra no projeto. Serão gerados apenas os
componentes usados: `button`, `dialog`, `input`, `label`, `table`, `badge` e `skeleton`. Não
há pacotes novos no back-end.

## Decisões técnicas

### API

- `Cors:WebOrigin` é validada na inicialização: URL http(s) só com esquema, host e porta.
- O middleware de CORS fica **antes** de `UseErrorHandling`, para cobrir também as respostas
  400, 404 e 500.
- O front-end usa o `id` do corpo do 201, então `Location` não precisa ser exposto.

### Integração HTTP

- `api-client.ts` é o único ponto com `fetch`. Combina o `AbortSignal` da consulta com um
  timeout de 10 segundos.
- `ApiError` traz `status`, `code` e `fieldErrors`. O cliente acrescenta três códigos para
  falhas sem ProblemDetails: `network_error`, `timeout` e `invalid_response`.
- Cada resposta é validada por um schema Zod. Campos novos são ignorados; status desconhecido
  ou campo ausente gera `invalid_response`.
- No detalhe, `validation_error` e `order_not_found` levam à mesma tela de não encontrado.

### Consultas e polling

- As páginas são Server Components finos. As consultas rodam só no navegador, pois
  `localhost:8080` não é a API dentro do container do front-end.
- Os intervalos ficam em `src/lib/constants/`, e o `refetchInterval` é uma função pura dos
  dados. Na fase do SignalR, ela passa a considerar a conexão.
- `networkMode: 'always'`: por padrão, o TanStack Query pausa quando o navegador se diz
  offline, mas a API local continua acessível.
- Consultas repetem até 2 vezes em falha de rede, timeout ou 5xx, só antes de haver dados;
  depois, o próximo ciclo já é a nova tentativa. Erros 4xx e mutations não repetem.
- Não encontrado encerra o polling do detalhe.

### Mudanças de status

- Um hook compara a `version` de cada pedido com a da atualização anterior e devolve o que
  mudou. Lista, detalhe e região `aria-live` usam o mesmo resultado.
- Na lista, a mensagem é agregada: "Pedido de Maria Silva: Finalizado" ou "3 pedidos mudaram
  de status".
- O destaque é uma animação CSS, sem timers.

### Valor

- O texto é validado e normalizado como texto (`1.234,5` → `1234.50`) e só vira número para
  o JSON. Com o limite do contrato, a conversão é exata e não há aritmética.

### Responsividade

- Uma única tabela no DOM. Abaixo de 768 px, colunas secundárias usam `display: none`, e o
  bloco agrupado da primeira célula aparece no lugar; leitores de tela recebem só um dos
  dois. Os elementos da tabela não mudam de `display`, o que preserva sua semântica.

## Arquivos e responsáveis

### backend-engineer

| Arquivo (em `backend/`) | Conteúdo |
| --- | --- |
| `src/OrderFlow.Api/Cors/WebOriginCors.cs` | leitura, validação e política |
| `src/OrderFlow.Api/Program.cs` | registro e posição do middleware |
| `tests/OrderFlow.IntegrationTests/Api/CorsTests.cs` | critério 11 |

### messaging-engineer

| Arquivo | Conteúdo |
| --- | --- |
| `compose.yaml` | `Cors__WebOrigin: ${WEB_ORIGIN:?...}` na API; healthcheck do RabbitMQ sem o CLI do Erlang (ajuste feito na verificação em clone limpo) |
| `.env.example` | `WEB_ORIGIN` em uso, com a relação com `WEB_PORT` |
| `web/.dockerignore` | testes e relatórios do Playwright |

### frontend-engineer

| Arquivo (em `web/`) | Conteúdo |
| --- | --- |
| `package.json`, `package-lock.json`, `components.json` | dependências, `test:e2e` e shadcn/ui |
| `src/app/` | layout com cabeçalho, providers, `page.tsx`, `orders/[id]/page.tsx`, `error.tsx`, `not-found.tsx` e tokens em `globals.css` |
| `src/components/ui/` | componentes do shadcn/ui |
| `src/lib/http/`, `query/`, `constants/`, `routes/` | cliente, `ApiError`, QueryClient, query keys, intervalos e rotas |
| `src/features/errors/` | estados de erro e de não encontrado |
| `src/features/orders/api/`, `schemas/`, `model/` | funções HTTP, contratos e tipos |
| `src/features/orders/hooks/` | lista, detalhe, criação e mudanças de status |
| `src/features/orders/lib/` | valor, moeda, datas, `id` curto e status |
| `src/features/orders/components/` | tabela, formulário, detalhe, linha do tempo, badge e indicador |
| `playwright.config.ts`, `e2e/` | testes no navegador |
| `vitest.config.mts`, `eslint.config.mjs`, `.prettierignore` | ajustes para `e2e/` e relatórios |

### Agente principal

| Arquivo | Conteúdo |
| --- | --- |
| `docs/adr/0009-*.md` e `docs/adr/0010-*.md` | decisões acima |
| `.github/workflows/ci.yml` | Playwright no job da stack e relatório anexado em caso de falha |
| `README.md` | telas, CORS, justificativas do front-end, testes e problemas comuns |

`web/Dockerfile`, o Worker, o Core e o banco não mudam.

## Etapas

1. **backend-engineer:** CORS e testes.
2. **messaging-engineer:** Compose, `.env.example` e `.dockerignore`.
3. **frontend-engineer:** base (dependências, HTTP, query, schemas e formatadores).
4. **frontend-engineer:** lista, formulário, detalhe e feedback, com testes de componentes.
5. **frontend-engineer:** Playwright contra a stack e inspeção visual nas quatro larguras.
6. **Agente principal:** ADRs, CI e README.
7. **Agente principal:** verificação em clone limpo, em projeto Compose próprio, com queda e
   retorno da API.
8. **quality-reviewer:** revisão independente; correções e nova revisão, se necessário.
9. Apresentação do resultado e pedido de autorização de commit.

As etapas 1 e 3 podem ocorrer em paralelo, pois não compartilham arquivos; a 2 depende do
nome da configuração definido na 1. A etapa 5 depende das etapas 1 a 4, e a 6 pode ocorrer
junto com a 4.

## Testes

| Critério da spec | Evidência |
| --- | --- |
| 1 e 2 | Playwright com a stack real, em desktop e celular (perfil Pixel) |
| 3 | Playwright: largura da página e dados visíveis em 320, 375, 768 e 1280 px |
| 4 | unitários dos schemas e do valor; componente com `errors` da API |
| 5 | componente: clique duplo, falha e timeout, com contagem de chamadas |
| 6 | componentes, um teste por estado; unitários do cliente HTTP e de `ApiError` |
| 7 | Playwright com a rede interrompida e restabelecida; na stack, `docker compose stop api` |
| 8 | unitário da função de intervalo; hook com relógio simulado |
| 9 | unitário do hook de mudanças; componente da região `aria-live` |
| 10 | unitários em UTC e em outro fuso; Playwright com `timezoneId` diferente |
| 11 | integração: preflight, origem permitida e recusada, erros 400, 404 e 500, configuração ausente e inválida |
| 12 | `axe` nas três telas e fluxo por teclado no Playwright |
| 13 | stack em clone limpo e job da stack no CI |

- Os schemas Zod são testados com os golden files do back-end, lidos de `backend/tests/`.
  Assim, uma mudança no contrato quebra também o teste do front-end.
- Mocks de `fetch` só em testes isolados. No Playwright, a rede só é interceptada para simular
  queda, nunca para fabricar respostas.
- Cada teste do Playwright cria dados com nome único e não limpa o banco. Esperas são por
  condição, sem `waitForTimeout`.
- O Playwright usa Chromium nos dois perfis.

## Riscos

| Risco | Tratamento |
| --- | --- |
| `GET /orders` devolve tudo a cada 2 s | linhas sem mudança não são redesenhadas; medição com 1.000 pedidos, e o resultado vai para o README |
| Safari do iPhone não é coberto pelo perfil de celular em Chromium | layout sem recursos específicos de navegador; limitação registrada no README |
| `WEB_PORT` alterada sem `WEB_ORIGIN` bloqueia as chamadas | comentário no `.env.example` e item em "Problemas comuns" |
| Quem já tem `.env` antigo | `WEB_ORIGIN` já consta do exemplo desde a fase 1; se faltar, o Compose indica a variável |
| Código gerado pelo shadcn/ui fora do padrão do projeto | formatação, lint e revisão como o restante |
| Regras do formulário divergirem das da API | a API valida de novo e seus erros aparecem no campo |
| Playwright deixar o CI lento ou instável | só Chromium, execução após a stack saudável e relatório anexado em caso de falha |

## Ajuste durante a verificação

No clone limpo, o RabbitMQ encerrou na primeira subida. O healthcheck da fase 1 usava
`rabbitmq-diagnostics` como root e podia criar o cookie do Erlang antes do servidor, que
então não conseguia lê-lo. A checagem passou a testar só a porta TCP.

## Dependências externas

Acesso ao npm e ao download do Chromium do Playwright, na máquina de desenvolvimento e no CI.
Para apenas rodar o projeto, o Docker continua bastando.
