# Fitness Functions – Shelfwise

Architecture rules checked by tests. Main service: Catalog; consumer: Ordering.

## Static rules (inside a service)

| ID | Guard name | Scope (Layer / Namespace) | Verifiable rule (Technical predicate) | What AI / developer mistake does it stop? | Verification tool |
|---|---|---|---|---|---|
| FF-01 | Domain purity | `Shelfwise.Catalog.Domain` | No dependency on `Shelfwise.Catalog.Application`, `Shelfwise.Catalog.Infrastructure`, `Shelfwise.Catalog.Presentation`, `Microsoft.EntityFrameworkCore`, `Microsoft.AspNetCore`, `System.Net.Http`, `Confluent.Kafka`. No `PackageReference` in the csproj. | EF attributes (`[Table]`, `[Key]`) on `ProductBatch`, EF Core installed in Domain | NetArchTest.Rules |
| FF-02 | No public setters | All classes and records in `Shelfwise.Catalog.Domain` – aggregates, entities, Value Objects (`ProductBatch`, `StockReservation`); exceptions excluded | No property with a public setter (`init` allowed only in records). No public `List<T>` property; collections only as `IReadOnlyCollection<T>`. | `DeliveredQuantity { get; set; }` or a public reservations list – bypasses `Register` / `ReserveStock` and breaks: reservations ≤ delivered quantity, no reservation from an expired batch, written-off batch is final | Reflection (xUnit) |
| FF-03 | Application isolation | `Shelfwise.Catalog.Application` | No dependency on `Shelfwise.Catalog.Infrastructure`, `Shelfwise.Catalog.Presentation`, `Microsoft.EntityFrameworkCore`, `Microsoft.AspNetCore`. `*CommandHandler` / `*QueryHandler` are `internal sealed`. | Handler uses `CatalogDbContext` instead of `IBatchRepository`; controller depends on a concrete handler | NetArchTest.Rules |
| FF-04 | ACL boundary (Payments, Lab 3) | `Shelfwise.Payments.Infrastructure.Acl` | All types `internal`: `PaymentGatewayAcl`, `PaymentGatewayTranslator`, `PaymentGatewayAdapter`, `GatewayChargeRequestDto`, `GatewayChargeResponseDto`. `Shelfwise.Payments.Domain` and `Shelfwise.Payments.Application` do not depend on this namespace. `IPaymentGatewayPort` uses only `PaymentId`, `Money`, `PaymentConfirmation`. | Port returns `GatewayChargeResponseDto`; `result_code == 51` checked in `PaymentService` | NetArchTest.Rules |
| FF-05 | Service isolation | `src/Services/*` | `Shelfwise.Catalog.*` has no dependency on `Shelfwise.Ordering`, `Shelfwise.Pricing`, `Shelfwise.Payments`, `Shelfwise.Invoicing`, `Shelfwise.Customers` (same rule for every service); no cross-service `ProjectReference`. All `CatalogDbContext` entities in schema `catalog`; no shared tables; 0 foreign keys between schemas (`sys.foreign_keys`); no cross-schema joins. | `ProjectReference` from Ordering to `Shelfwise.Catalog.Domain`; FK `ordering.OrderLines.BatchId` → `catalog.ProductBatches.Id` | NetArchTest.Rules, SQL check, EF model check |

## Dynamic rules

| ID | Guard name | Condition / SLO | Where it runs |
|---|---|---|---|
| FF-06 | Contract compliance | 100% of `/api/v1/batches/*` requests and responses match `docs/contracts/openapi-catalog.yaml` (status codes, required fields, limits, `ProblemDetails` with `errorCode`) | CI integration tests (`WebApplicationFactory` + JSON Schema), Spectral; failure blocks the image |
| FF-07 | Reservation SLO | `POST /api/v1/batches/{batchId}/reservations`: p95 < 400 ms; 5xx < 0.5% (5-min window); same `Idempotency-Key` → `reservedQuantity` not increased again | k6 + integration test in CI; Prometheus alert in production |

## Guard placement

