# Fase 4: telas de pedidos

Status: aprovada em 2026-12-15.
Plano: [orders-web-implementation-plan.md](orders-web-implementation-plan.md).

> **Atualização da fase 9:** as telas de pedidos exigem uma sessão, e o CORS passou a aceitar
> credenciais e o cabeçalho `Authorization`. Veja [autenticação](auth.md).

A spec fica em `shared/` porque, além do front-end, a API precisa liberar o acesso do
navegador.

## O que

O navegador passa a listar, criar e detalhar pedidos, e mostra as mudanças de status sem
recarregar a página:

| Rota | Tela |
| --- | --- |
| `/` | lista de pedidos, com o botão **Novo pedido**, que abre o formulário |
| `/orders/{id}` | detalhe do pedido, com a linha do tempo de status |

As telas consultam a API periodicamente (polling). O SignalR entra em uma fase posterior, e
este polling passa a ser o fallback previsto no ADR 0004.

## Por quê

- Lista, formulário, detalhe e feedback de status são os requisitos de front-end do enunciado.
- Começar pelo polling entrega o fluxo completo sem depender do SignalR.

## Contrato

O contrato HTTP da [fase 2](../backend/orders-core.md) não muda. Ele já tem todos os dados
das telas.

### Acesso do navegador (CORS)

Hoje a API não envia cabeçalhos CORS, e o navegador bloqueia as chamadas do front-end.

- A API aceita uma única origem, definida por `WEB_ORIGIN`, que já existe no `.env.example`.
- São liberados os métodos `GET` e `POST` e o cabeçalho `Content-Type`, sem credenciais.
- Respostas de erro também levam os cabeçalhos CORS; sem eles, o navegador esconderia o
  `code` e a tela mostraria uma falha de rede.
- Sem `WEB_ORIGIN`, a API inicia e não libera nenhuma origem. Com valor inválido, inclusive
  `*`, ela não inicia.
- O front-end precisa ser aberto no endereço configurado: `http://localhost:3000` e
  `http://127.0.0.1:3000` são origens diferentes.

## Lista

- Ordem da API: do mais recente ao mais antigo. Sem filtros, busca ou paginação.
- No desktop, a tabela tem as colunas Pedido, Cliente, Produto, Valor, Status e Criado em.
- Em telas estreitas, ela continua sendo uma tabela, com as colunas Pedido e Status. Cliente,
  produto, valor e data aparecem dentro da célula do pedido. Nenhum dado some e não há
  rolagem horizontal a partir de 320 px.
- A coluna Pedido mostra os 8 **últimos** caracteres do `id` e leva ao detalhe. O início do
  UUID v7 é um instante, então pedidos próximos teriam o mesmo prefixo.
- Textos longos são cortados na lista e aparecem inteiros no detalhe.

| Situação | O que a tela mostra |
| --- | --- |
| Primeira carga | esqueleto da tabela |
| Sem pedidos | mensagem e botão para criar o primeiro |
| Falha na primeira carga | erro com **Tentar novamente**, nunca a lista vazia |
| Falha em uma atualização | os últimos dados, com o aviso de que estão desatualizados |

## Formulário

Abre em um diálogo sobre a lista, com Cliente, Produto e Valor.

- As regras são as da API: textos de 1 a 200 caracteres sem contar espaços das pontas e sem
  caracteres de controle; valor maior que zero, até 999.999.999,99, com no máximo duas casas.
- **Valor** aceita o formato brasileiro, e o ponto como separador decimal quando seguido de
  uma ou duas casas:

  | Digitado | Entendido |
  | --- | --- |
  | `199,9` ou `199.90` | R$ 199,90 |
  | `1.234` ou `1.234,00` | R$ 1.234,00 |
  | `1,234` ou `12.34,5` | inválido |

  Ao sair do campo, o valor é reescrito no formato completo (`1.234,00`), para que se veja o
  que será enviado. Nada é arredondado.
- Os erros aparecem junto de cada campo, e o foco vai para o primeiro inválido. Erros de
  campo devolvidos pela API aparecem no mesmo lugar.
- Durante o envio, o botão fica desabilitado e o diálogo não fecha. O POST nunca é repetido
  automaticamente.
- Após o 201, o diálogo fecha, a lista é atualizada e uma confirmação oferece o link para o
  pedido.
- Em caso de falha, os valores digitados permanecem. Sem resposta, por timeout ou queda de
  rede, ou com erro 5xx, o pedido pode ter sido criado: a mensagem pede para conferir a lista
  antes de tentar de novo.

## Detalhe

- Mostra todos os atributos, com o `id` completo, e funciona por acesso direto à URL.
- A linha do tempo mostra Pendente, Processando e Finalizado. As etapas concluídas e seus
  horários, com segundos, vêm somente do `history`. Etapas futuras aparecem como tal, sem
  horário.
- Um `id` inexistente ou que não é UUID mostra "Pedido não encontrado", com link para a
  lista.
