# ADR 0001: Database per service, schema as EF Core migrations

- **Status:** Accepted
- **Date:** 2026-12-06

## Context

Orbitcart has 12 services that are deployed and scaled independently. A shared database would couple every
release to every other service and let one bug corrupt another service's data.

## Decision

- Each service owns one SQL Server database (`<Service>Db`) and is the only writer and reader of it.
- Services exchange data through their APIs. Shared ids (`CustomerId`, `ProductId`, `OrderId`) are GUIDs with
  no cross-database foreign keys.
- The schema is code: EF Core entities + configuration, with one migration folder per service, reviewed in PRs.
- Migrations are applied by the service itself: `Database:MigrateOnStartup=true` locally, and
  `Database:MigrateOnly=true` (migrate, then exit) for a deployment-time migration job.
- Migrations are forward-only; breaking changes use expand → migrate → contract.

## Consequences

- Positive: independent deployments, small blast radius, each schema can evolve on its own.
- Negative: no cross-service joins or transactions. Reporting therefore keeps its own read model fed by
  order events, and checkout uses an orchestrated saga (ADR 0002).
- Data that must not change later (prices, names, addresses on orders) is copied as a snapshot.
