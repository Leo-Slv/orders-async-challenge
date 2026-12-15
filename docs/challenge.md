
**Desafio Técnico**

Sistema de Gestão de Pedidos

# Objetivo do Desafio

Desenvolver um sistema simples de gestão de pedidos, onde será possível
criar, listar e visualizar pedidos. Sempre que um pedido for criado, o
sistema deve enviar uma mensagem para um serviço de mensageria,
simulando um processamento assíncrono. Um worker será responsável por
consumir as mensagens, processar o pedido e atualizar seu status.

# Tecnologias Obrigatórias

- **Backend:** .NET

- **Frontend:** React ou Next.js

- **Banco de Dados:** PostgreSQL

> **As demais escolhas técnicas ficam a critério do candidato:** forma
> de acesso a dados, serviço de mensageria, estilização do frontend,
> infraestrutura e provedor de IA. As escolhas devem ser justificadas no
> README.

# Requisitos do Sistema

##  1 Backend (API em .NET)

Criar uma API REST com os seguintes endpoints:

| **Método** | **Rota**     | **Descrição**               |
|------------|--------------|-----------------------------|
| POST       | /orders      | Cria um novo pedido         |
| GET        | /orders      | Lista todos os pedidos      |
| GET        | /orders/{id} | Obtém detalhes de um pedido |

**Regras de negócio**

- Cada pedido deve conter os atributos: id, cliente, produto, valor,
  status e data_criacao.

- Status possíveis: **Pendente**, **Processando** ou **Finalizado**.

- Ao criar um pedido, persistir os dados em banco de dados e publicar
  uma mensagem no serviço de mensageria.

- Criar um worker que consome as mensagens, atualiza o status para
  **Processando** e, após 5 segundos, altera para **Finalizado**.

**Regras adicionais**

- Sequência de status obrigatória: **Pendente → Processando →
  Finalizado**.

- O consumidor das mensagens deve ser idempotente.

- Incluir nas mensagens CorrelationId = OrderId e EventType =
  OrderCreated.

- Implementar health checks para API, banco de dados e mensageria.

##  2 Frontend (React ou Next.js)

Criar uma interface para:

- Listar pedidos em tabela responsiva.

- Criar novos pedidos via formulário.

- Visualizar detalhes do pedido.

- Exibir feedback visual para mudanças de status.

##  3 Infraestrutura

- Permitir subir todo o ambiente (API, worker, frontend, banco de dados
  e interface de administração do banco) de forma orquestrada,
  preferencialmente com um único comando.

- Manter variáveis sensíveis fora do código-fonte, configuradas via
  variáveis de ambiente.

- Configurar migrations automáticas do banco de dados.

- Implementar healthchecks na orquestração dos serviços.

##  4 Módulo Opcional – Pergunte sobre os Pedidos (IA/Analytics)

> **Este módulo é opcional, mas vale pontos extras.**

Permite que os usuários façam perguntas em linguagem natural sobre os
pedidos, usando um modelo de linguagem (LLM) de livre escolha.

A LLM deve interpretar a pergunta, consultar o banco e responder de
forma amigável, usando dados reais.

**Exemplos de perguntas**

- Quantos pedidos temos hoje?

- Qual o tempo médio para aprovar os pedidos?

- Quantos pedidos estão pendentes?

- Qual o valor total de pedidos finalizados este mês?

##  5 Diferenciais Técnicos (Bônus)

| **Diferencial**                                                                | **Pontos** |
|--------------------------------------------------------------------------------|------------|
| Outbox Pattern (mensageria transacional)                                       | +3         |
| Histórico de status do pedido                                                  | +3         |
| Atualização de status em tempo real no frontend, com fallback                  | +3         |
| Testes de integração com dependências reais, em ambiente isolado e descartável | +1         |
| Tracing ponta a ponta                                                          | +2         |
| Golden Tests                                                                   | +2         |
| Módulo IA/Analytics com LLM                                                    | +5         |

# Critérios de Avaliação

| **Critério**                | **Peso** |
|-----------------------------|----------|
| Qualidade do Código         | 30%      |
| Mensageria & Confiabilidade | 20%      |
| Funcionalidade              | 15%      |
| Documentação & DX           | 15%      |
| Frontend & UX               | 10%      |
| Testes Automatizados        | 10%      |
| **Total**                   | **100%** |

# Entrega

O candidato deve fornecer um repositório de código contendo:

- Código-fonte completo.

- README com instruções claras para rodar o projeto.

- Justificativa das tecnologias escolhidas (no README).

- Arquivo de exemplo com as variáveis de ambiente necessárias.

- Diagramas simples de arquitetura (diferencial).
