# REST and Error Catalog – Shelfwise
 
Main service: **Catalog** (aggregate `ProductBatch`, lifecycle from `stateDiagram-ProductBatch.md`). Cooperating service: **Ordering** (aggregate `Order`).
HTTP contract: `docs/contracts/openapi-catalog.yaml`. Resilience of the Ordering → Catalog call: `resilience-policies.md`.
 
## 1. REST endpoint catalog
 
Every state transition is a noun sub-resource of the batch or the order. There is no `PUT /batches/{id}` that overwrites the whole batch.
 
### Catalog – `ProductBatch` (Active → SoldOut / Expired → WrittenOff)
 
| Microservice | HTTP method and URI | CQRS command / query | Initial state → target state | Success code | Safe? | Idempotent? |
|---|---|---|---|---|---|---|
| Catalog | `POST /api/v1/batches` | `RegisterBatchCommand` | – → Active | 201 Created + `Location: /api/v1/batches/{batchId}` | No | Through `Idempotency-Key` |
| Catalog | `GET /api/v1/batches` | `ListBatchesQuery` | any (no change) | 200 OK | Yes | By definition |
| Catalog | `GET /api/v1/batches/{batchId}` | `GetBatchQuery` | any (no change) | 200 OK | Yes | By definition |
| Catalog | `POST /api/v1/batches/{batchId}/reservations` | `ReserveStockCommand` | Active → Active | 200 OK | No | Through `Idempotency-Key` |
| Catalog | `DELETE /api/v1/batches/{batchId}/reservations/{orderId}` | `ReleaseReservationCommand` | Active → Active, SoldOut → Active | 204 No Content | No | By definition (2nd call: 404 `batch.reservation_not_found`, state unchanged) |
| Catalog | `POST /api/v1/batches/{batchId}/closure` | `CloseBatchCommand` | Active → SoldOut | 200 OK | No | Through `Idempotency-Key` |
| Catalog | `POST /api/v1/batches/{batchId}/expiration` | `MarkBatchAsExpiredCommand` (daily timer) | Active → Expired | 200 OK | No | Through `Idempotency-Key` |
| Catalog | `POST /api/v1/batches/{batchId}/write-off` | `WriteOffBatchCommand` (body: `reason`) | Active / Expired → WrittenOff | 200 OK | No | Through `Idempotency-Key` |
| Catalog | `DELETE /api/v1/batches/{batchId}` | `DeleteBatchCommand` (batch registered by mistake) | Active without reservations → removed | 204 No Content | No | By definition |
 
### Ordering – `Order` (PendingReservation / Placed → Confirmed / Cancelled)
 
| Microservice | HTTP method and URI | CQRS command / query | Initial state → target state | Success code | Safe? | Idempotent? |
|---|---|---|---|---|---|---|
| Ordering | `POST /api/v1/orders` | `PlaceOrderCommand` | – → Placed (stock reserved) | 201 Created + `Location` | No | Through `Idempotency-Key` |
| Ordering | `POST /api/v1/orders` (Catalog down, Store & Forward) | `PlaceOrderCommand` | – → PendingReservation | 202 Accepted + `Location` | No | Through `Idempotency-Key` |
| Ordering | `GET /api/v1/orders/{orderId}` | `GetOrderQuery` | any (no change) | 200 OK | Yes | By definition |
| Ordering | `POST /api/v1/orders/{orderId}/cancellation` | `CancelOrderCommand` (body: `reason`) | PendingReservation / Placed → Cancelled | 200 OK | No | Through `Idempotency-Key` |
 
Order confirmation (Placed → Confirmed) has no endpoint: it is started by the policy *Whenever payment succeeds, confirm the order*.
 
Error codes for every endpoint are in section 3.
 
### Collection query: `GET /api/v1/batches`
 
- **Paging:** keyset (cursor). Batches are listed by expiry date (FEFO) and new batches are registered all the time, so with offset paging items would move between pages and deep pages would be slow. The cursor is the last `(expiryDate, batchId)` of the page, encoded as an opaque string.
- **Filters:** `productId`, `status` (`Active`, `SoldOut`, `Expired`, `WrittenOff`), `expiresBefore` (date).
- **Sort:** `sort=expiryDate` (default) or `sort=-expiryDate`; `batchId` is always the tie-breaker.
- **Page size:** `pageSize` default 20, `maxPageSize` = 100 (bigger value or broken cursor → 400 `validation.contract_violation`).
- **Cursor:** base64url of `expiryDate|batchId` of the last item on the page.
 
