# OrderFlow — Arquitetura do front-end

Leia `../CLAUDE.md` e `../docs/challenge.md` antes de trabalhar.
O back-end é a autoridade sobre pedidos, status e resultados analíticos.

## Stack

- Next.js com App Router e diretório src.
- React e TypeScript em modo strict.
- Tailwind CSS 4 e shadcn/ui.
- TanStack Query para estado remoto.
- React Hook Form e Zod para formulários e validação.
- ESLint e Prettier.
- Cliente oficial @microsoft/signalr para notificações em tempo real.
- Vitest com Testing Library para testes unitários e de componentes.
- Playwright para testes end-to-end (script `test:e2e`).

Referência somente leitura: `../refs/Marfim`. Não traga BFF, carrinho,
pagamentos ou painel admin. A autenticação segue o ADR 0014, não a do
Marfim.

Antes de utilizar APIs do Next.js, consulte a documentação da versão
instalada. Não presuma compatibilidade com versões anteriores.
Adicione dependências somente quando houver necessidade concreta.

## Organização

- `src/app/`: rotas, layouts, providers e composição de páginas.
- `src/components/ui/`: primitivas do shadcn/ui.
- `src/components/`: componentes compartilhados entre features.
- `src/features/orders/`: listagem, criação, detalhes e status.
- `src/features/assistant/`: perguntas e respostas analíticas.
- `src/features/auth/`: login, registro, saída e proteção das telas.
- `src/features/errors/`: estados de erro e recuperação.
- `src/lib/auth/`: sessão em memória, renovação e avisos entre abas.
- `src/lib/http/`: cliente HTTP e ApiError.
- `src/lib/query/`: QueryClient e provider.
- `src/lib/constants/`: constantes e registro de query keys.
- `src/lib/routes/`: constantes de rotas da aplicação.
- `src/lib/env.ts`: leitura e validação das configurações públicas.

Cada feature segue a estrutura, conforme sua necessidade:

- `api/`: funções HTTP sobre o cliente compartilhado.
- `components/`: componentes específicos da funcionalidade.
- `hooks/`: queries, mutations e hooks específicos.
- `lib/`: helpers, formatadores e funções puras.
- `model/`: tipos TypeScript.
- `schemas/`: schemas Zod de formulários e contratos HTTP.

Mantenha `src/app/` fino: páginas compõem componentes de features.
Não coloque regras de negócio, chamadas HTTP ou schemas dentro de páginas.
Evite dependências circulares entre features e imports de detalhes internos.
Mova componentes para áreas compartilhadas somente quando houver reúso real.

## HTTP e contratos

Antes de implementar uma integração, confira o OpenAPI gerado pelo
back-end e as specs compartilhadas. Se a API estiver indisponível,
inspecione os controllers e DTOs em `../backend/src/OrderFlow.Api/`.

Não invente campos, endpoints, estados ou respostas.
Registre divergências na spec correspondente e resolva-as antes de avançar.

- Centralize chamadas HTTP em `src/lib/http/api-client.ts`, que envia o
  token e renova a sessão uma vez ao receber 401. Só `src/lib/auth/` usa
  `request.ts` diretamente, para as rotas `/auth`.
- O token de acesso fica só em memória, nunca no armazenamento do navegador.
- Falha de rede ou 5xx na renovação não encerra a sessão.
- Configure a URL pública da API por variável de ambiente; o navegador
  usa `localhost` (porta padrão 8080), nunca o nome do serviço Docker.
- O navegador acessa a API diretamente, sem Route Handlers intermediários.
- Preserve os DTOs de sucesso sem envelopes adicionais.
- Valide contratos externos com Zod nas fronteiras de integração.
- Converta ProblemDetails em ApiError com status, code e fieldErrors.
- Tome decisões de interface pelo code, nunca pelo texto de detail.
- Traduza códigos conhecidos em mensagens amigáveis em pt-BR.
- Não exiba stack traces, respostas internas ou erros brutos.
- Propague AbortSignal nas consultas canceláveis.
- Não utilize mocks como fonte de dados da aplicação executável.

## Estado e formulários

Estado remoto pertence ao TanStack Query.
Estado exclusivamente visual permanece local aos componentes.
Não introduza Redux, Zustand ou stores globais sem necessidade aprovada.

Centralize query keys em `src/lib/constants/query-keys.ts`.
Utilize chaves distintas para lista e detalhes de pedidos.
Queries e mutations ficam nos hooks da feature responsável.
Não repita chamadas de fetch diretamente em componentes.
Não faça retry automático de erros HTTP 4xx nem de criação de pedidos.
Após criação bem-sucedida, invalide as consultas afetadas.

Utilize React Hook Form com schemas Zod para criar pedidos.
Derive tipos dos schemas quando possível, evitando definições duplicadas.
Apresente erros por campo e preserve os valores em caso de falha.
Desabilite o envio enquanto a mutation estiver pendente.
Não simule sucesso antes da confirmação da API.
Não permita edição manual do status.
Não realize cálculos monetários com ponto flutuante como fonte de verdade.

## Tempo real

Mantenha uma conexão SignalR compartilhada pela feature Orders.
Gerencie seu ciclo de vida, reconexão e remoção de listeners.
Não crie uma conexão por linha da tabela ou por componente de status.

- Ao receber uma notificação, invalide lista e detalhe correspondente.
- Não aplique eventos antigos sobre versões mais recentes do pedido.
- Durante indisponibilidade do SignalR, habilite polling via TanStack Query.
- Após reconexão, atualize os dados e desabilite o polling de fallback.
- Com a conexão ativa, mantenha só a conferência lenta definida na spec
  (ADR 0011), pois a conexão não prova que os avisos estão chegando.
- O intervalo de polling deve ser definido na spec e centralizado.
- Nunca simule transições com timers locais.
- A API permanece a fonte de verdade mesmo após receber notificações.

## Interface e acessibilidade

A interface deve oferecer tabela responsiva, formulário de criação,
detalhes do pedido e feedback visual de mudanças de status.

Utilize componentes shadcn/ui e tokens centralizados no CSS global.
Preserve a semântica da tabela e o acesso aos dados em telas pequenas.
Exiba valores em BRL e datas com formatação pt-BR e fuso
America/Sao_Paulo.
Represente status com texto, não apenas com cor.
Forneça labels, foco visível, navegação por teclado e contraste adequado.
Associe mensagens de validação aos campos e anuncie mudanças relevantes
com regiões aria-live, sem interromper a navegação.
Respeite prefers-reduced-motion.

Trate carregamento, lista vazia, falha de rede e recuperação.
Centralize erros de página na feature errors; erros locais ficam inline.
A indisponibilidade da IA deve ser comunicada sem bloquear pedidos.

## Testes e verificações

Teste schemas, formatadores, ApiError, formulários, estados da interface,
invalidação de queries, eventos fora de ordem, reconexão e polling.
Mantenha testes específicos próximos aos componentes e helpers.
Utilize mocks somente em testes isolados.
Valide os fluxos principais contra a API real antes de concluir a fase.

Comandos disponíveis; `test:e2e` será criado com o Playwright:

- `npm ci`
- `npm run dev`
- `npm run build`
- `npm run test`
- `npm run typecheck`
- `npm run lint`
- `npm run format:check`
- `npm run test:e2e`

Execute a partir de `web/`. Preserve o lockfile e não desabilite
verificações de TypeScript ou ESLint para contornar falhas.