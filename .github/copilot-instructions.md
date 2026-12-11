# Shelfwise – Working Rules & Architecture

Backend for shops selling products with expiry dates (.NET 10, ASP.NET Core, EF Core, MSSQL, xUnit + Moq).
Currently, **Catalog** (`src/Services/Catalog`) is the main implemented service; **Payments** has Domain, Application and Infrastructure (ACL for the payment gateway); `Pricing`, `Ordering`, `Invoicing`, and `Customers` are still scaffolds.

## Specs & Contracts

Check the docs before introducing new types, exceptions, or endpoints so names stay aligned with the domain model:

- `docs/architecture/aggregates-and-invariants.md` – Value Objects (`Quantity`, `ExpiryDate`, `Money`, `DiscountRate`) and strongly typed IDs
- `docs/architecture/stateDiagram-ProductBatch.md` – `ProductBatch` lifecycle, invariants, domain exceptions, and Given–When–Then scenarios
- `docs/architecture/context-map.md` – Bounded Contexts and payment gateway ACL contract (ports, fields, error codes)
- `docs/architecture/rest-and-error-catalog.md` – REST endpoints, Idempotency-Key, RFC 9457 error codes
- `docs/architecture/resilience-policies.md` – Polly pipeline for Ordering → Catalog
- `docs/architecture/fitness-functions.md` – architectural rules (`FF-01`..`FF-07`; `FF-01`..`FF-05` enforced by `CleanArchitectureGuardTests`)
- `docs/contracts/openapi-catalog.yaml` – HTTP contract for the Catalog API

**Contract first:** endpoints, DTOs, status codes, headers and error bodies must match `docs/contracts/openapi-*.yaml` 1:1 (exact JSON names, required/nullable, enums as strings). Change the contract first, then the code.

## Local Dev & Commands

Run commands inside the dev container. MSSQL host is `mssql`; if you want to run without SQL Server, set `Persistence:UseInMemoryDatabase` to `true`.

- Build: `dotnet build`
- Run all tests: `dotnet test`
- Run architecture checks only: `dotnet test --filter "FullyQualifiedName~CleanArchitectureGuardTests"`
- Run Catalog integration tests (real SQL Server and Redis via Testcontainers, needs Docker): `dotnet test tests/Catalog/Shelfwise.Catalog.IntegrationTests`
- Start Catalog API with its infrastructure: `docker compose up --build -d` (copy `.env.example` to `.env` first; API on http://localhost:5012, Scalar UI on /scalar/v1)
- Start Catalog API: `dotnet run --project src/Services/Catalog/Shelfwise.Catalog.Presentation`
- Add EF migration: `dotnet ef migrations add <Name> --project src/Services/Catalog/Shelfwise.Catalog.Infrastructure --startup-project src/Services/Catalog/Shelfwise.Catalog.Presentation --output-dir Persistence/Migrations`

Don't consider a change finished until `dotnet build` and the full `dotnet test` suite (including `CleanArchitectureGuardTests` and the integration tests, which need Docker) pass with zero failures.

## How We Work (Plan → Red → Green)

Keep changes small and incremental instead of building entire modules in one go:

1. **Plan:** identify the files to touch and agree on interfaces, commands/queries, and domain exceptions first.
2. **Red:** add failing tests based on the Given–When–Then specs or ACL mapping table, and check that they fail.
3. **Green:** implement the minimal code to make them pass, then run the full test suite.

## Service Structure & Boundaries

Every service under `src/Services/<Context>/` follows these layers. **Catalog** has all four projects, **Payments** has Domain, Application, Infrastructure (ACL) and Presentation; the scaffolds get an Infrastructure project when they need persistence:

- **Domain** (`Shelfwise.<Context>.Domain`): aggregates, entities, Value Objects, and domain exceptions. Must stay completely dependency-free (no NuGet packages or project references).
- **Application** (`Shelfwise.<Context>.Application`): commands, queries, handlers, DTOs, repository interfaces, `IClock` (`Abstractions/`), and external ports (`Ports/`). References only Domain.
- **Infrastructure** (`Shelfwise.<Context>.Infrastructure`): `DbContext`, EF configurations, `Sql*Repository`, migrations, seeders, and `Acl/`. References Application. Keep implementations `internal sealed`; expose only `DependencyInjection` and interfaces needed by `Program.cs`.
- **Presentation** (`Shelfwise.<Context>.Presentation`): controllers, HTTP request models, `Program.cs`. References Application and Infrastructure.

Services must never reference each other's projects, share DB schemas, or join tables across schemas. Each `DbContext` owns its own schema (`catalog`, `ordering`, etc.), and cross-service communication happens strictly via the HTTP contracts in `docs/contracts/`.

## Implementation Conventions

### CQRS & Handlers
- Write side: load aggregates with EF tracking (`GetByIdAsync` + `Include`), mutate state through domain methods, and persist via `SaveChangesAsync`.
- Read side: query with `.AsNoTracking()` and project directly to `*Dto` records—never return domain entities from queries.
- Keep `*CommandHandler` and `*QueryHandler` `internal sealed`, implementing `ICommandHandler<,>` / `IQueryHandler<,>`. Controllers inject only those interfaces.

### Domain Layer
- Avoid public setters; use `private set` or get-only properties (`init` is fine on records).
- Back collections with a private `List<T>` and expose them as `IReadOnlyCollection<T>`.
- Add a `private` parameterless constructor on aggregates/entities for EF Core, and instantiate aggregates via factory methods (e.g., `ProductBatch.Register`).
- Keep Domain free of EF Core, ASP.NET, HTTP types, and data annotations (`[Key]`, `[Table]`, `[Column]`).
- On invariant violations, throw a `sealed` subclass of `DomainException` with an error code like `batch.insufficient_stock`. HTTP status mapping belongs solely in Presentation (`MapDomainException`).

### Payments ACL
- `IPaymentGatewayPort` lives in `Shelfwise.Payments.Application/Ports` and speaks only internal domain types (`PaymentId`, `Money`, `PaymentConfirmation`).
- External gateway DTOs (`GatewayChargeRequestDto`, `GatewayChargeResponseDto`), raw field names, and provider result codes stay `internal` inside `Shelfwise.Payments.Infrastructure/Acl`.
- Split the ACL into three classes: `PaymentGatewayTranslator` (pure mapping using `CultureInfo.InvariantCulture`, no I/O), `PaymentGatewayAdapter` (HTTP/transport), and `PaymentGatewayAcl` (port implementation).

## Testing

- Use xUnit with `Method_WhenCondition_ExpectedResult` naming.
- Test Domain logic and ACL translators with real objects—use Moq only for repositories and external ports in Application tests.
- Integration tests use real containers (Testcontainers + `WebApplicationFactory`): no EF InMemory, no repository or handler mocks. Assert the wire format (raw JSON, status codes, headers).
- When testing failures, verify the exact exception type, its `Code`, and that aggregate state remained untouched. Avoid tests that merely assert mock setups.
- Do not rely on `DateTime.Now` or `DateTime.UtcNow`; use a fixed date in tests (e.g., `Today = new DateOnly(2026, 11, 4)`).