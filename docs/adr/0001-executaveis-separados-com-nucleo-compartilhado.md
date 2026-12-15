# ADR 0001: Executáveis separados com um núcleo compartilhado

## Status

Aceito em 2026-12-14.

## Contexto

O desafio exige uma API, um worker que consome as mensagens de pedidos e
migrations automáticas do banco, tudo iniciado por um único comando de
orquestração (`docs/challenge.md`). O worker é um serviço separado da API:
ele leva os pedidos de Pendente a Processando e, após 5 segundos, a
Finalizado, e a API precisa enviar essas mudanças de status ao navegador.

O projeto de referência (OrderCore) usa um único projeto de aplicação e
escolhe, por configuração, o que cada processo executa. Uma versão anterior
das instruções deste repositório seguia esse modelo: um único projeto
`OrderFlow.Api`, iniciado nos modos `api`, `worker` ou `migrate` por
argumento, a partir de uma única imagem Docker.

As regras de pedido e as transições de status devem existir em um único
lugar, e a API e o worker não podem depender um do outro, nem em
compilação nem em execução, a não ser por RabbitMQ e PostgreSQL.

## Decisão

Construir executáveis separados que compartilham uma biblioteca de núcleo:

```text
backend/OrderFlow.slnx
backend/src/OrderFlow.Core       biblioteca: domínio, casos de uso,
                                 persistência, migrations, mensageria comum
backend/src/OrderFlow.Api        executável: REST, OpenAPI, SignalR, assistente de IA
backend/src/OrderFlow.Worker     executável: consumidor de pedidos e outbox relay
backend/src/OrderFlow.Migrator   executável: aplica as migrations e encerra
backend/tests/                   testes unitários, de integração e de arquitetura
```

- Api, Worker e Migrator referenciam o Core. O Core não referencia nenhum
  deles, e eles não se referenciam entre si. Testes de arquitetura garantem
  isso.
- O Core mantém a organização por módulos (`Modules/`, `Shared/`) e as
  camadas internas. Domain e Application não dependem de HTTP, EF Core ou
  RabbitMQ.
- Regras de pedido e transições de status existem somente no Core.
  Endpoints e consumidores apenas chamam os casos de uso do Core.
- Api e Worker se comunicam somente por RabbitMQ e banco. A Api também
  consome os eventos de mudança de status e notifica os navegadores via
  SignalR.
- A camada de apresentação (controllers, requests, responses, presenters e
  hub SignalR) fica na Api. O adapter do provedor de IA e sua configuração
  ficam na Api; as ferramentas analíticas, o caso de uso e a abstração do
  provedor ficam no Core.
- Cada executável tem seu `Program.cs`, sua configuração e só as variáveis
  de ambiente que usa. A chave de IA existe apenas na Api.
- Um Dockerfile multi-stage, com um target por executável, gera uma imagem
  para cada serviço. A stack Compose não muda: um comando sobe tudo.
- Health checks: a Api mantém `/health/live` e `/health/ready`; o Worker
  roda um host ASP.NET Core mínimo que expõe somente seus health checks em
  porta interna, não publicada.
- O hub SignalR e o consumidor de notificações são registrados por um
  arquivo de extensão do messaging-engineer; o `Program.cs` da Api apenas o
  chama.
- Responsáveis: os `Program.cs` da Api e do Migrator são do
  backend-engineer; o do Worker é do messaging-engineer. Mudanças no Core
  que afetem mais de um executável exigem coordenação.

## Alternativas

### 1. Projeto único com modos de execução (decisão anterior)

Um único projeto `OrderFlow.Api`, com o modo escolhido por argumento e uma
única imagem.

- Prós: um projeto e uma imagem para construir; nenhuma referência entre
  projetos; mais próximo do OrderCore.
- Contras: todo processo carrega todas as dependências e configurações (a
  imagem do worker inclui HTTP, SignalR e o caminho da chave de IA); a
  fronteira entre o código da API e o do worker depende só de disciplina e
  de regras de namespace; o `Program.cs` mistura três hosts e vira um
  arquivo que todos os agentes precisam alterar.

### 2. Um projeto por camada (Clean Architecture com assemblies separados)

`Domain`, `Application`, `Infrastructure`, mais os hosts `Api` e `Worker`.

- Prós: regras de camada garantidas pelo compilador.
- Contras: mais projetos do que o desafio precisa; as fronteiras de módulo
  atravessam todos os assemblies; mais cerimônia a cada funcionalidade.

### 3. Serviços separados com bancos próprios

Api e Worker como serviços independentes, cada um dono dos seus dados.

- Prós: o maior isolamento possível.
- Contras: o desafio tem um agregado e um banco; dividir os dados traria
  problemas de sincronização sem nenhum requisito que os justifique.

## Consequências

Positivas:

- O worker é um serviço separado no código, na imagem e na configuração, o
  que corresponde ao enunciado e torna natural
  `docker compose up --scale worker=2`.
- Cada imagem e processo contém só o que precisa; segredos como a chave de
  IA nunca chegam ao worker nem ao migrator.
- Referências de compilação e testes de arquitetura tornam as regras de
  dependência verificáveis.
- Cada `Program.cs` tem um único responsável, o que reduz a coordenação
  entre agentes.

Negativas:

- Quatro projetos e três targets de Dockerfile para construir e manter
  sincronizados.
- A configuração comum de host (OpenTelemetry, configuração, health checks)
  precisa ficar no Core ou ser repetida; o Core ganha código de
  infraestrutura de hospedagem que os executáveis registram.
- Mudanças nos casos de uso ou nos contratos de mensagem do Core podem
  afetar a Api e o Worker e exigem revisão coordenada.
- Os testes de integração precisam subir mais de um host para cobrir os
  cenários de mensageria de ponta a ponta.
