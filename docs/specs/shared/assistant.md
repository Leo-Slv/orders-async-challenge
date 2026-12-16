# Fase 7: assistente de IA

Status: aprovada em 2026-12-16.
Plano: [assistant-implementation-plan.md](assistant-implementation-plan.md).

> **Atualização da fase 9:** as rotas do assistente exigem token. Sem ele, respondem `401`, sem
> consumir o limite de perguntas. Veja [autenticação](auth.md).

## O que

1. O usuário pergunta sobre os pedidos em linguagem natural e recebe uma resposta em português,
   acompanhada dos dados consultados.
2. O modelo da OpenAI interpreta a pergunta e escolhe entre quatro consultas fixas. A aplicação
   executa a consulta no PostgreSQL; o modelo nunca produz SQL.
3. Sem chave de IA, o sistema funciona igual e a interface do assistente não aparece.

## Por quê

- O módulo é opcional e vale +5 pontos no enunciado.
- O [ADR 0005](../../adr/0005-assistente-de-ia-com-ferramentas-fixas.md) já definiu as ferramentas
  fixas. Esta spec fecha o que ele deixou em aberto: provedor, contrato, limites e erros.
- **Critério central:** os quatro exemplos do enunciado são respondidos com dados reais, e a
  interface fica oculta sem chave.

## Consultas disponíveis

| Consulta | Argumento | Resultado | Exemplo do enunciado |
| --- | --- | --- | --- |
| Pedidos criados | período | quantidade | Quantos pedidos temos hoje? |
| Pedidos por status | nenhum | quantidade atual em cada status | Quantos pedidos estão pendentes? |
| Tempo de aprovação | período | média em segundos e quantidade considerada | Qual o tempo médio para aprovar os pedidos? |
| Total finalizado | período | valor em BRL e quantidade | Qual o valor total de pedidos finalizados este mês? |

O período é `Today`, `ThisMonth` ou `AllTime`. Se a pergunta não citar um, vale `AllTime`.

### Significado dos dados

- "Hoje" e "este mês" seguem o calendário de America/Sao_Paulo, com início inclusivo e fim
  exclusivo.
- Pedidos criados usam a data de criação. Tempo de aprovação e total finalizado usam o instante em
  que o pedido passou a Finalizado, registrado no histórico.
- Tempo de aprovação é o intervalo de Pendente até Finalizado. Pedidos não finalizados não entram.
- "Pendentes" são só os pedidos em Pendente; os que estão em Processando aparecem à parte.
- Sem pedidos no período, a quantidade e o total são zero, e a média é ausente, nunca zero.

### Perguntas fora das consultas

Se o modelo não escolher nenhuma consulta, a API descarta o texto dele e devolve uma mensagem fixa,
que explica o que pode ser perguntado. Assim, nenhum número aparece sem ter vindo do banco, e o
assistente não serve de chat genérico. Isso vale para perguntas por cliente, por produto ou por
outros períodos, como "ontem".

## Contrato HTTP

### `GET /assistant`

`200` com `{ "available": true }` ou `{ "available": false }`. Indica se há chave configurada, sem
chamar o provedor.

### `POST /assistant/questions`

```json
{ "question": "Qual o valor total de pedidos finalizados este mês?" }
```

A pergunta é obrigatória e tem de 1 a 300 caracteres, sem contar espaços nas pontas.

```json
{
  "answer": "Os 12 pedidos finalizados este mês somam R$ 2.398,80.",
  "data": [
    { "query": "CompletedTotal", "period": "ThisMonth", "count": 12, "total": 2398.80 }
  ]
}
```

`data` traz o resultado exato de cada consulta, calculado pela aplicação. Fica vazio quando a
pergunta está fora das consultas.

| `query` | Campos |
| --- | --- |
| `CreatedOrders` | `period`, `count` |
| `OrdersByStatus` | `pending`, `processing`, `completed` |
| `ApprovalTime` | `period`, `count`, `averageSeconds` (nulo sem dados) |
| `CompletedTotal` | `period`, `count`, `total` |

### Erros

Seguem o ProblemDetails existente.

| Status | `code` | Quando |
| --- | --- | --- |
| 400 | `validation_error` | pergunta ausente, vazia, longa demais ou que não é texto |
| 429 | `assistant_rate_limited` | mais de 10 perguntas por minuto, somando todos os usuários |
| 502 | `assistant_failed` | provedor fora, chave recusada, saldo esgotado ou resposta inválida |
| 503 | `assistant_unavailable` | não há chave configurada |
| 504 | `assistant_timeout` | a resposta não ficou pronta em 20 segundos |

Uma falha no banco continua sendo `500`, `internal_error`. Em nenhum caso a resposta traz números
estimados ou detalhes do provedor. O log informa o motivo, para diferenciar chave recusada de saldo
esgotado.

## Interface

> A [fase 8](../web/design.md) substituiu o diálogo por um painel lateral, com gaveta em janelas
> estreitas. As demais regras continuam valendo.

