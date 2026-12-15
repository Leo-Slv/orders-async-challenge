# ADR 0001: Separate executables sharing a core library

- Status: Accepted
- Date: 2026-12-14

## Context

The challenge requires an API, a worker that consumes order messages and
automatic database migrations, all started by one orchestrated command
(`docs/challenge.md`). The worker must be a separate service from the API:
it moves orders from Pendente to Processando and, after 5 seconds, to
Finalizado, and the API must push those status changes to the browser.

The reference project (OrderCore) ships a single application project and
selects what each process runs through configuration. An earlier version of
this repository's instructions followed that model: one `OrderFlow.Api`
project started in `api`, `worker` or `migrate` mode by argument, from one
Docker image.

Order rules and status transitions must exist in exactly one place, and the
API and the worker must not depend on each other at compile time or at
runtime other than through RabbitMQ and PostgreSQL.

## Decision

Build separate executables that share one core library:

```text
backend/OrderFlow.slnx
backend/src/OrderFlow.Core       class library: domain, use cases,
                                 persistence, migrations, common messaging
backend/src/OrderFlow.Api        executable: REST, OpenAPI, SignalR, AI assistant
backend/src/OrderFlow.Worker     executable: order consumer and outbox relay
backend/src/OrderFlow.Migrator   executable: applies migrations and exits
backend/tests/                   unit, integration and architecture tests
```

- Api, Worker and Migrator reference Core. Core references none of them, and
  they do not reference each other. Architecture tests enforce this.
- Core keeps the modular organization (`Modules/`, `Shared/`) and the inner
  layers. Domain and Application do not depend on HTTP, EF Core or RabbitMQ.
- Order rules and status transitions exist only in Core. Endpoints and
  consumers only call Core use cases.
- Api and Worker communicate only through RabbitMQ and the database. The Api
  also consumes status-change events and notifies browsers through SignalR.
- Presentation (controllers, requests, responses, presenters, SignalR hub)
  lives in the Api. The AI provider adapter and its configuration live in
  the Api; the analytic tools, use case and provider abstraction live in
  Core.
- Each executable has its own `Program.cs`, configuration and only the
  environment variables it uses. The AI key exists only in the Api.
- One multi-stage Dockerfile with one target per executable produces one
  image per service. The Compose stack is unchanged: one command starts
  everything.
- Health checks: the Api keeps `/health/live` and `/health/ready`; the Worker
  runs a minimal ASP.NET Core host that exposes only its health checks on an
  internal, unpublished port.
- The SignalR hub and the status-notification consumer are registered by an
  extension file owned by messaging-engineer; the Api `Program.cs` only
  calls it.
- Ownership: the Api and Migrator `Program.cs` belong to backend-engineer;
  the Worker `Program.cs` belongs to messaging-engineer. Core changes that
  affect more than one executable require coordination.

## Alternatives considered

### 1. Single project with run modes (previous decision)

One `OrderFlow.Api` project, mode chosen by argument, one image.

- Pros: one project and one image to build; no cross-project references;
  closest to OrderCore.
- Cons: every process carries every dependency and configuration (the
  worker image includes HTTP, SignalR and the AI key path); boundaries
  between API and worker code depend on discipline and namespace rules
  only; `Program.cs` mixes three hosts and becomes a shared file every agent
  needs to touch.

### 2. One project per layer (Clean Architecture with separate assemblies)

`Domain`, `Application`, `Infrastructure`, plus `Api` and `Worker` hosts.

- Pros: layer rules enforced by the compiler.
- Cons: more projects than this challenge needs; module boundaries cut
  across every assembly; more ceremony for each feature.

### 3. Separate services with their own databases

Api and Worker as independent services owning their data.

- Pros: strongest isolation.
- Cons: the challenge has one aggregate and one database; splitting data
  would add synchronization problems without any requirement behind it.

## Consequences

Positive:

- The worker is a separate service in code, image and configuration, which
  matches the challenge wording and makes `docker compose up --scale
  worker=2` natural.
- Each image and process holds only what it needs; secrets such as the AI
  key never reach the worker or the migrator.
- Compile-time references plus architecture tests make the dependency rules
  verifiable.
- Each `Program.cs` has one owner, reducing coordination between agents.

Negative:

- Four projects and three Dockerfile targets to build and keep in sync.
- Common host setup (OpenTelemetry, configuration, health checks) must live
  in Core or be repeated; Core gains some hosting-related infrastructure
  code that executables register.
- Changes to Core use cases or message contracts can affect both the Api and
  the Worker and need coordinated review.
- Integration tests must start more than one host to cover end-to-end
  messaging scenarios.
