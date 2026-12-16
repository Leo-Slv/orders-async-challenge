# Design do OrderFlow

Referência visual para a fase 8. O visual atual do `web/` deve ser ignorado.
Os arquivos em `telas/` são HTML estático com estilos inline: servem para ler
os valores exatos (cores, espaçamentos, fontes). Não são código de produção.

## Telas

| Arquivo | Conteúdo |
|---|---|
| `00-guia-de-estilo.html` | Tokens e componentes (fonte da verdade do visual) |
| `01-wireframes.html` | Estrutura das telas, sem cor (versão clara, só esqueleto) |
| `02-login.html` | Login |
| `03-registro.html` | Registro (nome, e-mail, senha; sem confirmação por e-mail) |
| `04-pedidos-com-chat.html` | Lista de pedidos com chat de IA lateral |
| `05-chat-estados.html` | Estados do chat: inicial, consultando, resposta, erro |
| `06-modal-novo-pedido.html` | Modal Novo pedido: padrão, erros, enviando, falha |

## Cores

| Token | Valor | Uso |
|---|---|---|
| Página | `#111111` | fundo da página e do cabeçalho |
| Superfície | `#191919` | cartões, tabela, modal, campos |
| Painel | `#18181B` | painel lateral (chat) e faixa lateral do login |
| Seleção | `#27272A` | linha destacada da tabela, avatar |
| Elevado | `#232326` | cabeçalho da tabela, balão do assistente |
| Divisória | `#2B2926` | traços de 1px |
| Contorno | `#6F675E` | borda de campos e botões secundários |
| Texto | `#EEEEEE` | texto principal |
| Apoio | `#B4B4B4` | texto secundário |
| Destaque | `#FFE0C2` | ação principal, links, foco |
| Destaque (hover) | `#FFD0A3` | hover da ação principal e dos links |
| Sobre destaque | `#1A1512` | texto sobre o destaque |
| Café | `#695E54` | traço tracejado (bloco "Dados consultados") |
| Fundo do modal | `#0A0A0A` | escurecimento atrás do modal |

Status (fundo / texto): Pendente `#33290E` / `#FCD34D`; Processando
`#0F3138` / `#67E8F9`; Finalizado `#0E2F26` / `#34D399`; Erro `#3A1618` /
`#F87171`. O status sempre leva ícone e texto, nunca só cor.

## Tipografia

- Interface e títulos: Inter (400, 500, 600). Título 1: 32/40; título 2: 20/28;
  corpo: 15 ou 16/24; tabela: 14/20; legenda: 12/16.
- Números e códigos: JetBrains Mono (500 a 700): valores em R$, quantidades
  e códigos de pedido.

## Forma, traço e espaço

- Escala de espaçamento: 4, 8, 12, 16, 24, 32, 48.
- Raios: 8px (campos, botões, cartões, tabela), 12px (modais), pílula (status).
- Traço de 1px. Tracejado de 1px apenas em "Dados consultados".
- Sombra do modal: `0 24px 48px rgba(0,0,0,.6)`.
- Altura de botões e campos: 44px. Foco visível: contorno de 2px na cor de destaque.

## Decisões de comportamento

- O chat de IA é um painel lateral fixo na tela de pedidos e substitui o modal
  "Perguntar sobre os pedidos". Mantém os textos, os 4 exemplos e o bloco
  "Dados consultados".
- Sem chave de IA, o painel não aparece e a tabela ocupa toda a largura. Em
  telas estreitas, o painel vira uma gaveta aberta por um botão.
- O modal Novo pedido mantém o comportamento atual: foco preso, retorno do foco
  ao botão, valores preservados ao fechar após uma falha.

## Limites desta referência

- Dados de exemplo (clientes, produtos, valores) são ilustrativos.
- As mensagens de erro dos formulários são ilustrativas: valem as do projeto.
- A página de detalhe do pedido e a versão mobile não foram desenhadas.