```mermaid
flowchart TB
    subgraph ORD["Ordering (consumer)"]
        ORD_INF["Infrastructure<br/>HttpCatalogClient"]
        ORD_DB[("schema ordering")]
    end

    CONTRACT{{"openapi-catalog.yaml · /api/v1/batches<br/>FF-06 · FF-07"}}

    subgraph CAT["Catalog (provider)"]
        CAT_PRES["Presentation<br/>BatchesController"]
        CAT_APP["Application<br/>handlers, IBatchRepository<br/>FF-03"]
        CAT_DOM["Domain<br/>ProductBatch, StockReservation<br/>FF-01 · FF-02"]
        CAT_INF["Infrastructure<br/>SqlBatchRepository, CatalogDbContext"]
        CAT_DB[("schema catalog")]
    end

    subgraph PAY["Payments"]
        PAY_ACL["Infrastructure.Acl<br/>PaymentGatewayAcl<br/>FF-04"]
        GW["Payment gateway"]
    end

    ORD_INF -->|"HTTP"| CONTRACT
    CONTRACT --> CAT_PRES
    CAT_PRES --> CAT_APP
    CAT_APP --> CAT_DOM
    CAT_INF --> CAT_APP
    CAT_INF --> CAT_DB
    PAY_ACL --> GW

    ORD_INF -.-x|"FF-05"| CAT_DOM
    ORD_DB -.-x|"FF-05"| CAT_DB
```

## CleanArchitectureGuardTests

| ID | Test method | Assembly anchor | Assert |
|---|---|---|---|
| FF-01 | `FF01_Domain_Should_Not_Depend_On_Other_Layers_Or_Frameworks` | `ProductBatch` | Catalog.Domain: `ShouldNot().HaveDependencyOnAny(FF-01 list)` |
| FF-01 | `FF01_Payments_Domain_Should_Not_Depend_On_Other_Layers_Or_Frameworks` | `Money` | Payments.Domain: no Application / Infrastructure / Presentation / EF Core / ASP.NET / `System.Net.Http` |
| FF-02 | `FF02_Domain_Types_Should_Not_Have_Public_Setters` | `ProductBatch` | no public setter (except `init` in records), no public `List<T>`; exceptions excluded |
| FF-02 | `FF02_Payments_Domain_Types_Should_Not_Have_Public_Setters` | `Money` | same rule for Payments.Domain |
| – | `Domain_Exceptions_Should_Inherit_DomainException_And_Be_Sealed` | `ProductBatch` | every non-abstract type in `Shelfwise.Catalog.Domain.Exceptions` inherits `DomainException` and is sealed |
| – | `Payments_Domain_Exceptions_Should_Inherit_DomainException_And_Be_Sealed` | `Money` | same for `Shelfwise.Payments.Domain.Exceptions`; at least one type must match |
| FF-03 | `FF03_Application_Should_Not_Depend_On_Infrastructure_Or_Presentation` | `IBatchRepository` | Catalog.Application: no FF-03 dependency |
| FF-03 | `FF03_Payments_Application_Should_Not_Depend_On_Infrastructure_Or_Presentation` | `IPaymentGatewayPort` | Payments.Application: no FF-03 dependency |
| FF-03 | `FF03_Handlers_Should_Be_Internal_Sealed` | `IBatchRepository` | types matching `(Command\|Query)Handler$` are not public and are sealed |
| FF-04 | `Infrastructure_Repositories_DbContext_And_Acl_Should_Not_Be_Public` | `Catalog...DependencyInjection` | types matching `(Repository\|DbContext)$` or in a `.Acl` namespace are not public; at least one type must match |
| FF-04 | `FF04_Payments_Acl_Types_Should_Not_Be_Public` | `Payments...DependencyInjection` | every type in `Shelfwise.Payments.Infrastructure.Acl` (incl. `ExternalContracts`) is not public; at least one type must match |
| FF-04 | `Foreign_Gateway_Dtos_Should_Not_Leak_Into_Domain_Or_Application` | `ProductBatch`, `IBatchRepository` | Catalog: no type named `*_DTO` or `Gateway*Dto`; no dependency on `Shelfwise.Payments.Infrastructure.Acl` |
| FF-04 | `FF04_Payments_Domain_And_Application_Should_Not_Contain_Gateway_Dtos_Or_Depend_On_Acl` | `Money`, `IPaymentGatewayPort` | Payments Domain + Application: no `*_DTO` / `Gateway*Dto` types; no dependency on `Shelfwise.Payments.Infrastructure.Acl` |
| FF-05 | `FF05_Catalog_Should_Not_Reference_Other_Services` | `ProductBatch`, `IBatchRepository`, `Catalog...DependencyInjection` | no dependency on other `Shelfwise.*` services |
| FF-05 | `FF05_Payments_Should_Not_Reference_Other_Services` | `Money`, `IPaymentGatewayPort`, `Payments...DependencyInjection` | no dependency on other `Shelfwise.*` services (Catalog, Ordering, Pricing, Invoicing, Customers) |

Failure message: rule ID + failing type names.

## Contract versioning

- Version in the path: `/api/v1/`.
- In v1 only compatible changes: new optional request field with a default, new response field, new endpoint.
- Rename / remove a field, change a type, add a required field → `/api/v2/` (expand–contract).
- Ordering reads only the fields it needs, ignores unknown fields, maps `status` with a default branch.