```http
GET /api/v1/batches?productId=11111111-1111-1111-1111-111111111111&status=Active&pageSize=2
```
 
```json
{
  "items": [
    { "batchId": "5bf1405b-5ab3-4aa1-ae90-25dd58ab4964", "productId": "11111111-1111-1111-1111-111111111111", "expiryDate": "2026-12-10", "status": "Active", "deliveredQuantity": 50, "reservedQuantity": 4, "availableQuantity": 46, "reservations": [] },
    { "batchId": "9d0c2e7a-3b41-4f8e-a2c6-7e5b1d9f0a33", "productId": "11111111-1111-1111-1111-111111111111", "expiryDate": "2026-12-31", "status": "Active", "deliveredQuantity": 30, "reservedQuantity": 0, "availableQuantity": 30, "reservations": [] }
  ],
  "pageSize": 2,
  "hasNextPage": true,
  "nextCursor": "MjAyNi0xMi0zMXw5ZDBjMmU3YS0zYjQxLTRmOGUtYTJjNi03ZTViMWQ5ZjBhMzM"
}
```
 
Catalog v1 has no consumer yet (Ordering is still a scaffold), so the list response changes from a plain array to this envelope before the first release. After a release this would be a breaking change and would go to `/api/v2`.
 
### REST vs gRPC vs GraphQL
 
- **REST** stays for everything above: Polly, API Gateway and monitoring work on HTTP codes, and contracts are in OpenAPI.
- **gRPC** would make sense between Pricing and Catalog: every night Pricing reads stock and expiry dates of all active batches to assess sell-out risk. A server-streaming call is cheaper than paging through thousands of JSON items.
- **GraphQL** would make sense only as a BFF for the shop front end: one product card needs data from Catalog (batches, expiry date), Pricing (current price) and stock. We do not need it now, because there is no front end in the project.
 
## 2. Idempotency-Key on the server
 
Critical operation: **`POST /api/v1/batches/{batchId}/reservations`** (`ReserveStockCommand`). It is called by Ordering with Retry (`resilience-policies.md`). Without the key, a lost `200 OK` and a retry would reserve the same items twice, and the batch would show less stock than it really has.
 
### Sequence diagram
 
```mermaid
sequenceDiagram
    participant O as Ordering (HttpCatalogClient)
    participant F as IdempotencyFilter (Catalog.Presentation)
    participant DB as catalog DB (IdempotentRequests + ProductBatches)
    participant H as ReserveStockCommandHandler
 
    O->>F: POST /api/v1/batches/{batchId}/reservations<br/>Idempotency-Key = K1, body { orderId, quantity: 4 }
    F->>F: SHA-256 of the body → HashA
    F->>DB: find record (K1, path)
 
    alt Path 1: no record (first call with K1)
        F->>DB: INSERT IdempotentRequest (K1, HashA, InProgress)
        F->>H: ReserveStockCommand
        H->>DB: one transaction (SaveChangesAsync):<br/>1. ProductBatch + new StockReservation<br/>2. UPDATE IdempotentRequest (Completed, 200, ResponseBodyJson)
        H-->>F: BatchDto
        F-->>O: 200 OK (BatchDto)
    else Path 2: record Completed and hash == HashA (retry after success)
        Note over F,H: handler is NOT called
        F-->>O: 200 OK (saved ResponseBodyJson)<br/>Idempotent-Replayed: true
    else Path 3: record InProgress (parallel request with K1)
        F-->>O: 409 Conflict, errorCode idempotency.request_in_progress<br/>Retry-After: 2
    else Path 4: record exists but hash != HashA (K1 with another quantity or order)
        F-->>O: 422 Unprocessable Entity, errorCode idempotency.payload_mismatch
    end
```
 
