# Fase 8: design

Status: aprovada em 2026-12-16.
Plano: [design-implementation-plan.md](design-implementation-plan.md).
Referência visual: [docs/design](../../design/README.md).

> **Atualização da fase 9:** o login e o registro passaram a funcionar, e os pedidos exigem uma
> sessão. O que esta spec diz sobre as duas telas só mostrarem o visual foi substituído pela spec de
> [autenticação](../shared/auth.md).

## O que

1. Todo o `web/` passa a usar o visual do guia: tema escuro, cores, tipografia, raios e traço.
2. O assistente de IA deixa de ser um modal e vira um painel lateral na tela de pedidos.
3. O modal **Novo pedido** mantém o comportamento e recebe o novo visual.
4. Surgem as telas de login e de registro, com validação e estados de erro, sem autenticação.

## Por quê

- Front-end e UX valem 10% da avaliação, e o visual atual é o padrão dos componentes.
- Com o painel, é possível perguntar sem perder a lista de vista.
- As telas de acesso ficam prontas para uma fase futura de autenticação.

## O que não muda

- Regras de negócio, contratos HTTP, SignalR, polling e intervalos.
- Validação, mensagens e textos existentes, inclusive o formato de datas e horários. Os dados e as
  mensagens dos desenhos são ilustrativos.
- Nenhum arquivo fora de `web/` e da documentação é alterado.

## Qual referência vale

O guia de estilo (`00`) é a fonte da verdade. Onde uma tela diverge dele, vale o guia:

| Divergência | Vale |
| --- | --- |
| Botão de entrar com 48px nas telas de acesso | 44px |
| Painel do chat em `#191919` | `#18181B` |
| Tabela com largura mínima de 720px e rolagem | sem rolagem horizontal, como na [fase 4](../shared/orders-web.md) |
| Três exemplos, encurtados, na tela de pedidos | os quatro exemplos, com o texto atual |

O que o guia não define, como o título de 44px do login, segue a tela.

## Telas

### Rotas

| Rota | Tela |
| --- | --- |
| `/` | pedidos, com o painel do assistente |
| `/orders/{id}` | detalhe do pedido |
| `/login` | login |
| `/register` | registro |

O detalhe, a página não encontrada e os estados de carregamento, vazio e erro não foram
desenhados. Eles mantêm a estrutura e recebem as cores, a tipografia e os componentes do guia.

### Pedidos

- Cabeçalho com a marca e o link **Documentação da API**. O nome do usuário e o botão **Sair** do
  desenho não entram: sem autenticação, seriam dados falsos.
- Tabela com as seis colunas quando há espaço para elas. Sem espaço, inclusive por causa do
  painel, ela usa as duas colunas da fase 4. Nenhum dado some.
- Código e valor em JetBrains Mono.
- O pedido recém-criado fica destacado enquanto a confirmação está visível.
- A mudança de status continua com destaque breve. A cor de seleção quase não se distingue da
  tabela (contraste de 1,18:1), então a linha ganha também uma faixa na cor de destaque.
- O aviso de dados desatualizados usa as cores de Pendente, pois o guia não tem cor de alerta.

### Painel do assistente

| Largura da janela | Apresentação |
| --- | --- |
| 1280px ou mais | painel fixo à direita, sempre aberto, com rolagem própria |
| menos de 1280px | gaveta, aberta pelo botão **Perguntar sobre os pedidos**, ao lado de **Novo pedido** |

Abaixo de 1280px, o painel fixo deixaria pouco espaço para a tabela.

- Sem confirmação de que há chave de IA, não existem painel, botão nem atalho, e a tabela ocupa
  toda a largura.
- Estados:

| Estado | O que aparece |
| --- | --- |
| Inicial | aviso sobre a OpenAI e os quatro exemplos em lista |
| Consultando | a pergunta em um balão e "Consultando os pedidos…"; o campo fica somente leitura |
| Resposta | a pergunta, a resposta e, se houver, o bloco "Dados consultados"; o campo é limpo |
| Erro | a pergunta e a mensagem do erro; o texto continua no campo |
| Pergunta inválida | a mensagem junto do campo; nada é enviado |

- Depois da primeira pergunta, os exemplos passam para cima do campo. Um exemplo só preenche o
  campo: o envio é sempre do usuário, pois cada pergunta tem custo.
- O painel mostra só a última pergunta e sua resposta. Continua sem histórico nem memória.
- A gaveta abre pelo botão com clique, Enter ou Espaço, e o foco vai para o campo da pergunta.
  Enquanto está aberta, o foco não sai dela. Ela fecha com Esc, pelo botão **Fechar** ou com um
  clique fora, e o foco volta ao botão que a abriu.
- Fechar a gaveta cancela uma pergunta em andamento, como hoje. Uma resposta já recebida permanece
  ao reabrir.
- Mudar a largura da janela não perde a pergunta nem a resposta.
- O painel fixo não recebe o foco ao carregar. Um atalho visível só com o foco leva até ele, sem
  que seja preciso percorrer todos os pedidos pelo teclado.

### Modal Novo pedido

Mantém foco preso, retorno do foco, valores preservados após falha, bloqueio durante o envio e
mensagens. Muda só a aparência, nos quatro estados desenhados.

