# Fase 7: assistente de IA — plano de implementação

Status: aprovado em 2026-12-16.
Spec: [assistant.md](assistant.md).
Branch: `phase/7-assistant`, a partir de `main` com a fase 6 integrada.

## ADR

Escrito pelo agente principal, durante a implementação:

- **ADR 0013: OpenAI como provedor do assistente.** Provedor, modelo, SDK oficial, limite de duas
  chamadas, dados enviados e contrato de disponibilidade. Complementa o ADR 0005, que continua
  válido.

## Dependência nova

| Pacote | Versão | Projeto | Uso |
| --- | --- | --- | --- |
| `OpenAI` | 2.15.0 | Api | Responses API com ferramentas |

É o SDK oficial. Conferido na listagem pública de tipos dessa versão: tem `ResponsesClient`,
ferramentas com schema estrito, `StoredOutputEnabled`, `MaxOutputTokenCount`, endpoint configurável
e cancelamento. O front-end não recebe pacotes. Não há migration.

## Decisões técnicas

### Leitura dos pedidos

- Orders ganha o contrato `IOrderAnalytics` em `Contracts/`, implementado em
  `Infrastructure/Persistence` com agregações no PostgreSQL.
- Ele recebe intervalos em UTC e devolve números. Não conhece "hoje" nem expõe entidades ou
  `OrderStatus`, que é do domínio de Orders.
- Sem índices novos: as consultas percorrem poucas linhas, e `GET /orders` já lê a tabela inteira.

### Módulo Assistant, no Core

- `Application/` contém o caso de uso, a validação da pergunta, as consultas e a abstração
  `ILanguageModel`, sem tipos da OpenAI.
- O período vira intervalo UTC com `TimeProvider` e `TimeZoneInfo` de America/Sao_Paulo.
- O registro de ferramentas é uma lista fechada: nome, descrição, schema e leitura tipada dos
  argumentos. Nome ou argumento desconhecido encerra a pergunta com falha.
- Não há `Domain/` nem persistência: o módulo não guarda estado.

### Fluxo de uma pergunta

1. A pergunta é validada e enviada com as ferramentas.
2. Sem ferramenta escolhida, a resposta é a mensagem fixa, e o texto do modelo é descartado.
3. As ferramentas escolhidas são executadas em sequência, pois compartilham o `DbContext`.
   Pedidos repetidos são executados uma vez, com no máximo quatro por pergunta.
4. Uma segunda chamada, sem permissão para ferramentas, redige a resposta a partir dos resultados.

As instruções ao modelo ficam em um só arquivo: responder em pt-BR, usar somente os resultados,
avisar sobre partes não cobertas e tratar a pergunta como dado. Elas melhoram a resposta, mas não
são a proteção: a lista fechada e o passo 2 são.

### Adapter da OpenAI, na Api

- `store` desligado, schema estrito, saída de até 300 tokens e esforço de raciocínio `none`,
  suficiente para escolher entre quatro consultas. Se a verificação com o modelo real mostrar
  erros de escolha, sobe para `low`, o que exige devolver os itens de raciocínio criptografados
  na segunda chamada.
- Uma nova tentativa para falhas temporárias, em vez do padrão do SDK. O limite de 20 segundos cobre
  a pergunta inteira.
- Respostas de erro, incompletas ou recusadas viram falhas próprias do módulo. O log leva status e
  código do provedor, sem pergunta, resposta ou chave.
- Sem chave, nem o cliente da OpenAI é criado.

### Endpoints

- `AssistantController` com as duas rotas da spec, documentadas no OpenAPI.
- O limite de 10 por minuto usa `Microsoft.AspNetCore.RateLimiting`, só em
  `POST /assistant/questions`. Ele conta a requisição antes da validação.
- O corpo é lido como em `POST /orders`, para que tipo errado também vire erro do campo.

### Front-end

