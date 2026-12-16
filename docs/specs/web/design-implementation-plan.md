# Fase 8: design — plano de implementação

Status: aprovado em 2026-12-16.
Spec: [design.md](design.md).
Branch: `phase/8-design`, a partir de `main` com a fase 7 integrada.

## ADR

**Não exige.** A fase não muda arquitetura, contratos, segurança ou infraestrutura:

- Next.js, Tailwind e shadcn/ui continuam como no
  [ADR 0010](../../adr/0010-base-do-front-end.md).
- O contrato, o custo e os limites do assistente continuam como no
  [ADR 0013](../../adr/0013-openai-como-provedor-do-assistente.md), que não trata da apresentação.
- Os dois pacotes novos contêm só fontes, sem código executável.
- As telas de acesso não autenticam ninguém. A fase 9, que integrará a autenticação, precisará de
  ADR.

## Autorização de escopo

O `CLAUDE.md` proíbe autenticação. As telas de login e registro são apenas visuais e foram
expressamente autorizadas pelo responsável pelo projeto. Nenhum `CLAUDE.md` é alterado nesta fase;
a proibição será removida na fase 9.

## Dependências novas

| Pacote | Versão | Licença | Uso |
| --- | --- | --- | --- |
| `@fontsource-variable/inter` | 5.3.2 | OFL-1.1 | interface e títulos |
| `@fontsource-variable/jetbrains-mono` | 5.3.1 | OFL-1.1 | valores e códigos |

`next/font/google` evitaria os pacotes, mas baixa as fontes do Google durante o build, o que
criaria mais uma dependência externa para subir a stack de um clone limpo. O `npm ci` já é
necessário, e o lockfile fixa as versões.

O painel usa as primitivas de diálogo do `radix-ui`, já instalado. O Dockerfile não muda.

## Decisões técnicas

### Tokens

Ficam só em `globals.css`, com os nomes do shadcn/ui já em uso. Os componentes não recebem valores
de cor diretos.

| Token | Guia |
| --- | --- |
| `background`, `card`, `panel` | Página, Superfície, Painel |
| `accent`, `muted` | Seleção, Elevado |
| `border`, `input`, `coffee` | Divisória, Contorno, Café |
| `foreground`, `muted-foreground` | Texto, Apoio |
| `primary`, `primary-hover`, `primary-foreground` | Destaque, Destaque (hover), Sobre destaque |
| `status-*`, `destructive`, `destructive-surface` | Status e Erro |
| `overlay` | Fundo do modal, a 70% |

`success` e `warning` apontam para as cores de Finalizado e Pendente. `color-scheme` passa a
`dark`. O tracejado sai da linha do tempo, pois o guia o reserva para "Dados consultados".

### Estrutura das páginas

- Dois grupos de rotas, sem efeito nas URLs: `(app)`, com cabeçalho, TanStack Query e a conexão de
  tempo real, e `(auth)`, sem nenhum deles. Assim, login e registro não têm como chamar a API.
- A conexão continua única entre a lista e o detalhe, que ficam no mesmo grupo.
- `error.tsx` vai para `(app)`, para que um erro na página preserve o cabeçalho.
- `<main>` sai do layout raiz e passa às páginas, para que o painel seja uma região ao lado dele,
  e não dentro.

### Tabela

As colunas passam a depender da largura da própria tabela (container queries do Tailwind 4), e não
da janela. Só assim ela se adapta ao espaço que sobra ao lado do painel. O limite é de 768px de
tabela; em um tablet de 768px, portanto, ela passa a usar duas colunas.

### Assistente

- `AssistantProvider` guarda a disponibilidade, o formulário e a pergunta em andamento. Dois
  componentes o consomem: a ação ao lado de **Novo pedido** (botão da gaveta ou atalho de teclado)
  e o painel.
- O mesmo conteúdo é montado em um `<aside>` ou na gaveta, conforme `matchMedia`, e nunca nos dois.
  Como o estado fica acima deles, a troca não perde nada.
- Abaixo de 1280px, a ação é o botão **Perguntar sobre os pedidos**, que abre a gaveta:
  - ela usa o diálogo modal do `radix-ui`, que prende o foco, fecha com Esc e esconde o resto da
    página dos leitores de tela;
  - ao abrir, o foco vai para o campo da pergunta; ao fechar, volta ao botão;
  - um botão **Fechar** visível atende quem usa toque ou não conhece o Esc;
  - fechar cancela a pergunta em andamento, se houver.
- `OrdersView` continua sem conhecer o assistente: `page.tsx` compõe os dois.
- O painel fixo é `sticky`, com a altura da janela e rolagem própria; o cabeçalho também fica fixo
  nessa largura. Com uma lista longa, o campo continua à vista.
- A região de resposta existe desde a montagem, para que leitores de tela anunciem seu conteúdo.
- `useAskQuestion` e o cancelamento não mudam.

### Login e registro

- Feature `src/features/auth/`, com schemas Zod e React Hook Form. Sem `api/`: não há o que chamar.
- O envio fica desabilitado até a hidratação. Sem isso, um envio antecipado usaria o comportamento
  nativo do formulário, que põe a senha na URL.
