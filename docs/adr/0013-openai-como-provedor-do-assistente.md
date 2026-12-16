# ADR 0013: OpenAI como provedor do assistente

## Status

Aceito em 2026-12-16.

## Contexto

O ADR 0005 definiu que o modelo só escolhe entre consultas fixas e deixou em aberto o provedor, o
modelo, o contrato HTTP, os limites e o comportamento fora das consultas. Cada pergunta tem custo
para o dono da chave, e o sistema precisa funcionar sem ela.

## Decisão

- **Provedor e modelo:** OpenAI, com `gpt-5.4-mini` por padrão, trocável por `AI_MODEL`. Na
  verificação com o serviço real, escolheu a consulta certa nas 24 perguntas, por cerca de
  US$ 0,0008 cada.
- **Integração:** Responses API, pelo SDK oficial `OpenAI`, restrita a um adapter na Api. O Core
  conhece só a abstração `ILanguageModel`.
- **Duas chamadas por pergunta:** a primeira escolhe as consultas; a segunda, sem permissão para
  escolher outras, redige a resposta. Cada uma admite uma nova tentativa em falha temporária. A
  pergunta inteira tem 20 segundos.
- **Números confiáveis:** a API devolve, junto do texto, o resultado exato de cada consulta, e a
  tela mostra os dois. Se nenhuma consulta for escolhida, o texto do modelo é descartado e trocado
  por uma mensagem fixa.
- **Dados enviados:** a pergunta, a descrição das consultas e os totais. Nenhum dado de pedido
  individual. O armazenamento pela OpenAI é desligado em cada chamada.
- **Disponibilidade:** `GET /assistant` informa se há chave. Sem ela, o adapter não é criado, e as
  perguntas recebem `503`.
- **Custo:** 10 perguntas por minuto, no total, com o limitador do ASP.NET Core.
- **Logs e traces:** levam só os tokens usados e o status e o código de erro do provedor. As mensagens dele são
  descartadas, pois podem citar parte da chave.

## Alternativas

- **`gpt-6-luna`:** mais barato (US$ 0,10 e US$ 0,50 por milhão de tokens, contra US$ 0,75 e
  US$ 4,50). Preterido por preferência do responsável pelo projeto por um modelo mini; pode ser
  usado por `AI_MODEL`, mas não foi verificado.
- **Chat Completions:** também aceita ferramentas, mas a documentação dos modelos da OpenAI limita
  esse uso em alguns deles, como o `gpt-6-luna`, o que dificultaria a troca.
- **HTTP direto, sem SDK:** evitaria a dependência, mas exigiria escrever e manter os contratos, as
  novas tentativas e o tratamento de erros.
- **`Microsoft.Extensions.AI`:** abstração para vários provedores, sem uso aqui, pois só há um.
- **Raciocínio ligado:** mais tempo e tokens para escolher entre quatro consultas.
- **Resposta montada por texto fixo, sem a segunda chamada:** seria exata e mais barata, mas não
  interpretaria a pergunta ao responder, como pede o enunciado.

## Consequências

- O SDK marca a Responses API como experimental no .NET (`OPENAI001`). Uma atualização do pacote
  pode exigir mudanças, limitadas ao adapter. A versão é fixa.
- O texto do modelo ainda pode divergir do resultado. Os dados exibidos são a referência.
- Só há resposta para as quatro consultas e os períodos hoje, este mês e todo o histórico.
- O limite de perguntas é de cada instância da API; hoje há uma só.
- Quando o modelo for descontinuado, basta trocar `AI_MODEL`.
- O ADR 0005 continua válido; este o complementa.