Notes:
- A business error (422 `batch.insufficient_stock`) is also saved as Completed, so a retry gets the same 422 and not a second attempt.
- On 5xx or an unexpected exception the InProgress record is deleted, so the retry can run the command again.
- An InProgress record older than 30 s is treated as left by a crashed instance and can be taken over.
 
### IdempotentRequests table
 
Table `catalog.IdempotentRequests` is mapped in `CatalogDbContext`, the same database and schema as `catalog.ProductBatches`. It is saved in the same `SaveChangesAsync` as the aggregate, so either both the reservation and the Completed record are saved, or neither is.
 
| Column | Type | Key / null | Meaning |
|---|---|---|---|
| `IdempotencyKey` | `uniqueidentifier` | PK (part 1) | Value of the `Idempotency-Key` header |
| `RequestPath` | `nvarchar(200)` | PK (part 2) | e.g. `/api/v1/batches/5bf1405b-.../reservations` |
| `RequestPayloadHash` | `char(64)` | not null | SHA-256 of the request body (hex) |
| `Status` | `nvarchar(20)` | not null | `InProgress` or `Completed` |
| `ResponseStatusCode` | `int` | null while InProgress | e.g. 200, 201, 422 |
| `ResponseBodyJson` | `nvarchar(max)` | null while InProgress | Saved response body |
| `CreatedAtUtc` | `datetime2` | not null | First call |
| `ExpiresAtUtc` | `datetime2` | not null, index | `CreatedAtUtc` + 24 h (TTL); a daily job deletes expired rows |
 
The PK `(IdempotencyKey, RequestPath)` also stops the race: if two requests with K1 come at the same moment, the second `INSERT` fails and that request gets Path 3.
 
### Client rule (for AGENTS.md)
 
> The `Idempotency-Key` is created once for the business operation, **before** the Polly pipeline, and is sent unchanged in every retry. Never call `Guid.NewGuid()` inside `HttpCatalogClient` or any method that the Retry loop calls, because each retry would then be a new request (Path 1) and the stock would be reserved again.
>
> In Ordering, the key for a reservation is created when the order line is created and is saved with it (`OrderLine.ReservationKey`). `PlaceOrderCommandHandler` passes it to `IBatchReservationPort.ReserveStockAsync(...)`. The Store & Forward job uses the same saved key for orders in `PendingReservation`, and it stops retrying after 12 h, which is less than the 24 h TTL on the Catalog side.
 
## 3. Error matrix (RFC 9457)
 
Every error is returned as `application/problem+json` by one global `DomainExceptionHandler : IExceptionHandler` in Presentation. Controllers and handlers have no `try-catch`.
 
- `type` = `https://shelfwise.local/errors/{errorCode}`
- `instance` = path of the request, e.g. `/api/v1/batches/5bf1405b-5ab3-4aa1-ae90-25dd58ab4964/reservations`
- `traceId` = `Activity.Current?.Id` (W3C trace context, the same id in Ordering and Catalog)
- `detail` = `DomainException.Message`; for 500 a fixed text, the stack trace goes only to the log
 
How the status is chosen:
- **400**: the request breaks the OpenAPI contract;
- **404**: the batch, reservation or order does not exist;
- **409**: the command is not allowed in the current status (final state, closure guard) or a request with the same key is still running;
- **422**: a rule from the invariant catalog in `stateDiagram-ProductBatch.md` is broken;
- **503**: a dependency failed and the call can be repeated;
- **500**: a bug.
 
### Catalog
 