- Carregamento e falhas seguem as mesmas regras da lista.

## Feedback de status

- Cada status tem texto, ícone e cor próprios. A cor nunca é a única diferença.
- Quando um status muda, a linha ou a etapa recebe um destaque breve. A primeira carga não
  destaca nada. Com `prefers-reduced-motion`, não há animação.
- A mudança é anunciada a leitores de tela, com uma única mensagem por atualização. O foco
  não se move, e atualizações sem mudança não são anunciadas.
- A interface nunca simula uma transição: só mostra o que a API devolveu.

## Atualização periódica

| Situação | Intervalo |
| --- | --- |
| Lista com algum pedido não finalizado, ou detalhe de um pedido não finalizado | 2 segundos |
| Lista com todos finalizados, ou vazia | 10 segundos |
| Lista ou detalhe cuja primeira carga falhou | 10 segundos, além do botão **Tentar novamente** |
| Detalhe de um pedido finalizado ou não encontrado | não consulta |

- Como `Processando` dura 5 segundos, 2 segundos bastam para que ele apareça na tela.
- Com a aba em segundo plano, a consulta para. Ao voltar, os dados são atualizados na hora.
- Uma consulta sem resposta é cancelada em 10 segundos.
- Se uma atualização falha, a consulta continua no mesmo ritmo, e a tela se recupera sozinha.
- Um indicador em texto mostra se a atualização automática está ativa e o horário da última
  bem-sucedida. Se a última consulta falhou, ele diz que os dados podem estar desatualizados.

## Apresentação

> A [fase 8](../web/design.md) substituiu o visual e passou a escolher as colunas da tabela pela
> largura dela. As demais regras continuam valendo.

- Textos em pt-BR, valores em BRL e datas em `America/Sao_Paulo`, seja qual for o fuso do
  navegador.
- Mensagens de erro são escolhidas pelo `code`, sem mostrar detalhes internos. As mensagens
  de campo da API já vêm prontas em pt-BR.
- Uma resposta fora do contrato é tratada como erro, não exibida pela metade.
- Navegação completa por teclado, foco visível e contraste WCAG AA.
- O link para a documentação da API passa para o cabeçalho.

## Fora do escopo

- SignalR, evento de mudança de status e indicador de conexão em tempo real.
- Assistente de IA e tracing.
- Filtros, busca, ordenação, paginação, edição e exclusão de pedidos.
- Tema escuro e outros idiomas.
- Proteção no servidor contra envio repetido do mesmo pedido.

## Critérios de aceitação

1. No navegador, contra a stack real, um pedido criado pelo formulário aparece na lista e
   chega a `Finalizado` sem recarregar a página, no desktop e em uma tela de celular.
2. O detalhe desse pedido mostra os dados enviados e as três etapas em ordem, com os horários
   do histórico, inclusive por acesso direto à URL.
3. Nas larguras de 320, 375, 768 e 1280 px, todos os dados da lista são acessíveis, sem
   rolagem horizontal.
4. Cada regra do formulário mostra o erro no campo e impede o envio. Erros de campo da API
   aparecem no campo correspondente.
5. Cliques repetidos em enviar geram um único POST, e uma falha não gera novo envio nem apaga
   os valores.
6. Carregamento, lista vazia, falha inicial, falha em atualização, pedido não encontrado e
   resposta fora do contrato têm os estados definidos.
7. Com a API parada, a tela mantém os dados e avisa; quando ela volta, se atualiza sem
   recarregar.
8. Os intervalos seguem a tabela, e o detalhe de um pedido finalizado deixa de consultar.
9. Mudanças de status são destacadas e anunciadas uma vez; a primeira carga, não.
10. Datas e valores seguem o formato definido em um navegador com outro fuso.
11. A API libera somente a origem configurada, também nas respostas de erro, e recusa
    iniciar com uma origem inválida.
12. O fluxo é possível só com o teclado, e a verificação automática de acessibilidade não
    encontra violações WCAG A ou AA na lista, no formulário e no detalhe.
13. A stack sobe de um clone limpo, e o CI executa o fluxo do critério 1.

## Decisões aprovadas

As recomendações abaixo foram aprovadas com a spec.

| # | Questão | Recomendação | Alternativa |
| --- | --- | --- | --- |
| 1 | Formulário | diálogo sobre a lista: o pedido criado aparece ali e muda de status à vista | página própria, com URL, mas longe da lista |
| 2 | Tabela no celular | a mesma tabela com duas colunas e os dados agrupados | cartões, que perdem a semântica de tabela, ou rolagem horizontal |
| 3 | Intervalo do polling | 2 s com pedidos em andamento e 10 s sem eles | intervalo fixo: mais simples, mas consulta a lista inteira sem necessidade |
| 4 | Origem liberada | uma só, por `WEB_ORIGIN` | lista de origens, sem uso hoje |
| 5 | Playwright | nesta fase e no CI, em desktop e celular, pois é a evidência do critério principal | verificar à mão agora e automatizar depois |
