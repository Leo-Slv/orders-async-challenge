# OrderFlow

Sistema de pedidos com processamento assíncrono: a API registra o pedido, um
worker o processa via RabbitMQ e a tela acompanha o status em tempo real.

> Em construção. As seções abaixo são preenchidas a cada fase.

## Como rodar

Pré-requisitos: Docker com Docker Compose.

```powershell
Copy-Item .env.example .env
docker compose up --build
```

| Serviço | Endereço |
| --- | --- |
| Front-end | a definir |
| API (Scalar) | a definir |
| RabbitMQ (painel) | a definir |
| pgAdmin | a definir |
| Jaeger | a definir |

## Arquitetura

_A preencher: diagrama do fluxo pedido -> outbox -> RabbitMQ -> worker ->
evento de status -> SignalR -> navegador._

## Decisões técnicas

_A preencher, com links para `docs/adr/`._

## Premissas

- "Tempo médio para aprovar" é medido de Pendente até Finalizado, pelo
  histórico de status, pois não existe status Aprovado.
- Datas gravadas em UTC; "hoje" e "este mês" calculados em
  `America/Sao_Paulo`.
- Sem chave de IA o sistema funciona; só o assistente fica desativado.

## Testes

_A preencher: como rodar testes do back-end, do front-end e o Playwright._

## Assistente de IA (opcional)

_A preencher: perguntas suportadas, ferramentas de consulta e como ativar._

## Estrutura do repositório

```text
backend/       solução .NET: núcleo OrderFlow.Core, executáveis Api,
               Worker e Migrator (src/) e testes (tests/)
web/           front-end Next.js e seus testes
docs/          enunciado, specs e ADRs
compose.yaml   orquestração do ambiente (a criar)
.env.example   variáveis de ambiente de exemplo
```
