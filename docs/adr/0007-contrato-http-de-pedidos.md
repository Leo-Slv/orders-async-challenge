# ADR 0007: Contrato HTTP de pedidos

## Status

Aceito em 2026-12-15.

## Contexto

O enunciado define as rotas de pedidos e nomeia os atributos em português (id,
cliente, produto, valor, status e data_criacao), mas não fixa o formato do JSON
nem dos erros. O front-end dependerá dos dois, e mudá-los depois exigiria
alterar as duas aplicações.

As diretrizes pedem código em inglês e interface em pt-BR. O ADR 0004 exige que
o front-end compare versões do pedido para ignorar notificações antigas.

## Decisão

- O JSON usa nomes em inglês, em camelCase, e status em inglês:

  | Enunciado | JSON |
  | --- | --- |
  | id | `id` |
  | cliente | `customer` |
  | produto | `product` |
  | valor | `amount` |
  | status | `status` |
  | data_criacao | `createdAt` |
  | Pendente | `Pending` |
  | Processando | `Processing` |
  | Finalizado | `Completed` |

- O front-end traduz os status para português.
- `amount` é um número JSON em BRL, com duas casas decimais e limite de
  999.999.999,99. Datas são ISO 8601 em UTC, com sufixo `Z`.
- Toda representação do pedido inclui `version`, que cresce a cada transição.
- Todo erro usa ProblemDetails com a extensão `code`, em snake_case. Clientes
  decidem pelo `code`. Erros de campo trazem `errors`, com mensagens em pt-BR.
- Golden tests fixam esses formatos.

Os campos, limites e códigos completos estão na
[spec da fase 2](../specs/backend/orders-core.md).

## Alternativas

- **Nomes em português, como no enunciado:** correspondência direta, mas
  misturaria idiomas no código ou exigiria um mapeamento em cada campo.
- **Valor como texto ou em centavos:** evita perda de precisão, mas complica o
  consumo. Com o limite escolhido, o número é exato também em JavaScript.
- **Mensagens de erro em inglês:** exigiria traduzir cada uma no front-end.
- **Envelope próprio para respostas e erros:** repete o que o status HTTP e
  ProblemDetails já oferecem.
- **Incluir `version` só com o SignalR:** mudaria o contrato já em uso.

## Consequências

- O README precisa mostrar a correspondência com os nomes do enunciado.
- Renomear campos, status ou códigos quebra o front-end e exige coordenação.
- Outro idioma na interface exigiria traduzir as mensagens a partir do `code`.
- `version` passa a ser público, embora nasça como controle de concorrência.