### Login e registro

- Duas colunas: apresentação à esquerda e formulário à direita. Abaixo de 1024px, ficam só a marca
  e o formulário, para que ele apareça sem rolagem.
- A marca leva aos pedidos, e cada tela tem link para a outra.
- A senha pode ser exibida e ocultada.

| Campo | Regra | Mensagem |
| --- | --- | --- |
| Nome (registro) | não vazio | O nome não pode ficar em branco. |
| E-mail | não vazio | O e-mail não pode ficar em branco. |
| E-mail | formato válido | Informe um e-mail válido, como voce@empresa.com. |
| Senha | não vazia; espaços contam | A senha não pode ficar em branco. |
| Senha (registro) | 8 caracteres ou mais | A senha deve ter pelo menos 8 caracteres. |

- Os erros aparecem junto dos campos, e o foco vai para o primeiro inválido.
- Com tudo válido, a tela mostra, no lugar da falha geral, que a função ainda não está disponível:
  "O login ainda não está disponível." ou "A criação de contas ainda não está disponível.". Ela
  nunca simula sucesso nem envio.
- Nada sai do navegador, nada é armazenado e a senha não aparece na URL, nem se o formulário for
  enviado antes de a página terminar de carregar.
- Essas telas não fazem requisições à API nem abrem a conexão de tempo real.
- Os pedidos continuam acessíveis sem login, e as duas telas avisam isso.

**Autorização de escopo:** o `CLAUDE.md` proíbe autenticação. As telas de login e registro entram
nesta fase apenas como visual, por autorização expressa do responsável pelo projeto em 2026-12-16.
O `CLAUDE.md` não muda agora: a proibição será removida na fase 9, que integrará a autenticação.

## Acessibilidade e responsividade

- Contraste WCAG AA. As combinações de texto do guia foram calculadas: a menor é 5,8:1. A borda
  dos campos tem pelo menos 3,1:1.
- Foco visível de 2px na cor de destaque, navegação completa por teclado e animações desligadas
  com `prefers-reduced-motion`.
- Sem rolagem horizontal da página a partir de 320px.
- Resposta, andamento e erros do assistente continuam anunciados a leitores de tela.

## Fora do escopo

- Autenticação: sessão, proteção de rotas, usuário no cabeçalho, sair, recuperar senha e erros que
  dependem do servidor, como credenciais inválidas e e-mail já cadastrado.
- Tema claro e alternância de tema.
- Histórico de conversa e respostas em streaming.
- Mudanças no back-end, nos contratos, no Compose ou nos Dockerfiles.

## Critérios de aceitação

1. Lista, detalhe, modal, painel, login e registro usam as cores, a tipografia, os raios e o traço
   do guia. Cada tela é comparada lado a lado com sua imagem, em 1440px.
2. Com a IA disponível, o painel fica fixo em 1280px ou mais e vira gaveta abaixo disso. Sem ela,
   nada do assistente aparece, e a tabela ocupa toda a largura.
3. Os cinco estados do painel funcionam. Uma pergunta gera um único envio, e uma falha preserva o
   texto.
4. A gaveta abre, prende o foco e fecha só com o teclado. Fechá-la cancela a pergunta em
   andamento e devolve o foco ao botão. Cruzar 1280px mantém a pergunta e a resposta.
5. O modal Novo pedido mantém todos os comportamentos da fase 4.
6. Cada regra de login e registro mostra seu erro no campo. Com dados válidos, aparece o aviso de
   indisponibilidade, sem requisição à API e sem dados na URL.
7. Em 320, 375, 768, 1280 e 1440px, com e sem painel, não há rolagem horizontal nem dado
   inacessível.
8. A verificação automática não encontra violações WCAG A ou AA em nenhuma tela nem estado do
   painel, e os fluxos funcionam só com o teclado.
9. As fontes são servidas pela própria aplicação, sem requisição a terceiros.
10. Testes, lint, typecheck, formatação e build do front passam, assim como o Playwright contra a
    stack. Nada muda em `backend/`.

## Decisões aprovadas

As recomendações abaixo foram aprovadas com a spec; a primeira, com a ressalva de não alterar o
`CLAUDE.md` nesta fase.

| # | Questão | Recomendação | Alternativa |
| --- | --- | --- | --- |
| 1 | Escopo do `CLAUDE.md`, que hoje proíbe autenticação | registrar a exceção nesta spec e no plano; o `CLAUDE.md` só muda na fase 9 | alterar o `CLAUDE.md` já nesta fase |
| 2 | Acesso a `/login` e `/register` | só pelo endereço, com menção no README: ninguém cai por acaso em uma tela que ainda não funciona | link **Entrar** no cabeçalho |
| 3 | Usuário e **Sair** no cabeçalho | omitir até existir sessão | exibir dados fictícios, como no desenho |
| 4 | Conversa | só a última pergunta, como hoje e nos estados desenhados | acumular na tela as perguntas da visita; cada uma continuaria independente para o modelo |
| 5 | Largura do painel fixo | a partir de 1280px | a partir de 1024px, com a tabela em duas colunas |
