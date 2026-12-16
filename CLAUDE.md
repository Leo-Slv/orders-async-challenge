# OrderFlow — Diretrizes do projeto

## Visão e escopo

OrderFlow é um sistema de gestão de pedidos com processamento assíncrono,
acompanhamento de status em tempo real e consultas analíticas opcionais.

A fonte oficial de requisitos é `docs/challenge.md`.
Leia o enunciado antes de especificar ou implementar funcionalidades.

As decisões arquiteturais aprovadas complementam o enunciado.
Os padrões de OrderCore e Marfim são referências técnicas, não requisitos.
Consulte-os somente para leitura em `../refs/OrderCore` e
`../refs/Marfim`; nunca os altere nem versione seu conteúdo.
Em caso de conflito, prevalece o enunciado.

Não introduza pagamentos, Stripe, catálogo, estoque, gestão de clientes,
e-mails, auditoria, carrinho, painel admin ou BFF.
Cliente e produto são atributos do pedido, não módulos independentes.

A autenticação se limita a registro e login com JWT (ADR 0014).
Não introduza confirmação de e-mail, recuperação de senha, perfis e
permissões ou login social.
Usuário é uma entidade de autenticação, não um módulo de gestão de
clientes, e os pedidos não têm vínculo com ele.

Priorize simplicidade, confiabilidade e facilidade de execução.

## Organização

- `backend/`: solução .NET (`OrderFlow.slnx`) com o núcleo
  `OrderFlow.Core`, os executáveis `OrderFlow.Api`, `OrderFlow.Worker`
  e `OrderFlow.Migrator` em `src/`, e os testes em `tests/`.
- `backend/CLAUDE.md`: padrões técnicos do back-end.
- `web/`: aplicação Next.js e seus testes.
- `web/CLAUDE.md`: padrões técnicos do front-end.
- `docs/challenge.md`: enunciado oficial, preservado integralmente.
- `docs/specs/shared/`: specs que envolvem back-end e front-end.
- `docs/specs/backend/`: specs exclusivas do back-end.
- `docs/specs/web/`: specs exclusivas do front-end.
- `docs/adr/`: decisões arquiteturais e diagramas relacionados.
- `.claude/agents/`: agentes especializados.
- `.github/workflows/`: integração contínua (build, testes, format,
  lint, typecheck e build das imagens).
- `compose.yaml`: orquestração do ambiente (stack `orderflow`).
- `.env.example`: configuração de exemplo.
- `.env`: configuração local não versionada.
- `README.md`: execução, arquitetura e justificativas técnicas.

Não crie pastas de documentação paralelas em backend/ ou web/.

## Execução com Docker

Toda a aplicação roda no Docker, em uma única stack Compose chamada
`orderflow`, definida em `compose.yaml`.

`cp .env.example .env` e `docker compose up --build` sobem tudo:
postgres, rabbitmq, migrate (execução única), api, worker, web,
pgadmin e jaeger. Para apenas rodar o projeto, a máquina não precisa
de .NET, Node ou PostgreSQL: basta o Docker.

- Um container por serviço, com healthchecks e `depends_on` por condição.
- Dockerfile .NET multi-stage com um target por executável, gerando uma
  imagem para api, worker e migrate.
- Nenhum segredo dentro de imagens.
- O navegador acessa a API por `localhost`, não pelo nome do serviço.
- pgAdmin já vem com o servidor do banco registrado.
- Portas padrão: web 3000, api 8080, pgAdmin 5050, RabbitMQ 15672,
  Jaeger 16686.

A fundação só está pronta se a stack subir a partir de um clone limpo.

## Desenvolvimento e verificação

- Build, testes, lint, typecheck e format rodam localmente, com o SDK
  .NET 10 (fixado em `backend/global.json`) e o Node, usando os comandos de
  `backend/CLAUDE.md` e `web/CLAUDE.md`.
- Testes de integração usam Testcontainers com o Docker do host.
- O Playwright roda contra a stack Compose em execução.
- O CI executa os mesmos comandos, mais o build das imagens.

## Idioma

- Conversação, relatórios e instruções dos agentes: português.
- Código, identificadores, comentários e testes: inglês.
- Specs, planos de implementação e ADRs: português.
- Interface e README: pt-BR.
- Commits e PRs (título e descrição): português.
- Enunciado: preserve o conteúdo e idioma originais.

## Regras de negócio críticas

- Pedido contém id, cliente, produto, valor, status e data de criação.
- A única sequência válida é Pendente → Processando → Finalizado.
- O domínio protege as transições, inclusive sob concorrência.
- O histórico registra o estado inicial e cada transição efetiva.
- POST /orders grava pedido, histórico inicial e outbox atomicamente.
- OrderCreated possui CorrelationId = OrderId e MessageId único.
- Republicações e retries preservam o MessageId original.
- O consumidor é idempotente e recuperável após interrupções.
- Reentrega em Processando deve permitir concluir o pedido.
- A mensagem só é considerada tratada após conclusão persistida.
- A espera de 5 segundos ocorre sem transação aberta.
- Prefetch e concorrência efetiva do consumidor são maiores que 1.
- Worker e relay devem ser seguros com múltiplas instâncias.
- Worker publica mudanças de status; API notifica via SignalR.
- Front-end utiliza polling quando SignalR estiver indisponível.
- Datas são persistidas em UTC; valores monetários em BRL, com decimal.
- Hoje e este mês são interpretados em America/Sao_Paulo.
- Tempo médio de aprovação: de Pendente até Finalizado, pelo histórico.
- IA utiliza ferramentas fixas de consulta, nunca SQL livre.
- A aplicação funciona sem chave de IA; a interface de IA fica oculta.
- Pedidos, hub e assistente exigem token; só autenticação, health e
  documentação da API são públicos.