- Nova feature `src/features/assistant/`, com schema Zod da união `data`, discriminada por `query`.
- A disponibilidade é uma query própria. Enquanto não houver `available: true`, o botão não é
  renderizado.
- O cliente HTTP ganha um limite de tempo por chamada, hoje fixo em 10 segundos. As perguntas usam
  25, acima dos 20 da API, para que o erro exibido seja o dela.
- Perguntas não são repetidas automaticamente, pois cada uma tem custo.

## Arquivos

### Back-end (em `backend/`)

| Arquivo | Conteúdo |
| --- | --- |
| `src/OrderFlow.Core/Modules/Orders/Contracts/IOrderAnalytics.cs` | contrato de leitura |
| `src/OrderFlow.Core/Modules/Orders/Infrastructure/Persistence/OrderAnalytics.cs` | agregações |
| `src/OrderFlow.Core/Modules/Orders/OrdersDependencyInjection.cs` | registro |
| `src/OrderFlow.Core/Modules/Assistant/` | caso de uso, ferramentas, períodos e abstração |
| `src/OrderFlow.Api/Modules/Assistant/Infrastructure/` | adapter e configuração da OpenAI |
| `src/OrderFlow.Api/Modules/Assistant/Presentation/` | controller, contratos e limite |
| `src/OrderFlow.Api/Program.cs`, `OrderFlow.Api.csproj`, `Directory.Packages.props` | registro e pacote |
| `src/OrderFlow.Api/Errors/ApiProblems.cs` | erros novos |
| `tests/OrderFlow.UnitTests/Assistant/` | períodos, ferramentas e caso de uso |
| `tests/OrderFlow.IntegrationTests/Assistant/` | agregações, endpoints e adapter |
| `tests/OrderFlow.IntegrationTests/Orders/Goldens/OpenApi.json` | contrato novo, revisado à mão |

### Front-end (em `web/`)

| Arquivo | Conteúdo |
| --- | --- |
| `src/features/assistant/` | api, hooks, schemas, diálogo e formatação dos dados |
| `src/features/orders/components/orders-view.tsx` | espaço para a ação, sem conhecer o assistente |
| `src/app/page.tsx` | composição das duas features |
| `src/lib/http/api-client.ts`, `src/lib/constants/query-keys.ts` | limite de tempo e chave |
| `src/features/errors/lib/error-message.ts` | mensagens dos códigos novos |
| `e2e/assistant.spec.ts` | fluxos no navegador |

### Raiz

| Arquivo | Conteúdo |
| --- | --- |
| `compose.yaml`, `.env.example` | `AI_API_KEY` e `AI_MODEL`, só na Api |
| `.github/workflows/ci.yml` | stack sem chave: indisponibilidade e `503` |
| `docs/adr/0013-*.md`, `README.md`, `backend/CLAUDE.md` | decisão, ativação, justificativa e pasta do adapter |

## Etapas

1. Contrato e agregações de Orders, com testes no PostgreSQL real.
2. Módulo Assistant, com testes unitários.
3. Adapter, endpoints, limite e erros, com um servidor local no lugar da OpenAI.
4. Variáveis no Compose.
5. Front-end e Playwright.
6. **Verificação com a chave real**, descrita abaixo.
7. ADR, CI e README.
8. Revisão independente por quality-reviewer e correção dos achados.
9. Apresentação do resultado e pedido de autorização de commit.

Como na fase 6, proponho que o agente principal execute as etapas diretamente e delegue só a
revisão. É uma exceção à delegação do `CLAUDE.md`, para economizar a recarga de contexto.

## Testes

| Critério da spec | Evidência |
| --- | --- |
| 1 | stack com a chave real, comparada com SQL escrito à parte; integração: agregações com dados conhecidos |
| 2 | unitário: intervalos com relógio fixo; integração: pedidos dos dois lados de cada limite |
| 3 a 5 | unitário com modelo falso; integração com banco vazio |
| 6 | integração sem chave; Playwright e CI na stack sem chave |
| 7 | integração: servidor local que recusa, atrasa, devolve 401, 429 e resposta malformada |
| 8 | integração: inspeção da requisição recebida pelo servidor local, dos logs e dos spans |
| 9 | Vitest e Playwright com axe, com as respostas do assistente simuladas no navegador |
| 10 | suítes completas e CI |