- A senha não vai para log, armazenamento ou estado global.
- Os selos de status da apresentação vêm de Orders e são compostos na página, para que `auth` não
  dependa de `orders`.

### Componentes compartilhados

`TextField`, hoje dentro do modal, e os avisos com borda colorida, hoje repetidos, passam a
`src/components/`, pois agora mais de uma feature os usa.

## Arquivos

### Front-end (em `web/`)

| Arquivo | Conteúdo |
| --- | --- |
| `package.json`, `package-lock.json` | fontes |
| `src/app/globals.css`, `src/app/layout.tsx` | tokens, fontes e layout raiz mínimo |
| `src/app/(app)/` | layout, `page.tsx`, `orders/[id]/page.tsx` e `error.tsx`, movidos |
| `src/app/(auth)/` | layout, `login/page.tsx` e `register/page.tsx` |
| `src/app/not-found.tsx` | recebe o cabeçalho |
| `src/components/ui/` | novo visual; novo `sheet.tsx` (gaveta) |
| `src/components/` | `brand`, `text-field` e `notice`, novos; `site-header` |
| `src/features/assistant/components/` | provider, ação, painel, conversa e formulário; saem `ask-assistant` e `assistant-dialog` |
| `src/features/auth/` | formulários, campo de senha e schemas |
| `src/features/orders/components/` | novo visual, colunas pela largura da tabela e destaque do pedido criado |
| `src/features/errors/components/` | novo visual |
| `src/lib/use-media-query.ts`, `src/lib/routes/index.ts` | largura da janela e rotas novas |
| `src/test/` | `matchMedia`, ausente no jsdom |
| `e2e/` | `auth.spec.ts`, novo; ajustes em `assistant`, `layout` e `accessibility` |

### Documentação

| Arquivo | Conteúdo |
| --- | --- |
| `docs/design/` | passa a ser versionado, sem alterações |
| `README.md` | telas, painel no lugar do botão e aviso de que login e registro são só visuais |
| `docs/specs/shared/assistant.md`, `orders-web.md` | nota de que a apresentação foi substituída por esta spec |

## Etapas

1. Tokens, fontes e componentes de `ui/`.
2. Grupos de rotas, cabeçalho e componentes compartilhados.
3. Lista, detalhe, modal e estados de erro.
4. Painel do assistente.
5. Login e registro.
6. Playwright e comparação visual com as imagens.
7. Documentação.
8. Revisão independente por quality-reviewer e correção dos achados.
9. Apresentação do resultado e pedido de autorização de commit.

Como nas fases 6 e 7, proponho que o agente principal execute as etapas e delegue só a revisão. É
uma exceção à delegação do `CLAUDE.md`, para economizar a recarga de contexto.

## Testes

| Critério da spec | Evidência |
| --- | --- |
| 1 | capturas em 1440px comparadas com `docs/design/imagens/`, e em 320 e 768px para o que não foi desenhado |
| 2 e 4 | Vitest com `matchMedia` simulado; Playwright dos dois lados de 1280px |
| 4, gaveta | Vitest e Playwright: abrir com Enter, foco no campo, Tab sem sair da gaveta, fechar com Esc e com **Fechar**, e foco de volta no botão |
| 3 | Vitest: os testes atuais do assistente, adaptados ao painel, mais limpeza do campo e exemplos |
| 5 | testes atuais do modal, sem alterar o que verificam |
| 6 | Vitest por regra; Playwright conferindo requisições e URL |
| 7 | Playwright: `layout.spec.ts` com e sem painel, com textos longos e o valor máximo |
| 8 | Playwright com axe em cada tela e estado; percursos por teclado |
| 9 | Playwright: nenhuma requisição fora do site e da API |
| 10 | comandos de `web/CLAUDE.md`, Playwright e `git diff --stat` |

- Ponto de partida medido: 22 arquivos e 235 testes passando.
- Os testes de pedidos, tempo real e conexão devem passar sem mudar o que verificam. Um ajuste
  neles só é aceitável por causa da estrutura nova, e será relatado.
- As respostas do assistente são simuladas no navegador. Nenhuma pergunta paga é feita.
- O Playwright exige reconstruir o container `web` da stack local
  (`docker compose up -d --build web`) e cria pedidos nela, como nas fases anteriores.

## Riscos

| Risco | Tratamento |
| --- | --- |
| O painel só aparece depois que a API confirma a chave, e a tabela encolhe nesse momento | aceito: reservar o espaço antes mostraria uma área vazia a quem não tem chave |
| Clientes e produtos longos ficam mais cortados em 1280px, com o painel | o texto inteiro está no detalhe; larguras conferidas com o valor máximo |
| A nova divisão em grupos pode remontar a conexão de tempo real | o teste existente de conexão única entre lista e detalhe cobre isso |
| Cabeçalho fixo pode encobrir o elemento em foco | `scroll-padding` e verificação por teclado |
| Alguém interpretar o login como proteção | aviso na tela e no README de que os pedidos são abertos |