- Um botão "Perguntar sobre os pedidos" na tela de pedidos abre um diálogo com o campo de pergunta
  e os quatro exemplos do enunciado, que preenchem o campo com um clique.
- O botão só aparece depois que a API confirma a disponibilidade. Sem chave, ou se a verificação
  falhar, ele não existe na página, e nenhuma pergunta é enviada.
- Durante a espera, o envio fica bloqueado e há indicação de andamento. Fechar o diálogo cancela a
  requisição.
- A resposta aparece como texto puro, e abaixo dela os "Dados consultados", formatados em pt-BR.
  Leitores de tela são avisados quando ela chega.
- Em caso de falha, a pergunta é preservada e a mensagem diz se vale tentar de novo.
- Não há histórico de conversa: cada pergunta é independente.

## Segurança, privacidade e custo

- A chave existe só na API. Não vai para o navegador, Worker, logs, traces ou imagens.
- O modelo só pode pedir as quatro consultas. A aplicação valida nome e argumentos e recusa o que
  não reconhece.
- A OpenAI recebe a pergunta, a descrição das consultas e os totais. Nunca recebe cliente, produto
  ou a lista de pedidos, salvo o que o próprio usuário escrever na pergunta.
- O armazenamento da resposta pela OpenAI é desligado em cada chamada. Segundo a documentação, os
  dados da API não treinam modelos por padrão, e registros de abuso ficam até 30 dias.
- Pergunta e resposta não vão para logs nem traces.
- Cada pergunta faz no máximo duas chamadas ao modelo, com resposta curta, além de uma nova
  tentativa em falha temporária.
- O provedor não entra nos health checks.

## Configuração

| Variável | Uso |
| --- | --- |
| `AI_API_KEY` | chave da OpenAI; vazia desliga o assistente |
| `AI_MODEL` | modelo; vazia usa `gpt-5.4-mini` |

`AI_PROVIDER`, prevista e nunca usada, sai do `.env.example`: só há um provedor.

## Fora do escopo

- Conversa com memória, histórico de perguntas e resposta em streaming.
- Consultas por cliente, produto ou período livre.
- Outros provedores, inclusive como alternativa em caso de falha.
- Gráficos e mudanças nos endpoints de pedidos.

## Critérios de aceitação

1. Com uma chave real, as quatro perguntas do enunciado são respondidas na stack, e os números
   conferem com consultas SQL independentes.
2. Os limites de "hoje" e "este mês" são respeitados perto da meia-noite de São Paulo e na virada
   do mês.
3. Sem dados, a média é ausente, e a resposta não inventa valor.
4. Pergunta fora das consultas recebe a mensagem fixa, com `data` vazio.
5. Uma consulta desconhecida ou com argumento inválido, pedida pelo modelo, não é executada.
6. Sem chave: `GET /assistant` informa a indisponibilidade, o botão não aparece, `POST` responde
   `503`, e a criação e a listagem de pedidos funcionam.
7. Provedor fora, lento, com chave recusada ou sem saldo produz o erro previsto, sem afetar os
   pedidos nem `/health/ready`.
8. A chave, a pergunta e a resposta não aparecem em logs ou traces. A requisição à OpenAI não
   contém cliente nem produto dos pedidos e pede para não armazenar a resposta.
9. O diálogo é acessível por teclado e leitor de tela, em desktop e celular, e HTML na resposta
   aparece como texto.
10. Os testes anteriores continuam passando, e o CI roda sem chave de IA.

## Decisões aprovadas

| # | Questão | Recomendação | Alternativa |
| --- | --- | --- | --- |
| 1 | Modelo | `gpt-5.4-mini`, escolhido pelo responsável depois da aprovação: US$ 0,75 por milhão de tokens de entrada e US$ 4,50 de saída. Medido: US$ 0,0008 por pergunta, em média | `gpt-6-luna`, recomendação inicial: US$ 0,10 e US$ 0,50 |
| 2 | Alcance das consultas | quatro consultas com período de três valores: cobre também "quantos foram finalizados hoje?" | só as quatro perguntas exatas: mais simples, mas qualquer variação ficaria sem resposta |
| 3 | Dados junto da resposta | exibir: permite conferir o texto do modelo com o valor do banco | só o texto: tela mais limpa, sem como perceber um erro de redação |
| 4 | Limite de 10 perguntas por minuto | incluir: protege seu saldo, com recurso nativo do ASP.NET Core | não incluir: a stack só é publicada em `127.0.0.1` |
| 5 | Lugar na interface | diálogo na tela de pedidos: ocultar é só não mostrar o botão | página própria: exigiria tratar o acesso direto sem chave |

Preços e situação dos modelos conferidos na documentação da OpenAI em 2026-12-16. `gpt-4o-mini` e
`gpt-4.1-mini`, opções comuns, serão desligados em 2027-01-14.
