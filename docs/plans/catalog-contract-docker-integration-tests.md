# Lab 6 – Catalog: API 1:1 with the OpenAPI contract, Docker Compose, Testcontainers integration tests

## Context
Lab 5 left Catalog with CQRS handlers and five working endpoints, but the HTTP surface still differs from
`docs/contracts/openapi-catalog.yaml`: no `status` in `BatchDto`, list returns a plain array, errors are ad-hoc
`{code,message}` bodies built in the controller (`MapDomainException` + try/catch), no `Idempotency-Key`, enums are not
string-serialized. Lab 6 closes that gap (FF-06 contract compliance), packages the service in Docker (Dockerfile +
root `docker-compose.yml` with MSSQL, Redis, Kafka, Kafka UI, Catalog API) and proves the behaviour with integration tests
against **real** SQL Server and Redis containers (Testcontainers + `WebApplicationFactory`). No EF InMemory and no
mocks in the integration tests.

Scope = 5 endpoints: `registerBatch`, `listBatches`, `getBatch`, `deleteBatch`, `reserveStock`.
**Not implemented in this lab** (contract has them, we do not): `releaseReservation`
(`DELETE …/reservations/{orderId}`), `closeBatch` (`POST …/closure`), `markBatchAsExpired` (`POST …/expiration`),
`writeOffBatch` (`POST …/write-off`), the `batch.reservation_not_found` / `batch.written_off` /
`batch.has_available_stock` / `batch.not_yet_expired` / `batch.invalid_write_off_reason` codes, and the daily job that deletes expired
`IdempotentRequests` rows (expired rows are ignored and overwritten lazily instead).

