# Fase 10: entrega — plano de implementação

Status: aprovado em 2026-12-16.
Spec: [delivery.md](delivery.md).

## ADR

Não é necessário: a fase não muda arquitetura, contratos, segurança, infraestrutura nem
dependências. As justificativas que faltam no README descrevem escolhas já feitas.

## Arquivos

| Arquivo | Mudança |
| --- | --- |
| `README.md` | reorganização, lacunas da spec, diagramas e mapeamento |
| `docs/specs/shared/delivery.md` e este plano | status e resultado da verificação |

Nenhum arquivo de `backend/`, `web/` ou do Compose muda. Tudo é do agente principal.

## Decisões

- **Mapeamento no README**, e não em outro documento: é onde o avaliador procura.
- **Evidências por arquivo, sem número de linha**, que envelhece a cada mudança.
- **Conteúdo atual aproveitado.** As seções são movidas; só se reescreve o que estiver errado,
  repetido ou faltando.
- **Links conferidos por um comando avulso**, sem ferramenta nova no projeto.

## Etapas

1. Conferir no código cada item do enunciado e anotar a evidência.
2. Reescrever o README na ordem da spec, com os três diagramas.
3. Conferir os links relativos e a sintaxe dos diagramas.
4. Executar as verificações do back-end e do front-end.
5. Verificar o clone limpo (abaixo) e rodar o Playwright nele.
6. Buscar segredos nos arquivos versionados e no histórico.
7. Delegar a revisão final a `quality-reviewer`, corrigir os impeditivos e pedir nova revisão.
8. Apresentar o resultado e aguardar a autorização de commit.

As etapas são sequenciais, e o único agente usado é o revisor.

## Clone limpo

- Clone em uma pasta temporária, com o README ainda não commitado copiado por cima.
- Projeto Compose próprio (`-p orderflow-clean`), para não tocar nos volumes da stack atual. Essa é a
  única diferença em relação ao README.
- As portas são as padrão, então a stack `orderflow` fica parada durante a verificação, com
  `docker compose stop`, e volta depois. Os dados dela são preservados.
- No fim, são removidos só os containers, volumes e imagens de `orderflow-clean` e a pasta temporária.

## Testes

| Critério | Verificação |
| --- | --- |
| 1 e 2 | clone limpo, healthchecks, exemplo em PowerShell do README e Playwright |
| 3 e 4 | conferência do enunciado, item a item, pelo agente principal e pelo revisor |
| 5 | renderização dos diagramas e comparação com o código |
| 6 | comando que testa cada caminho relativo |
| 7 | leitura do README |
| 8 | `git grep` e `git log -p` com padrões de chaves, senhas e tokens |
| 9 | comandos de `backend/CLAUDE.md` e `web/CLAUDE.md`, e o veredito do revisor |

## Resultado da verificação

Executada em 2026-12-16, no Windows:

| Verificação | Resultado |
| --- | --- |
| Back-end | build sem avisos, 542 testes aprovados e formatação correta |
| Front-end | 311 testes aprovados, lint, tipos e formatação corretos |
| Clone limpo | build sem cache em cerca de 2 minutos, todos os serviços saudáveis e o exemplo do README chegou a Finalizado |
| Playwright no clone | 127 aprovados e 5 pulados; 4 deles, os de expiração, foram aprovados em seguida com tokens curtos, e o outro é o de trace, que só roda no perfil desktop |
| Segredos | nenhum nos arquivos versionados nem no histórico |
| Diagramas e links | os três são renderizados, e todos os links relativos existem |

A primeira subida do clone falhou porque o Windows tinha reservado a porta do Jaeger. Foi resolvida
com outra `JAEGER_UI_PORT` no `.env`, e o README passou a explicar esse erro.

Não verificados: o assistente com a OpenAI real, nesta fase, e o macOS. O CI depende do push.

## Riscos

| Risco | Tratamento |
| --- | --- |
| O cache do Docker esconder um erro de build | build do clone limpo com `--no-cache` |
| A verificação revelar um defeito no código | parar, relatar e pedir aprovação antes de corrigir |
| O README ficar longo demais | tabelas curtas, com o detalhe nos ADRs e nas specs |
| O assistente não ser verificado com a OpenAI | o clone limpo roda sem chave; uma verificação real custa dinheiro e só ocorre se solicitada |
| Linux e macOS não serem testados localmente | o CI cobre o Linux; o macOS fica declarado como não verificado |

## Dependências externas

Docker em execução e acesso à internet para baixar imagens e pacotes. O CI só confirma a fase depois
do push, que depende de autorização.
