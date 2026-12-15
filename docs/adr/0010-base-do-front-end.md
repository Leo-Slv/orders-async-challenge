# ADR 0010: base do front-end

## Status

Aceito em 2026-12-15.

## Contexto

O enunciado pede React ou Next.js e deixa o restante em aberto. As telas mostram dados que
mudam sozinhos em segundos, e o ADR 0004 prevê polling como fallback do SignalR, sem definir
o intervalo.

## Decisão

- **Consultas no navegador.** As páginas do Next.js definem rotas e estrutura; os dados são
  buscados por componentes no cliente, direto na API.
- **TanStack Query** para o estado remoto: cache, cancelamento, repetição e polling.
- **Polling** de 2 segundos quando há pedido não finalizado e de 10 segundos quando não há ou
  quando a primeira carga falhou. O detalhe de um pedido finalizado não é mais consultado.
- **Zod** valida os formulários e também as respostas da API. Uma resposta fora do contrato é
  tratada como erro.
- **React Hook Form** para o formulário.
- **shadcn/ui com Tailwind CSS** para a interface. O código dos componentes fica no
  repositório.
- **Playwright com axe** para o fluxo real no navegador e a verificação de acessibilidade, em
  desktop e celular.

## Alternativas

- **Buscar dados em Server Components:** a primeira tela viria pronta, mas o servidor
  precisaria de outra URL para a API, e o polling continuaria no navegador.
- **`fetch` com `useEffect`:** menos uma dependência, mas exigiria refazer cancelamento, cache
  e polling.
- **Intervalo fixo:** mais simples, mas consulta a lista inteira sem necessidade quando nada
  está mudando.
- **Biblioteca de componentes fechada:** menos código no repositório e menos controle sobre
  marcação e acessibilidade.

## Consequências

- Sem JavaScript, a página mostra só a estrutura.
- Cada ciclo consulta todos os pedidos, pois `GET /orders` não tem paginação.
- Com 2 segundos, o usuário pode ver uma mudança com esse atraso. O SignalR reduzirá isso, e
  o mesmo mecanismo será o fallback.
- Atualizações dos componentes do shadcn/ui são manuais.
