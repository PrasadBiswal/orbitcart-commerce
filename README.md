# Orbitcart Commerce

E-commerce platform built from 12 .NET 10 microservices, delivered with GitOps to AWS EKS.

## Services

| Service | Responsibility | Database | Port |
|---|---|---|---|
| identity-api | Sign-up, login, JWT + refresh tokens, lockout | IdentityDb | 8081 |
| customer-api | Customer profiles and addresses | CustomerDb | 8082 |
| catalog-api | Products and categories | CatalogDb | 8083 |
| pricing-api | Prices and time-limited discounts | PricingDb | 8084 |
| inventory-api | Stock levels, reservations, auto-expiry | InventoryDb | 8085 |
| cart-api | Shopping carts (live product + price checks) | CartDb | 8086 |
| order-api | Checkout orchestration and order status workflow | OrderDb | 8087 |
| payment-api | Payments and refunds (simulated gateway) | PaymentDb | 8088 |
| shipping-api | Shipments, tracking numbers, public tracking | ShippingDb | 8089 |
| notification-api | Email / SMS outbox with background dispatcher | NotificationDb | 8090 |
| review-api | Product reviews, ratings, moderation | ReviewDb | 8091 |
| reporting-api | Sales reports fed by order events | ReportingDb | 8092 |

Inside containers every service listens on **8080**; the ports above are for local runs.

## What every service has

- ASP.NET Core Minimal APIs on **.NET 10 LTS**, EF Core 10 on **SQL Server**, one database per service
- `/health/live`, `/health/ready` (checks the database), `/metrics` (Prometheus), `/swagger` (outside production)
- OpenTelemetry traces and metrics (OTLP export when `OTEL_EXPORTER_OTLP_ENDPOINT` is set), JSON logs
- JWT validation, role `admin` for back-office endpoints, RFC 9457 problem details for every error
- Request validation (400 with field errors), resilient HTTP clients (timeouts, circuit breaker, safe retries)

## Repository layout

```text
src/building-blocks/        shared plumbing: logging, health, errors, validation, data, auth, telemetry
src/services/<name>-api/    one service: Domain, Data (DbContext + Migrations), Contracts, Endpoints
tests/<name>-api.Tests/     unit + in-memory API tests per service (xUnit v3)
tests/testing-common/       test host, test JWTs, JSON helpers
tests/postman/              end-to-end collection + local environment (Newman)
database/                   ERDs, schema conventions, seed scripts
docs/adr/                   architecture decision records
```

## Build and test

```powershell
dotnet build Orbitcart.sln
dotnet test --solution Orbitcart.sln        # 101 tests, no database needed (EF InMemory)
```

## Run a service locally

Needs SQL Server on `localhost,1433`. The database password is never stored in files; set it once per terminal:

```powershell
$env:Database__Password = "<sa password>"
dotnet run --project src/services/catalog-api      # creates CatalogDb via migrations, opens /swagger
```

| Setting | Purpose |
|---|---|
| `ConnectionStrings__Default` | Server and database (defaults in `appsettings.Development.json`) |
| `Database__Password` | SQL password, injected from a secret |
| `Database__MigrateOnStartup` / `Database__MigrateOnly` | Apply migrations and keep running / apply and exit |
| `Jwt__SigningKey` | Shared HS256 key (32+ bytes). Development falls back to a local-only key |
| `Seed__AdminEmail`, `Seed__AdminPassword` | identity-api creates the first admin on start |
| `Services__<Name>` | Base URL of another service (cart → Catalog, Pricing; order → Cart, Inventory, Payment, Shipping, Notification, Reporting) |

Seed products, prices and stock with the scripts in [database/](database/README.md), then run the
end-to-end collection:

```powershell
newman run tests/postman/orbitcart.postman_collection.json -e tests/postman/local.postman_environment.json --env-var adminPassword=<secret>
```

## Schema changes

```powershell
dotnet tool restore
dotnet ef migrations add <Name> --project src/services/<name>-api/<name>-api.csproj --output-dir Data/Migrations
```

## Related repositories

- orbitcart-platform-pipelines – shared CI/CD
- orbitcart-terraform-modules – Terraform modules
- orbitcart-infra-live – Terragrunt environments
- orbitcart-gitops – ArgoCD desired state

## Status

✅ Phase 1 – Foundation · ✅ Phase 2 – Database design · ✅ Phase 3 – Services (code + tests) · 🚧 Phase 4 – Pipelines