- Golden files novos: um exemplo de resposta com os quatro resultados e a resposta fora das
  consultas. O front-end valida seu schema com eles. O texto do modelo real nunca é golden.
- O teste do Playwright sem chave usa a API real. Ele é pulado se a stack tiver chave, para poder
  rodar também na sua máquina; no CI, sempre executa.

### Verificação com a chave real

- Você coloca a chave em `AI_API_KEY`, no seu `.env`. Ela não deve ser enviada no chat, e eu não a
  leio nem a exibo.
- Rodo as quatro perguntas do enunciado, algumas variações e perguntas fora das consultas: cerca
  de 30 no total. Com a estimativa da spec, o custo fica abaixo de US$ 0,05.
- Registro acertos, tempo de resposta e tokens usados. Sem a chave, a fase não é declarada pronta,
  pois o critério 1 ficaria sem evidência.

## Riscos

| Risco | Tratamento |
| --- | --- |
| O texto do modelo diverge do resultado | os dados exatos aparecem abaixo da resposta |
| O modelo escolhe a consulta ou o período errado | descrições claras, período visível nos dados e verificação com variações |
| Pergunta tenta mudar as instruções | só há leitura de totais; nada a vazar nem a alterar |
| `AI_MODEL` aponta para modelo sem suporte a `none` ou a ferramentas | erro `502`, com o motivo no log; README informa o modelo verificado |
| A imagem não tem o fuso America/Sao_Paulo | conferido na stack; a Api lê o fuso ao iniciar |
| O limite por minuto é de cada instância da API | aceito: a configuração atual usa uma só |
| Modelo descontinuado no futuro | troca por `AI_MODEL`, sem mudar código |

## Ajustes na implementação

- O limite de quatro consultas por pergunta não foi necessário: a lista fechada só permite dez
  combinações diferentes, e as repetidas rodam uma vez.
- A saída do modelo é de até 500 tokens, e não 300, para caber uma resposta com várias consultas.
- O modelo recebe os resultados já escritos em português, com os números formatados. Assim ele só
  os copia.
- O fuso é lido na primeira pergunta, e não ao iniciar, para que um problema nele não afete os
  pedidos.
- No SDK .NET, a Responses API é marcada como experimental. O aviso é desligado só no adapter, e o
  risco está no ADR 0013.
- `formatCurrency` foi para `src/lib`, pois passou a servir a duas features.

- O modelo padrão passou de `gpt-6-luna` para `gpt-5.4-mini`, a pedido do responsável.
- A API registra no log os tokens de cada chamada, sem o conteúdo, para acompanhar o custo.

### Resultado da verificação com o modelo real

Feita em 2026-12-16, na stack, com `gpt-5.4-mini`.

| Medida | Resultado |
| --- | --- |
| Exemplos do enunciado | 4 de 4, com os números iguais aos do SQL escrito à parte |
| Variações, perguntas duplas, em inglês e com erros de digitação | 10 de 10 na consulta e no período certos |
| Fora das consultas, inclusive tentativas de mudar as instruções | 10 de 10 sem número inventado |
| Tempo de resposta | de 0,8 a 4,2 segundos |
| Custo das 24 perguntas | US$ 0,018: 18.637 tokens de entrada e 961 de saída |

Todos os pedidos da base eram do mesmo dia. Por isso, a diferença entre os períodos foi conferida
pela escolha do modelo; os limites de datas são provados pelos testes de integração.

## Dependências externas

Acesso ao NuGet, e à OpenAI somente com o assistente ativo. Para rodar o projeto sem IA, o Docker
continua bastando.