## Open points (defaults chosen unless you object)
1. **Where idempotency lives.** Filter `IdempotencyFilter` in **Presentation** (as in the doc's sequence diagram); abstraction `IIdempotencyStore`
   in **Application/Abstractions** (public interface + small records); `SqlIdempotencyStore` + `IdempotentRequest` entity + configuration `internal sealed`
   in **Infrastructure**. Why: Presentation must not see EF types (Infrastructure types are internal, FF-04), Application stays EF-free (FF-03), architecture tests stay green.
2. **One transaction.** The store exposes `BeginTransactionAsync()` (returns `IIdempotencyTransaction : IAsyncDisposable` with `CommitAsync`).
   Flow: `TryAcquire` (INSERT InProgress, committed immediately so parallel callers see it) → begin transaction → handler (`SaveChangesAsync`) →
   `CompleteAsync` (UPDATE row to Completed, `SaveChangesAsync`) → commit. Handler and store share the scoped `CatalogDbContext`. For non-relational providers
   (`Database.IsRelational() == false`, i.e. InMemory) `BeginTransactionAsync` returns a no-op transaction. The doc says "same `SaveChangesAsync`"; with the repository saving on its own an explicit transaction gives the same all-or-nothing guarantee, as you specified.
3. **Payload hash.** SHA-256 (lower-case hex, 64 chars) of the **canonical JSON of the bound request object** (fixed property order, no whitespace,
   same `JsonSerializerOptions` always) – computed in the action filter after model binding, so no body buffering is needed and whitespace/property-order differences do not cause a false mismatch. `RequestPath` = `Request.Path` (includes `batchId` for reservations).
4. **Business errors are stored as Completed.** The filter turns a `DomainException` raised by the action into the same `application/problem+json` response that `DomainExceptionHandler` would write
   (shared `ApiProblemFactory`), stores status + body, then returns it (so there is still no try/catch in controllers). Replay of a 201 rebuilds `Location: /api/v1/batches/{batchId}` from the stored body (the table has no headers column); `traceId`/`instance` in a replayed error are those of the first call.
5. **Stale InProgress takeover.** The doc (section 2 notes) says an InProgress row older than 30 s is treated as crashed and can be taken over – implemented (cheap, same table). TTL 24 h: a row with `ExpiresAtUtc < now` is treated as absent.
6. **`IClock` gets `UtcNow`** (`DateTime`) for `CreatedAtUtc`/`ExpiresAtUtc`/30 s check. Existing Moq setups only use `Today`, so unit tests stay unchanged.
7. **Status is derived, not stored**: `Expired` if `today > ExpiryDate` (via `IClock`), else `SoldOut` if `AvailableQuantity == 0`, else `Active`. `WrittenOff` exists in the enum but is **not reachable** until write-off is implemented. The `status` list filter is translated to SQL with the same rules (`WrittenOff` → empty page).
8. **`quantity` minimum 1 in DataAnnotations** (contract) means `quantity: 0` is now rejected at the edge as 400 `validation.contract_violation` before the domain runs; `InvalidQuantityException` (`batch.invalid_quantity`, still 400) stays mapped and covered by domain/handler tests but is no longer reachable through the HTTP edge for 0/negative.
9. **Empty-Guid `ArgumentException`** (domain guards on `productId`/`orderId`) is replaced by a small `[NotEmptyGuid]` attribute on the request models → 400 `validation.contract_violation`. The controller no longer catches `ArgumentException`; any other `ArgumentException` becomes 500.
10. **Unmapped `DomainException`** (code without a row in the catalog) → 500 `internal.unexpected_error` and an error log, so gaps are visible rather than silently 422. DB `DbException` / `TimeoutException` → 503 `catalog.unavailable`.
11. **Renames to doc names:** `GetAllBatchesQuery`/handler → `ListBatchesQuery`/`ListBatchesQueryHandler` (its shape changes anyway; name from `rest-and-error-catalog.md` §1). `GetBatchByIdQuery` is left as is.
12. **`AddInfrastructure` stays `AddInfrastructure`**; migrations move out of `CatalogDataSeeder` into public `ApplyCatalogMigrationsAsync(this IServiceProvider)` (relational → `Migrate`, InMemory → `EnsureCreated`), called from `Program.cs` in every environment before the Development-only seeder. Tests call the same extension.
13. **Configuration.** `.gitignore` already contains `.env` (verified, no change). `appsettings.Development.json` keeps the devcontainer-style `ConnectionStrings:CatalogDb` (host `mssql`) and gets no Redis string (→ memory-cache fallback locally); Docker/Compose supplies SQL Server, Redis, Kafka via env vars. `Kafka__BootstrapServers` is set but unused (no Kafka client in this lab).
14. **Host ports in root compose:** API `5012:8080`, Kafka `9092`, Kafka UI `8085`. MSSQL and Redis are **not** published to the host (the devcontainer's own MSSQL already owns `1433`).
15. **Testcontainers in the devcontainer** (docker-in-docker): containers are reached via the daemon host; if the default host does not resolve we set `TESTCONTAINERS_HOST_OVERRIDE` – decided at Red, not in code.
16. **Package versions** (checked at restore time during Red; offline now): `Scalar.AspNetCore 2.*`, `Microsoft.Extensions.Caching.StackExchangeRedis 10.0.*`, `Microsoft.AspNetCore.Mvc.Testing 10.0.*`, `Testcontainers.MsSql 4.*`, `Testcontainers.Redis 4.*`; xunit 2.9.3 / Test.Sdk 17.14.1 / runner 3.1.4 / coverlet 6.0.4 as in the other test projects.
17. **Out of scope:** JSON-Schema/Spectral validation of the whole contract (FF-06 CI part), k6 (FF-07), `Idempotency-Key` for endpoints we do not implement, `application/problem+json` for Ordering, Kafka usage.

## Files

### CREATE/CHANGE – Docs & AI-steering
- CHANGE `AGENTS.md` and `.github/copilot-instructions.md` (kept identical): new rule "endpoints and DTOs must match `docs/contracts/openapi-*.yaml` 1:1"; integration tests use real containers (Testcontainers), no EF InMemory, no repository/handler mocks; command `dotnet test tests/Catalog/Shelfwise.Catalog.IntegrationTests` (needs Docker); note that full `dotnet test` now also needs Docker.
- CREATE `docs/plans/catalog-contract-docker-integration-tests.md` (this file)

### CHANGE – Catalog.Application
- `DTOs/BatchDto.cs` – add `BatchStatus Status`; new `public enum BatchStatus { Active, SoldOut, Expired, WrittenOff }`; `StockReservationDto` unchanged; new `BatchPageDto(IReadOnlyList<BatchDto> Items, int PageSize, bool HasNextPage, string? NextCursor)`
- `Features/Batches/BatchMapping.cs` – `ToDto(this ProductBatch, DateOnly today)` with status derivation; all handlers pass `_clock.Today`
- `Features/Batches/Queries/GetAllBatchesQuery*.cs` → `ListBatchesQuery(ProductId, Status, ExpiresBefore, Sort, PageSize, After) : IQuery<BatchPageDto>` + `ListBatchesQueryHandler` (clock injected; `After` is an already-decoded `(ExpiryDate, BatchId)` pair; fetches `pageSize + 1`; builds `nextCursor` from the last item via a public `BatchCursor` helper in Application)
- `Features/Batches/Queries/GetBatchByIdQueryHandler.cs`, `Commands/RegisterBatch…`, `Commands/ReserveStock…` handlers – use `ToDto(today)` (GetBatchById gets `IClock`)
- `Abstractions/IBatchRepository.cs` – replace `GetAllAsync(Guid?)` with `ListAsync(BatchListCriteria, DateOnly today, ct)` (`AsNoTracking`, keyset); `BatchListCriteria` record + `BatchSortOrder` enum
- `Features/Batches/BatchCursor.cs` – public static `Encode(DateOnly, Guid)` / `TryDecode(string, out …)` (base64url of `expiryDate|batchId`)
- `Abstractions/IClock.cs` – add `DateTime UtcNow`
- `Abstractions/IIdempotencyStore.cs` (+ `IdempotencyAcquireResult`, `IdempotencyOutcome { Acquired, Replay, InProgress, PayloadMismatch }`, `IIdempotencyTransaction`)
- `DependencyInjection.cs` – register `ListBatchesQueryHandler`

### Catalog.Domain
- No change. Cursor and page-size errors are contract violations (400), raised in Presentation model validation, not domain exceptions.

### CHANGE – Catalog.Infrastructure
- `Persistence/Idempotency/IdempotentRequest.cs` – internal sealed entity (columns per rest-and-error-catalog §2)
- `Persistence/Configurations/IdempotentRequestConfiguration.cs` – table `catalog.IdempotentRequests`, PK `(IdempotencyKey, RequestPath)`, `RequestPayloadHash` `char(64)`, `Status` `nvarchar(20)` string, `ResponseBodyJson` `nvarchar(max)`, index on `ExpiresAtUtc`
- `Persistence/CatalogDbContext.cs` – `DbSet<IdempotentRequest>`
- `Persistence/Idempotency/SqlIdempotencyStore.cs` – internal sealed `IIdempotencyStore` (acquire incl. PK-violation race → re-read, 24 h TTL, 30 s takeover, complete, release, transaction)
- `Persistence/Repositories/SqlBatchRepository.cs` – `ListAsync`: filters (productId, status → SQL predicates, expiresBefore), sort asc/desc with `batchId` tie-breaker, keyset predicate evaluated **in SQL** (Guid ordering on SQL Server differs from .NET, so never compare in memory), `AsNoTracking`, `Take(pageSize + 1)`
- `Persistence/Migrations/<ts>_AddIdempotentRequests.cs` (+ Designer, snapshot)
- `Persistence/Seeders/CatalogDataSeeder.cs` – drop the Migrate/EnsureCreated block (moved)
- `Time/SystemClock.cs` – `UtcNow`
- `DependencyInjection.cs` – `ApplyCatalogMigrationsAsync`, register `IIdempotencyStore`, Redis: `AddStackExchangeRedisCache` (`InstanceName = "shelfwise:catalog:"`) when `ConnectionStrings:Redis` is set, otherwise `AddDistributedMemoryCache()`
- `Shelfwise.Catalog.Infrastructure.csproj` – `Microsoft.Extensions.Caching.StackExchangeRedis 10.0.*`

### CREATE/CHANGE – Catalog.Presentation
- CREATE `ErrorHandling/ProblemDetailsCatalog.cs` – errorCode → (status, title) exactly from section 3 (`batch.*`, `validation.contract_violation`, `idempotency.*`, `catalog.unavailable`, `internal.unexpected_error`)
- CREATE `ErrorHandling/ApiProblemFactory.cs` – builds `ProblemDetails` (`type` = `https://shelfwise.local/errors/{errorCode}`, `title`, `status`, `detail`, `instance` = request path, `errorCode`, `traceId` = `Activity.Current?.Id`, optional `errors`); 500 uses the fixed text, no stack trace
- CREATE `ErrorHandling/DomainExceptionHandler.cs` – `IExceptionHandler` (DomainException, `DbException`/`TimeoutException` → 503, everything else → 500, logged)
- CREATE `Idempotency/IdempotentAttribute.cs` + `IdempotencyFilter.cs` – `IAsyncActionFilter` used via `[Idempotent]` on both POST actions (Paths 1–4, 5xx → release, 4xx → Completed)
- CREATE `Idempotency/CanonicalJson.cs` – canonical serialization + SHA-256 hex
- CREATE `Contracts/NotEmptyGuidAttribute.cs`; CHANGE `Contracts/BatchRequests.cs` – `[Required]` (nullable value types so "missing" is detectable), `[Range(1, int.MaxValue)]` for quantity, `[NotEmptyGuid]`, expiry date `DateOnly?` with `[Required]`, `[JsonUnmappedMemberHandling(Disallow)]` (= `additionalProperties: false`)
- CREATE `Contracts/ListBatchesQueryParameters.cs` – `[FromQuery]` model: `productId`, `status`, `expiresBefore`, `sort` (`expiryDate`/`-expiryDate`), `pageSize` (`[Range(1,100)]`, default 20), `cursor` (`[StringLength(200)]`); the query model decodes `cursor` with `BatchCursor.TryDecode` (base64url of `expiryDate|batchId`, defined in Application next to the handler); a broken cursor → ModelState error → 400
- CHANGE `Controllers/BatchesController.cs` – delete `MapDomainException` and all try/catch; `[ApiController]`; POST actions get `[Idempotent]` and `[FromHeader(Name = "Idempotency-Key"), Required] Guid? idempotencyKey`; GET list returns `BatchPageDto`; GET by id throws `BatchNotFoundException` when null; `ProducesResponseType` attributes per contract
- CHANGE `Program.cs` – `AddControllers().AddJsonOptions(JsonStringEnumConverter)`, `ConfigureApiBehaviorOptions(InvalidModelStateResponseFactory → 400 contract_violation + errors)`, `AddExceptionHandler<DomainExceptionHandler>()`, `AddProblemDetails`-free `UseExceptionHandler()`, `ApplyCatalogMigrationsAsync()` before the Development seeder, `MapOpenApi()` + `MapScalarApiReference()` (`/scalar/v1`) in Development only, `public partial class Program { }`
- CHANGE `Shelfwise.Catalog.Presentation.csproj` – `Scalar.AspNetCore`
- CHANGE `Shelfwise.Catalog.Presentation.http` – `Idempotency-Key: {{$guid}}`-style headers on both POSTs, replay request, payload-mismatch request, list with `pageSize`/`cursor`

### CREATE – Docker (repo root + Catalog)
- `.dockerignore` – `bin`, `obj`, `.git`, `.vs`, `.vscode`, `TestResults`, `docs`, `tests`, `*.md`
- `src/Services/Catalog/Dockerfile` – `sdk:10.0` build stage (copy the four Catalog `.csproj` first, `dotnet restore` of the Presentation project, copy sources, `dotnet publish -c Release --no-restore`), `aspnet:10.0` final, `EXPOSE 8080`, `USER $APP_UID`
- `docker-compose.yml` (root), network `shelfwise-internal-net`, named volumes:
  - `shelfwise-mssql` (`mssql/server:2022-latest`, `MSSQL_SA_PASSWORD` required via `${MSSQL_SA_PASSWORD:?…}`, healthcheck `sqlcmd … SELECT 1` trying `mssql-tools18` then `mssql-tools`)
  - `shelfwise-redis` (`redis:7-alpine`, `--appendonly yes`, healthcheck `redis-cli ping`)
  - `shelfwise-kafka` (`apache/kafka:3.9.0` KRaft; listeners INTERNAL `:29092`, PLAINTEXT_HOST `:9092`, CONTROLLER `:29093`; offsets/transaction replication factor 1; healthcheck `kafka-topics.sh --list`) + `shelfwise-kafka-ui` (`8085`)
  - `shelfwise-catalog-api` (build from the Dockerfile, `5012:8080`, `depends_on` mssql/redis/kafka `condition: service_healthy`, env `ASPNETCORE_ENVIRONMENT=Development`, `ConnectionStrings__CatalogDb`, `ConnectionStrings__Redis`, `Kafka__BootstrapServers=shelfwise-kafka:29092`, `Persistence__UseInMemoryDatabase=false`)
- `.env.example` – `MSSQL_SA_PASSWORD=<placeholder>`; `.gitignore` already ignores `.env`

### CREATE – Tests (`tests/Catalog/Shelfwise.Catalog.IntegrationTests`, added to `Shelfwise.slnx` under `/Tests/Catalog/`)
- `Shelfwise.Catalog.IntegrationTests.csproj` – refs Presentation only (tests use raw JSON, no Application types), packages above
- `Infrastructure/CatalogContainerFactory.cs` – `WebApplicationFactory<Program>, IAsyncLifetime`; starts MsSql 2022 and Redis 7 **in parallel** (`Task.WhenAll`), injects `ConnectionStrings:CatalogDb`/`ConnectionStrings:Redis` with `UseSetting`, `UseEnvironment("Testing")`, `Persistence:UseInMemoryDatabase=false`; Program applies the real migrations through `ApplyCatalogMigrationsAsync` at startup; disposes containers
- `Infrastructure/CatalogCollection.cs` – `[CollectionDefinition("Catalog")] : ICollectionFixture<CatalogContainerFactory>`
- `Api/BatchContractTests.cs` (T1, T2, T4, T5, T6), `Api/DistributedCacheTests.cs` (T3); small `Infrastructure/ApiClient.cs` helper for POST with `Idempotency-Key`

### CHANGE – existing tests
- `ReserveStock…`, `RegisterBatch…`, `GetBatchById…`, `GetAllBatches…` handler tests – adapt to `IClock.Today` in mapping / `ListBatchesQuery` (renamed tests keep the same assertions; add status-derivation cases `Active`/`SoldOut`/`Expired` to the Application tests). No assertion is weakened or removed.
- Architecture tests – no new rule needed; verify all green (new Infrastructure types internal, `IIdempotencyStore` public in Application without EF).

## Tests (integration, fresh `Guid.NewGuid()` per test, raw JSON via `JsonDocument`, no mocks, no InMemory)
- **T1** `RegisterAndGetBatch_ReturnsContractShapeAndStringStatus` – POST `/api/v1/batches` with `Idempotency-Key` → 201, `Location` = `/api/v1/batches/{id}`, raw JSON has exactly `batchId, productId, expiryDate, status, deliveredQuantity, reservedQuantity, availableQuantity, reservations`, `status` is JSON **string** `"Active"` (`JsonValueKind.String`); GET by id returns the same data from SQL Server.
- **T2** `RegisterBatch_SameIdempotencyKey_ReplaysAndRejectsChangedBody` – same POST twice → same `batchId`, second has `Idempotent-Replayed: true`, GET list `?productId=` contains one batch; same key + different body → 422, `Content-Type: application/problem+json`, `errorCode = idempotency.payload_mismatch`.
- **T3** `DistributedCache_SetAndGet_GoesThroughRedisContainer` – set/get via the app's `IDistributedCache`; the entry is then read directly with `StackExchange.Redis` against the container: `HGET "shelfwise:catalog:<key>" "data"` (the StackExchangeRedis cache stores entries as a Redis hash, so not `GET`) – proves Redis + `InstanceName`.
- **T4** `ReserveStock_RetryWithSameKey_DoesNotReserveTwice` – register batch (qty 10), reserve 4 twice with the same key → both 200, second replayed, `reservedQuantity == 4`, one reservation.
- **T5** `ReserveStock_WhenNotEnoughStock_Returns422ProblemDetails` – 422, `application/problem+json`, `errorCode = batch.insufficient_stock`, `traceId` present, `type` = `https://shelfwise.local/errors/batch.insufficient_stock`, `instance` = request path.
- **T6** `RegisterBatch_WithoutIdempotencyKey_Returns400ContractViolation` – POST without the header → 400, `application/problem+json`, `errorCode = validation.contract_violation`, `errors` names the header. (Approved addition.)
- Not included: list paging `nextCursor` round-trip, DELETE 204/422, 404 problem body.

## Execution order
1. **Step 1 RED** – contracts/DTOs/enum, request models, interfaces (`IIdempotencyStore`, `ListBatchesQuery`), skeletons (`DomainExceptionHandler`, `IdempotencyFilter` pass-through, store methods `NotImplementedException`), `ApplyCatalogMigrationsAsync`, EF entity + configuration + **migration**, `public partial class Program`, DI fallback `AddDistributedMemoryCache()` only, integration project + all six tests (T1–T6). `dotnet build` must succeed; integration tests must fail by assertion (e.g. T1 no `status`, T2 no replay header, T3 key missing in Redis, T4 `reservedQuantity == 8`, T5 body has `code` not `errorCode`) – not by Docker or compile errors. STOP and wait for "continue".
2. **Step 2 GREEN** – implement everything above, Docker files; `docker compose up --build -d`, `docker compose ps` (3 infra containers healthy, API running), `curl` `/scalar/v1` and one POST with an `Idempotency-Key`; full `dotnet build` + `dotnet test` with `Failed: 0`; rehearse the mutations, revert each; `docker compose down`.

## Live defense
| # | Mutation | Test that must fail | Why |
|---|---|---|---|
| 1 | Remove `JsonStringEnumConverter` from `AddJsonOptions` | **T1** (`status` is a JSON number `0`, not a string) | enums must serialize as contract strings |
| 2 | Comment out the payload-hash comparison in `IdempotencyFilter` (or the store's mismatch branch) | **T2** (changed body is replayed, no 422 `idempotency.payload_mismatch`) | Path 4 protection |
| 3 (bonus) | Skip saving the Completed record (`CompleteAsync` not called) | **T4** (retry gets 409 in-progress instead of replayed 200) and **T2** (second POST is not a replay) | Path 2 replay + transactional completion |

Talking points: tests run on real SQL Server and Redis, so the mutation is caught by behaviour on the wire (raw JSON), not by mocks; each mutation breaks exactly the contract rule it names.

## Verification
`dotnet build`; full `dotnet test` incl. `CleanArchitectureGuardTests` and the integration project, `Failed: 0` (Docker required); `docker compose up --build -d` → `docker compose ps` healthy; `curl http://localhost:5012/scalar/v1` → 200; one `POST /api/v1/batches` with `Idempotency-Key` → 201; `git status` shows nothing under `.devcontainer/` and no `.env`.
