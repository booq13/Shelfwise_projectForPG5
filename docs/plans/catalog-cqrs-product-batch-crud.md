# Lab 5 Stage 3 – CQRS for Catalog (ProductBatch)

## Context
`BatchService`/`IBatchService` is a single fat application service. Stage 3 replaces it with CQRS
commands/queries + `internal sealed` handlers (AGENTS.md rules, FF-03), adds the
`batch.has_reservations` delete invariant (OpenAPI `deleteBatch` 422), a read-only repository path,
a `productId` list filter, and moves the API to `api/v1/batches`. No schema change, no migration.

## Files

### CREATE – Domain (`src/Services/Catalog/Shelfwise.Catalog.Domain`)
- `Exceptions/BatchHasReservationsException.cs` – sealed, code `batch.has_reservations`, `BatchId`, `ReservationCount`

### CHANGE – Domain
- `Aggregates/ProductBatch.cs` – add `EnsureCanBeDeleted()`

### CREATE – Application (`Shelfwise.Catalog.Application`)
- `Abstractions/Messaging/ICommand.cs`, `ICommandHandler.cs`, `IQuery.cs`, `IQueryHandler.cs`
- `Features/Batches/BatchMapping.cs` – internal static `ProductBatch -> BatchDto` (moved from BatchService.MapToDto, shared by handlers)
- `Features/Batches/Commands/`: `RegisterBatchCommand.cs`, `RegisterBatchCommandHandler.cs`, `ReserveStockCommand.cs`, `ReserveStockCommandHandler.cs`, `DeleteBatchCommand.cs`, `DeleteBatchCommandHandler.cs`
- `Features/Batches/Queries/`: `GetBatchByIdQuery.cs`, `GetBatchByIdQueryHandler.cs` (returns `BatchDto?`), `GetAllBatchesQuery.cs`, `GetAllBatchesQueryHandler.cs`
- `DependencyInjection.cs` – `AddApplication()` registers all 5 handlers as scoped (interfaces only)

### CHANGE – Application
- `Abstractions/IBatchRepository.cs` – add `GetByIdReadOnlyAsync`, `GetAllAsync(Guid? productId, ct)`; keep tracked `GetByIdAsync`
- `Shelfwise.Catalog.Application.csproj` – add `Microsoft.Extensions.DependencyInjection.Abstractions 10.0.*` and `<InternalsVisibleTo Include="Shelfwise.Catalog.Application.Tests" />`

### DELETE
- `Application/Services/BatchService.cs`, `Application/Services/IBatchService.cs`
- `tests/Catalog/Shelfwise.Catalog.Application.Tests/BatchServiceTests.cs` (10 tests migrated)

### CHANGE – Infrastructure
- `Persistence/Repositories/SqlBatchRepository.cs` – `GetByIdReadOnlyAsync` (AsNoTracking + Include), `GetAllAsync(productId)` (AsNoTracking + Include, optional filter, order by ExpiryDate)
- (no DI change; no migrations touched)

### CHANGE – Presentation
- `Controllers/BatchesController.cs` – route `api/v1/batches`; inject the 5 handler interfaces; same status codes (201/200/404/204/422/400); `MapDomainException` adds `BatchHasReservationsException` -> 422; GET list accepts `[FromQuery] Guid? productId`
- `Program.cs` – replace `AddScoped<IBatchService,...>` with `AddApplication()`; keep `AddInfrastructure(...)`; remove `Services` using
- `Shelfwise.Catalog.Presentation.http` – paths `/api/batches` -> `/api/v1/batches` (+ delete-with-reservations example, productId filter example)
- (Presentation csproj: verify it already references Application; add only if missing)

### CREATE/CHANGE – Tests
- CHANGE `tests/Catalog/Shelfwise.Catalog.Domain.Tests/ProductBatchTests.cs` – add `EnsureCanBeDeleted_WhenNoReservations_DoesNotThrow`, `EnsureCanBeDeleted_WhenBatchHasReservations_ThrowsBatchHasReservationsException` (asserts Code, BatchId, ReservationCount; real objects)
- CREATE in `tests/Catalog/Shelfwise.Catalog.Application.Tests/` (Moq only for `IBatchRepository`/`IClock`, fixed `Today = 2026-11-04`):
  - `RegisterBatchCommandHandlerTests.cs` (2 tests: valid -> saved + DTO; past expiry -> throws, never saves)
  - `ReserveStockCommandHandlerTests.cs` (4: success, not found, insufficient stock, expired via clock)
  - `DeleteBatchCommandHandlerTests.cs` (2 migrated + new `DeleteBatch_WhenBatchHasReservations_ThrowsAndNeverDeletes`)
  - `GetBatchByIdQueryHandlerTests.cs` (missing -> null; new: uses `GetByIdReadOnlyAsync`, never `GetByIdAsync`)
  - `GetAllBatchesQueryHandlerTests.cs` (returns all as DTOs; passes `ProductId` filter through)
- Architecture tests: no change expected (handlers internal sealed satisfies FF-03; exception sealed in Exceptions namespace; new NuGet is not forbidden). `Shelfwise.slnx` already has all test projects.

## Execution order (after approval)
2 Contracts (messaging interfaces, exception, `EnsureCanBeDeleted` stub throwing `NotImplementedException`, repo interface) -> 3 Red (tests; confirm compile-fail/fail) -> 4 Green -> 5 `dotnet build` + full `dotnet test`.

## Notes / open points (defaults chosen unless you object)
- `EnsureCanBeDeleted` stub in step 2 is added so Domain tests fail at runtime instead of compile; Application tests fail by compile error (handlers absent).
- Not in scope: `Idempotency-Key` header (409) and `application/problem+json` shape from the OpenAPI contract; controller keeps current `{code,message}` bodies as you specified "same status codes as now".
- `GetBatchByIdQueryHandler` returns `null` for missing (controller -> 404), preserving current behavior.
- Pre-existing uncommitted changes (slnx, fitness-functions.md, ArchitectureTests) are left untouched.

## Verification
`dotnet build`; `dotnet test` (all, incl. `CleanArchitectureGuardTests`) zero failures; optionally run API with `Persistence:UseInMemoryDatabase=true` and exercise the `.http` file.
