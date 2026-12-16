# Fase 10: entrega

Status: aprovada em 2026-12-16.
Plano: [delivery-implementation-plan.md](delivery-implementation-plan.md).

## O que

1. O README passa a conter tudo o que o enunciado pede na entrega: execução, justificativa das
   tecnologias, decisões, limitações, diagramas e mapeamento dos requisitos.
2. A stack é verificada a partir de um clone limpo, seguindo só o README.
3. O projeto passa por uma revisão final completa.

## Por quê

- Documentação e DX valem 15% da avaliação, e o README é a primeira coisa que o avaliador abre.
- Com o mapeamento, o avaliador encontra cada requisito e a prova dele sem procurar no código.
- Cada fase foi revisada isoladamente. Falta uma verificação do conjunto.

## Situação atual

O README já explica execução, telas, autenticação, API, assistente, processamento e testes. Faltam:

| Lacuna | Detalhe |
| --- | --- |
| Início da execução | não há `git clone`, nem como conferir que tudo subiu, parar ou recomeçar |
| Justificativas | faltam .NET, PostgreSQL, EF Core, RabbitMQ e Docker Compose; os dois primeiros são obrigatórios, e basta dizer como são usados |
| Limitações | espalhadas por telas, autenticação e arquitetura |
| Diagramas | só o de componentes |
| Mapeamento | não existe |

## Requisitos

### README

- Em pt-BR, nesta ordem: resumo, como rodar, uso, arquitetura, tecnologias e decisões, requisitos
  do desafio, premissas e limitações, desenvolvimento e testes, estrutura.
- **Como rodar** vai do `git clone` ao primeiro pedido finalizado e traz parar, recomeçar do zero e
  os problemas comuns. O único pré-requisito além do Git é o Docker.
- **Tecnologias:** cada escolha livre do enunciado (acesso a dados, mensageria, estilização,
  infraestrutura e IA) tem o motivo e a alternativa descartada. O detalhe fica nos ADRs.
- **Limitações** reunidas em uma única seção, sem perder nenhuma das atuais.
- O conteúdo atual pode ser movido e encurtado, mas nenhuma informação correta se perde.

### Diagramas

Em Mermaid, que o GitHub exibe sem ferramentas:

1. componentes (o atual, revisado);
2. sequência de um pedido, da criação ao aviso na tela;
3. estados do pedido, com os três status e as duas transições.

### Mapeamento dos requisitos

Uma tabela com todos os itens do enunciado: back-end, regras, front-end, infraestrutura, módulo de
IA, diferenciais e entrega. Cada linha diz como foi atendido e leva à evidência, que é um arquivo de
código ou de teste existente. Um item atendido em parte é declarado assim.

### Revisão final

- Enunciado, README, ADRs e comportamento real conferidos entre si.
- Busca por segredos nos arquivos versionados e no histórico do Git.
- Build, testes, lint, typecheck, formatação e Playwright executados por completo.

## Fora do escopo

- Funcionalidades novas e mudanças de comportamento. Um defeito encontrado é relatado; a correção só
  entra se impedir a entrega e com aprovação.
- O ajuste visual da fase 9.1, que foi abandonado.
- Publicação em nuvem, licença, vídeo e capturas de tela.

## Critérios de aceitação

1. Um clone limpo, sem volumes nem `.env` anteriores, sobe só com os comandos do README, na ordem em
   que aparecem.
2. Nesse clone, é possível criar uma conta e um pedido e vê-lo chegar a Finalizado.
3. Todo item do enunciado aparece no mapeamento, com uma evidência que existe.
4. Toda escolha livre do enunciado tem justificativa no README.
5. Os três diagramas são exibidos e correspondem ao código.
6. Todos os links relativos do README apontam para arquivos existentes.
7. As limitações conhecidas estão em uma única seção.
8. Nenhum segredo real nos arquivos versionados nem no histórico.
9. Todas as verificações passam, e a revisão independente não tem achados impeditivos.