| Exception (layer) | `errorCode` | Status | `title` | `detail` example | Caller may retry? |
|---|---|---|---|---|---|
| `InvalidQuantityException` (Domain) | `batch.invalid_quantity` | 400 | Invalid quantity | Quantity must be greater than zero, but was 0. | No |
| request does not match schema (Presentation) | `validation.contract_violation` | 400 | Input contract validation error | One or more request fields do not meet the constraints of the OpenAPI schema. (+ `errors`) | No |
| `BatchNotFoundException` (Domain) | `batch.not_found` | 404 | Batch not found | Batch with ID '5bf1405b-…' was not found. | No |
| `ReservationNotFoundException` (Domain, planned) | `batch.reservation_not_found` | 404 | Reservation not found | Order '66666666-…' has no reservation in batch '5bf1405b-…'. | No |
| `BatchHasAvailableStockException` (Domain, planned) | `batch.has_available_stock` | 409 | Batch has available stock | Batch '5bf1405b-…' still has 46 available items and cannot be closed. | No |
| `BatchWrittenOffException` (Domain, planned) | `batch.written_off` | 409 | Batch written off | Batch '5bf1405b-…' is written off and cannot be changed. | No |
| `IdempotencyFilter` (Presentation) | `idempotency.request_in_progress` | 409 + `Retry-After: 2` | Request in progress | A request with this Idempotency-Key is still being processed. | Yes, after `Retry-After`, same key |
| `InvalidExpiryDateException` (Domain) | `batch.invalid_expiry_date` | 422 | Invalid expiry date | Expiry date (2026-11-01) must be later than today (2026-11-04). | No |
| `InsufficientStockException` (Domain) | `batch.insufficient_stock` | 422 | Insufficient stock | Cannot reserve 4 items. Only 0 available in this batch. | No |
| `BatchExpiredException` (Domain) | `batch.expired` | 422 | Batch expired | Batch '5bf1405b-…' expired on 2026-11-07 and cannot be reserved. | No |
| `BatchHasReservationsException` (Domain) | `batch.has_reservations` | 422 | Batch has reservations | Batch '5bf1405b-…' cannot be deleted because it has 1 reservation(s). | No |
| `BatchNotYetExpiredException` (Domain, planned) | `batch.not_yet_expired` | 422 | Batch not yet expired | Batch '5bf1405b-…' expires on 2026-12-31 and cannot be marked as expired on 2026-11-04. | No |
| `InvalidWriteOffReasonException` (Domain, planned) | `batch.invalid_write_off_reason` | 422 | Invalid write-off reason | Reason Expired is allowed only for an expired batch. | No |
| `IdempotencyFilter` (Presentation) | `idempotency.payload_mismatch` | 422 | Idempotency key payload mismatch | This Idempotency-Key was already used with a different request body. | No |
| `SqlException` / timeout to the database (Infrastructure) | `catalog.unavailable` | 503 | Service unavailable | Catalog database is not available. Retry with the same Idempotency-Key. | Yes, same key |
| any other exception | `internal.unexpected_error` | 500 | Unexpected error | An unexpected error occurred. Use traceId to find it in the logs. | No |
 
`batch.invalid_quantity` stays 400 because the same rule is `minimum: 1` in the contract, so it is a contract error, not a state rule.
 
### Ordering and Payments (integration)
 
| Exception (layer) | `errorCode` | Status | `title` | Where it comes from | Caller may retry? |
|---|---|---|---|---|---|
| `OrderNotFoundException` (Ordering.Domain) | `order.not_found` | 404 | Order not found | no order with this id | No |
| `OrderAlreadyConfirmedException` (Ordering.Domain) | `order.already_confirmed` | 409 | Order already confirmed | cancellation of a confirmed order | No |
| `StockShortageException` (Ordering.Application) | `order.stock_shortage` | 422 | Stock shortage | `HttpCatalogClient` got 422 `batch.insufficient_stock` / `batch.expired`, or 404 `batch.not_found` for every FEFO batch | No |
| `PaymentDeclinedException` (Payments.Domain, ACL) | `payments.card_declined` | 422 | Payment declined | gateway `result_code` 51 / 54 (`context-map.md`) | No |
| `PaymentIntegrationException` (Payments.Infrastructure, ACL) | `payments.gateway_unavailable` | 503 | Payment gateway unavailable | gateway `result_code` 91, timeout | Yes, same key |
 
How `HttpCatalogClient` reads a Problem Details answer from Catalog:
- 422 `batch.insufficient_stock` / `batch.expired`: no retry; the error becomes `StockShortageException`, Ordering answers 422 `order.stock_shortage` with the same `traceId`;
- 409 `idempotency.request_in_progress`: Polly waits `Retry-After` and repeats with the same key;
- 422 `idempotency.payload_mismatch`: a bug in Ordering (the key was reused); logged, Ordering answers 500;
- 503 / timeout / open circuit: Retry, then Fallback 202 `PendingReservation` (`resilience-policies.md`), so the customer gets no error.
 