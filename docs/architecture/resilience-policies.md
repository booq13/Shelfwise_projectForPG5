# Resilience Policies – Shelfwise
 
Main synchronous call: **Shelfwise.Ordering → Shelfwise.Catalog**, `POST /api/v1/batches/{batchId}/reservations` (contract: `docs/contracts/openapi-catalog.yaml`, SLO: FF-07 in `docs/architecture/fitness-functions.md`).
 
- Outgoing port: `IBatchReservationPort` (`Shelfwise.Ordering.Application/Ports`), adapter `HttpCatalogClient` (`Shelfwise.Ordering.Infrastructure`).
- Error codes come from `docs/architecture/rest-and-error-catalog.md` and the Catalog contract.
 
## Parameters
 
| Layer | Value |
|---|---|
| 5. AttemptTimeout | 1.0 s (internal call in the same cluster; FF-07 p95 < 400 ms) |
| 4. Circuit Breaker | FailureRatio 50% in 30 s, MinimumThroughput 10, BreakDuration 15 s |
| 4. Bulkhead | 30 parallel / 15 queued |
| 3. Retry | MaxRetryAttempts 2, Exponential, BaseDelay 0.5 s, UseJitter = true |
| 3. ShouldHandle – retry | 502, 503, 504, 408, 429, timeout, network error; 409 `idempotency.request_in_progress` after `Retry-After` |
| 3. ShouldHandle – no retry | 400 `batch.invalid_quantity`, 404 `batch.not_found`, 422 `idempotency.payload_mismatch`, 422 `batch.insufficient_stock`, 422 `batch.expired` |
| 2. TotalRequestTimeout | 5.0 s |
| 1. Fallback | Store & Forward: order saved as `PendingReservation`, HTTP 202 |
 
**Budget check:** 3 tries × 1.0 s = 3.0 s; backoff 0.5 s + 1.0 s = 1.5 s; total 4.5 s → TotalRequestTimeout = **5.0 s** (5.0 s > 4.5 s).
 
**Why Store & Forward:** payment is charged only after stock is reserved (*Stock reserved → Charge payment*), so a delayed reservation costs the customer nothing. A background job retries the reservation; if stock is gone, the existing *Stock shortage detected → Order cancelled* path applies. Payments use Controlled Fail Fast (503) instead, because a card charge cannot be deferred or faked.
 
## Diagram 1 – 5-layer pipeline
 
```mermaid
flowchart LR
    H["PlaceOrderCommandHandler<br/>Shelfwise.Ordering.Application<br/>Idempotency-Key = K1<br/>created before the port call"]
 
    subgraph P["HttpCatalogClient : IBatchReservationPort"]
        L1["1. Fallback<br/>BrokenCircuit / timeout / last 5xx<br/>→ PendingReservation, HTTP 202"]
        L2["2. TotalRequestTimeout<br/>5.0 s<br/>(5.0 s > 3 × 1.0 s + 1.5 s)"]
        L3["3. Retry + Jitter<br/>2 retries, Exponential, Base 0.5 s<br/>retry: 502, 503, 504, 408, 429, timeout<br/>409 only idempotency.request_in_progress<br/>no retry: 400, 404, 422<br/>same Idempotency-Key = K1"]
        L4["4. Circuit Breaker + Bulkhead<br/>50% in 30 s, Min 10, Break 15 s<br/>Bulkhead 30 / 15"]
        L5["5. AttemptTimeout<br/>1.0 s per try"]
    end
 
    C["Shelfwise.Catalog<br/>POST /api/v1/batches/{batchId}/reservations<br/>Idempotency-Key: K1"]
 
    H --> L1 --> L2 --> L3 --> L4 --> L5 --> C
```
 
## Diagram 2 – Catalog stops answering
 
```mermaid
sequenceDiagram
    participant U as Customer
    participant O as Ordering (handler + Fallback)
    participant R as Layer 3: Retry
    participant CB as Layer 4: Circuit Breaker
    participant C as Catalog
 
    Note over O,C: CLOSED – Catalog starts returning 503 / timing out after 1.0 s
    U->>O: Place order A
    O->>R: ReserveStockAsync(batch, order A, 4, K1)
    R->>CB: try 1
    CB->>C: POST /api/v1/batches/{id}/reservations (K1)
    C-->>CB: 503
    R->>CB: try 2 after backoff + jitter
    CB->>C: POST /api/v1/batches/{id}/reservations (K1)
    C-->>CB: timeout 1.0 s
    Note over CB: ≥ 50% failures with ≥ 10 calls in 30 s → OPEN for 15 s
    R->>CB: try 3
    CB-->>R: BrokenCircuitException (0 ms)
    Note over R: BrokenCircuitException is not retried
    R-->>O: BrokenCircuitException
    O-->>U: 202 Accepted – order saved as PendingReservation
 
    Note over O,C: OPEN – next customer
    U->>O: Place order B
    O->>CB: ReserveStockAsync(..., K2)
    CB-->>O: BrokenCircuitException (0 ms, no call to Catalog)
    O-->>U: 202 Accepted – PendingReservation
 
    Note over O,C: after 15 s → HALF-OPEN, one probe call
    U->>O: Place order C
    O->>CB: ReserveStockAsync(..., K3)
    CB->>C: probe POST /api/v1/batches/{id}/reservations (K3)
    alt Catalog is healthy again
        C-->>CB: 200 OK
        Note over CB: HALF-OPEN → CLOSED
        O-->>U: 201 Created – stock reserved
    else Catalog still fails
        C-->>CB: 503 / timeout
        Note over CB: HALF-OPEN → OPEN (15 s again)
        O-->>U: 202 Accepted – PendingReservation
    end
```
 