# ADR 0006: Ambiente de execução com Docker Compose

## Status

Aceito em 2026-12-15.

## Contexto

O desafio pede que API, worker, front-end, banco e administração do banco
subam de forma orquestrada, de preferência com um comando, com healthchecks e
migrations automáticas. Quem avalia deve precisar só do Docker.

O ADR 0001 define os executáveis e uma imagem para cada um. Falta definir como
eles dependem entre si ao iniciar, como são expostos e como se comprova que um
clone limpo funciona.

## Decisão

Uma única stack Compose, `orderflow`, em `compose.yaml`.

- **Ordem de início:** `migrate` espera o PostgreSQL aceitar conexões TCP; Api
  e Worker esperam `migrate` terminar com sucesso.
- **Broker:** Api e Worker não esperam o RabbitMQ. Iniciam sem ele e se
  conectam quando ele volta.
- **Front-end:** não espera a Api, para continuar acessível quando ela falha.
- **Saúde:** os healthchecks do Compose consultam as rotas HTTP de cada
  serviço por dentro do container. Sem o broker, a Api fica `Degraded` (200) e
  o Worker, `Unhealthy` (503), porque não tem trabalho sem mensagens.
- **Exposição:** as portas são publicadas só em `127.0.0.1`. A porta do Worker
  não é publicada.
- **URL pública da API:** é incorporada ao front-end durante o build, por
  `NEXT_PUBLIC_API_URL`.
- **Configuração:** vem do `.env`. Variável obrigatória ausente interrompe o
  Compose com uma mensagem clara.
- **CI:** além de build e testes, sobe a stack a partir do checkout e verifica
  as rotas.

## Alternativas

- **Api e Worker esperando o RabbitMQ saudável:** início mais previsível, mas
  uma falha do broker impediria a Api de iniciar, embora ela possa aceitar
  pedidos sem ele.
- **Migrations na inicialização da Api:** dispensaria um serviço, mas várias
  instâncias disputariam a mesma migration. Excluído pelas diretrizes do
  back-end.
- **Portas em todas as interfaces:** permitiria acesso de outras máquinas, mas
  exporia serviços com as senhas de exemplo, que são públicas.
- **URL da API lida em tempo de execução:** evitaria reconstruir a imagem ao
  mudar a URL, mas exigiria código extra sem necessidade em ambiente local.
- **CI que só constrói as imagens:** mais rápido, mas não detectaria erros de
  ordem de início, variáveis ou healthchecks.

## Consequências

- Um clone limpo com `.env` copiado do exemplo sobe com um comando, e o CI
  verifica isso em cada pull request e em cada push na `main`.
- Api e Worker precisam tratar a ausência do broker no próprio código.
- Mudar `NEXT_PUBLIC_API_URL` exige reconstruir a imagem do front-end.
- Acessar a stack de outra máquina exige alterar o `compose.yaml`.
- Usuário e senha do PostgreSQL e do RabbitMQ só valem na criação dos volumes;
  trocá-los depois exige ajustar o serviço ou recriar o volume.
- O CI fica mais lento, pois constrói e inicia todos os serviços.
