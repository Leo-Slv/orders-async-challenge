# ADR 0005: Assistente de IA com ferramentas fixas de consulta

## Status

Aceito em 2026-12-14.

## Contexto

O módulo opcional permite perguntas sobre os pedidos em linguagem natural. A
LLM deve interpretar a pergunta, consultar o banco e responder com dados
reais. O provedor é escolha do candidato. As perguntas são entradas não
confiáveis, e a aplicação precisa funcionar sem chave de IA.

## Decisão

O modelo só pode chamar uma lista fixa de ferramentas de consulta, somente
leitura; ele nunca produz SQL. As ferramentas cobrem os exemplos do desafio:

- Pedidos criados hoje.
- Tempo médio de aprovação, de Pendente até Finalizado, pelo histórico.
- Pedidos pendentes.
- Valor total dos pedidos finalizados no mês, pelo instante de finalização.

Regras:

- "Hoje" e "este mês" usam America/Sao_Paulo, convertidos em intervalos UTC.
- A aplicação, e não só o prompt, impõe as ferramentas permitidas, os
  argumentos tipados e validados e o acesso somente de leitura.
- As ferramentas usam os contratos de leitura de Orders, com agregações no
  PostgreSQL quando possível. Falha ou falta de dados não gera número inventado.
- Ferramentas, caso de uso e abstração do provedor ficam no Core. O adapter,
  sua configuração e o endpoint ficam na Api, a única que recebe a chave.
- Sem chave, a interface fica oculta e Orders funciona normalmente. A IA não
  afeta a readiness.

## Alternativas

- **SQL gerado pelo modelo:** responde a mais perguntas, mas executa saída não
  confiável no banco. Excluído pelas regras do projeto.
- **Chamar o provedor pelo navegador:** exporia a chave.

## Consequências

- Os resultados são previsíveis e testáveis: a saída das ferramentas pode ter
  golden tests; o texto da LLM não é usado como golden file.
- Perguntas fora das ferramentas disponíveis não são respondidas com dados;
  cada novo tipo de pergunta exige uma nova ferramenta.
- Trocar de provedor afeta apenas o adapter na Api.

Detalhes em aberto, a definir na spec:

- Provedor e modelo de LLM.
- Endpoint de perguntas e seu contrato.
- Como a Api informa ao front-end se a IA está disponível.
- Limite de tamanho da entrada, timeout do provedor e códigos de erro.
- Comportamento para perguntas que nenhuma ferramenta cobre.