- Um refresh token já usado nunca rende outro.
- A chave do JWT existe só na Api; o Worker não conhece usuários.

## Segredos

- Nunca versione `.env`, credenciais, tokens ou chaves reais.
- Mantenha `.env.example` atualizado com valores fictícios.
- Utilize variáveis de ambiente para configurações sensíveis.
- Não exponha segredos ao navegador, logs, traces ou relatórios.
- Não copie caminhos locais ou configurações de outros projetos.
- Inspecione o diff quanto a segredos antes de solicitar commit.

## Responsabilidades e delegação

O agente principal é responsável por planejamento, coordenação,
documentação global, integração contínua e integração entre agentes.

Delegue conforme a responsabilidade predominante:

- `backend-engineer`: Orders, Assistant, Auth, domínio, use cases, API REST,
  persistência de negócio, migrations, Migrator, OpenAPI e health checks
  de API/DB.
- `messaging-engineer`: Messaging, outbox relay, inbox, RabbitMQ,
  executável Worker, SignalR, observabilidade, Dockerfiles, Compose e
  ambiente.
- `frontend-engineer`: aplicação web, integração HTTP, cliente SignalR,
  experiência do usuário, acessibilidade e testes Playwright.
- `quality-reviewer`: revisão independente, build, testes e veredito,
  sem alterar arquivos.

O agente principal mantém README, specs, planos, ADRs, diagramas,
`.github/workflows/` e o mapeamento dos requisitos do desafio.

Cada agente de implementação escreve os testes do próprio escopo.
O revisor verifica sua qualidade e execução; não escreve correções.

Dockerfiles, inclusive web/Dockerfile, pertencem a messaging-engineer.
O Migrator pertence a backend-engineer; sua orquestração pertence
a messaging-engineer.

Os Program.cs da Api e do Migrator pertencem a backend-engineer; o do
Worker pertence a messaging-engineer. Mudanças no Core que afetem mais
de um executável exigem coordenação entre os dois.
Na Api, messaging-engineer registra o hub e o consumidor de
notificações em um arquivo de extensão próprio; backend-engineer
apenas o chama no Program.cs.
`.gitignore` pertence ao agente principal.

Configurações compartilhadas e arquivos de integração exigem
coordenação prévia. Nunca atribua o mesmo arquivo a dois agentes
simultaneamente.

Execute tarefas em paralelo apenas quando não houver dependências
pendentes ou conflito de propriedade de arquivos.

## Fluxo de trabalho

1. Leia o enunciado e as diretrizes aplicáveis.
2. Inspecione o código existente.
3. Escreva a spec em `docs/specs/<area>/<feature>.md`.
4. Resolva ambiguidades de requisitos e contratos.
5. Escreva `<feature>-implementation-plan.md` ao lado da spec.
6. Apresente o plano e aguarde minha aprovação explícita.
7. Delegue e implemente somente o escopo aprovado.
8. Execute testes e verificações aplicáveis.
9. Delegue a revisão independente a quality-reviewer.
10. Corrija os achados impeditivos e solicite nova revisão.
11. Atualize a documentação afetada.
12. Apresente o resultado e aguarde minha autorização de commit.

A spec descreve WHAT/WHY; o plano descreve HOW, arquivos, riscos,
dependências e testes.

Mudanças relevantes no plano exigem nova aprovação.
Não implemente fases futuras antecipadamente.

## ADRs

- Toda decisão que mude arquitetura, contratos entre aplicações,
  segurança, infraestrutura ou adicione dependência relevante exige um
  ADR em `docs/adr/`, em português, na mesma branch da mudança.
- Numeração sequencial (`NNNN-titulo.md`), com as seções Status,
  Contexto, Decisão, Alternativas e Consequências.
- O plano de implementação informa se a fase precisa de ADR e qual.
- ADR aceito não é reescrito: uma nova decisão cria outro ADR que o
  substitui, e o anterior passa a apontar para ele.
- quality-reviewer trata ADR ausente como achado impeditivo.

## Definição de pronto

- Critérios de aceitação atendidos com evidências.
- Regras afetadas cobertas por testes.
- Build, testes, lint, typecheck e formatação aplicáveis aprovados.
- Contratos entre módulos e aplicações consistentes.
- Cenários críticos de falha e concorrência verificados.
- Documentação atualizada conforme a implementação real.
- Nenhum segredo ou funcionalidade fora do escopo.
- Revisão independente sem achados impeditivos.
- Pendências, limitações e verificações não executadas comunicadas.

Não declare uma fase pronta com verificações essenciais bloqueadas.

## Git

- Utilize uma branch por fase: `phase/<number>-<description>`.
- Preserve alterações preexistentes do usuário.
- Somente o agente principal realiza operações Git de escrita.
- Utilize Conventional Commits com a descrição em português; o tipo
  e o escopo seguem o padrão (ex.: `feat(orders): cria endpoint de pedidos`).
- Títulos e descrições de PR em português.
- NUNCA inclua Co-Authored-By ou menção a IA nos commits nem nos PRs
  (título, descrição e comentários).
- Commit e push somente mediante minha solicitação explícita.
- Autorização de commit não implica autorização de push.
- Não faça merge, force-push, reset destrutivo ou descarte de
  alterações sem autorização explícita.