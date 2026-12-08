# Lab 5 Stage 4 – Anti-Corruption Layer for the Payment gateway (Payments)

## Context
Stages 1–3 are done (AGENTS.md, `CleanArchitectureGuardTests`, Catalog CQRS). Stage 4 adds the ACL from
`context-map.md` section 4: the port `IPaymentGatewayPort` speaks only our types (`PaymentId`, `Money`,
`PaymentConfirmation`); the gateway's raw fields (`amt_minor`, `curr_iso`, `result_code`, `txn_ref`, `ts`)
and result codes stay `internal` in `Shelfwise.Payments.Infrastructure/Acl`. Class names are taken letter for
letter from the context map. Also in this change: one Stage 3 fix (expiry date -> 422), architecture tests
extended to Payments, and two doc fixes. No Catalog <-> Payments reference (FF-05). No commits, no Moq in
translator tests, no public setters.

Open points (defaults chosen unless you object):
- `Money` / `PaymentId` exception codes: `aggregates-and-invariants.md` defines no codes, so `money.invalid_amount`, `money.invalid_currency`.
- `PaymentDeclinedException` carries `PaymentId PaymentId` and a `DeclineReason` enum (`InsufficientFunds`, `ExpiredCard`), defined next to it in Payments.Domain (51 -> InsufficientFunds, 54 -> ExpiredCard).
- `CurrencyMismatchException`, `Add`, `ApplyDiscount` on `Money` are out of scope (only what the ACL needs).
- `Payments.Application` needs no new NuGet. `Payments.Infrastructure` needs `Microsoft.Extensions.Http` and `Microsoft.Extensions.Configuration.Binder/Abstractions` (10.0.*) for `AddHttpClient` / `IConfiguration`.
- Adapter timeout / 5xx are wrapped as `PaymentIntegrationException`; non-5xx 4xx from the gateway also become `PaymentIntegrationException` (technical failure, no new type).
- Not in scope: a Payments controller/endpoint, HTTP mapping of `PaymentDeclinedException` / `PaymentIntegrationException` (documented in the error catalog, implemented with the Payments API later), Polly policies, a real simulated gateway process (only the `BaseUrl` setting).

## Files

### CHANGE – Catalog Presentation (A. Stage 3 fix)
- `src/Services/Catalog/Shelfwise.Catalog.Presentation/Controllers/BatchesController.cs` – `MapDomainException`: `InvalidQuantityException` -> 400 (unchanged), `InvalidExpiryDateException` -> 422 `UnprocessableEntity`
- Tests: grep found no test asserting 400 for expiry date (only exception-type assertions in `RegisterBatchCommandHandlerTests`, `ProductBatchTests`), so no test change expected; confirmed again in Red step.

### CREATE – Payments.Domain (`src/Services/Payments/Shelfwise.Payments.Domain`, no NuGet, no project refs)
- `Exceptions/DomainException.cs` – abstract, `Code` + `(code, message)` ctor, same shape as Catalog
- `Exceptions/InvalidMoneyAmountException.cs` – sealed, `money.invalid_amount`
- `Exceptions/InvalidCurrencyException.cs` – sealed, `money.invalid_currency`
- `Exceptions/PaymentDeclinedException.cs` – sealed, `payments.card_declined`, `PaymentId`, `DeclineReason Reason`
- `Exceptions/DeclineReason.cs` – enum `InsufficientFunds`, `ExpiredCard`
- `ValueObjects/Money.cs` – sealed record, get-only `Amount`/`Currency`, private ctor, factory `Money.Of(decimal, string)`: Amount >= 0 else `InvalidMoneyAmountException`, rounded to 2 decimals (`MidpointRounding.AwayFromZero`), currency PLN/EUR only (else `InvalidCurrencyException`)
- `ValueObjects/PaymentId.cs` – `readonly record struct`/sealed record around `Guid Value`, `New()`, `From(Guid)`; `Guid.Empty` rejected with `ArgumentException`

### CREATE – Payments.Application (`Shelfwise.Payments.Application`; verify it references Domain, add if missing)
- `Ports/IPaymentGatewayPort.cs` – `Task<PaymentConfirmation> ChargeAsync(PaymentId paymentId, Money amount, CancellationToken ct);`
- `Ports/PaymentConfirmation.cs` – `public sealed record PaymentConfirmation(string GatewayReference, DateTimeOffset ChargedAt);`
- `Ports/PaymentIntegrationException.cs` – public sealed, `: Exception` (not DomainException), ctors `(message)` and `(message, inner)`

### CREATE – Payments.Infrastructure (NEW project `src/Services/Payments/Shelfwise.Payments.Infrastructure`)
- `Shelfwise.Payments.Infrastructure.csproj` – net10.0 classlib, ImplicitUsings + Nullable, references Application, `Microsoft.Extensions.Http`, `Microsoft.Extensions.Configuration.Abstractions` (10.0.*), `<InternalsVisibleTo Include="Shelfwise.Payments.Infrastructure.Tests" />`
- `Acl/ExternalContracts/GatewayChargeRequestDto.cs` – internal sealed; `[JsonPropertyName]` `amt_minor` (string), `curr_iso` (int), `payment_ref` (string)
- `Acl/ExternalContracts/GatewayChargeResponseDto.cs` – internal sealed; `result_code` (int), `txn_ref` (string), `ts` (long)
- `Acl/PaymentGatewayTranslator.cs` – internal sealed, pure, `CultureInfo.InvariantCulture`:
  - `ToGatewayRequest(PaymentId, Money)` – amount x 100 -> integer string; PLN 985 / EUR 978
  - `ToMoney(string amtMinor, int currIso)` – /100 -> `Money.Of`; unknown currency -> `PaymentIntegrationException`
  - `ToConfirmation(GatewayChargeResponseDto)` – `txn_ref` as is, `DateTimeOffset.FromUnixTimeSeconds(ts)`
  - `ToException(int resultCode, PaymentId)` – 51/54 -> `PaymentDeclinedException`; 91 / other non-zero -> `PaymentIntegrationException` (code in message)
- `Acl/PaymentGatewayAdapter.cs` – internal sealed, typed `HttpClient`, `SendChargeAsync(GatewayChargeRequestDto, ct)` POST `/charge`; wraps `HttpRequestException`, `TaskCanceledException` (timeout, not caller cancellation), 5xx, and unreadable body into `PaymentIntegrationException`
- `Acl/PaymentGatewayAcl.cs` – internal sealed, implements `IPaymentGatewayPort`: translator -> adapter -> `result_code == 0 ? ToConfirmation : throw ToException(...)`
- `DependencyInjection.cs` – public static `AddPaymentsInfrastructure(this IServiceCollection, IConfiguration)`: translator (singleton), `AddHttpClient<PaymentGatewayAdapter>` (BaseAddress from `PaymentGateway:BaseUrl`, fails fast if missing), `IPaymentGatewayPort -> PaymentGatewayAcl` (scoped)

### CHANGE – Payments.Presentation
- `Shelfwise.Payments.Presentation.csproj` – add reference to Infrastructure
- `Program.cs` – `builder.Services.AddPaymentsInfrastructure(builder.Configuration);`
- `appsettings.json` – `"PaymentGateway": { "BaseUrl": "http://localhost:5099" }` (simulated gateway)

### CHANGE – Solution
- `Shelfwise.slnx` – add `Shelfwise.Payments.Infrastructure` (Services/Payments), `Shelfwise.Payments.Infrastructure.Tests` and `Shelfwise.Payments.Domain.Tests` (new folder `/Tests/Payments/`)

### CREATE/CHANGE – Tests
- CREATE `tests/Payments/Shelfwise.Payments.Infrastructure.Tests/` (xUnit 2.9.3, Microsoft.NET.Test.Sdk 17.14.1, runner 3.1.4, coverlet 6.0.4 – same versions as Catalog test projects; refs Infrastructure; **no Moq**)
  - `Acl/PaymentGatewayTranslatorTests.cs`, real translator, one test per ACL row:
    1. `ToGatewayRequest_WhenPln249_MapsTo24900And985` – sets `CultureInfo.CurrentCulture = pl-PL` (restored in `finally`/disposable) to prove InvariantCulture; also checks `payment_ref`
    2. `ToGatewayRequest_WhenEur_MapsCurrencyTo978`
    3. `ToMoney_When24900And985_Returns249PlnMoney`
    4. `ToMoney_WhenUnknownCurrencyCode_ThrowsPaymentIntegrationException` (840)
    5. `ToConfirmation_WhenResultCode0_MapsTxnRefAndUnixTimestamp`
    6. `[Theory] ToException_When51Or54_ReturnsPaymentDeclinedExceptionWithCode` – exact type, `Code == "payments.card_declined"`, PaymentId, Reason (51 -> InsufficientFunds, 54 -> ExpiredCard)
    7. `[Theory] ToException_When91OrUnknown_ReturnsPaymentIntegrationException` – exact type, code number in message
- CREATE (optional, quick) `tests/Payments/Shelfwise.Payments.Domain.Tests/`: `MoneyTests.cs` (`Of_WhenNegative_ThrowsInvalidMoneyAmountException` with Code, `Of_WhenCurrencyNotPlnOrEur_ThrowsInvalidCurrencyException`, `Of_WhenMoreThanTwoDecimals_RoundsToTwo`, `Of_WhenZero_IsAllowed`), `PaymentIdTests.cs` (`New_ReturnsNonEmptyUniqueId`, `From_WhenEmptyGuid_Throws`)
- CHANGE `tests/Shelfwise.ArchitectureTests/Shelfwise.ArchitectureTests.csproj` – reference Payments Domain, Application, Infrastructure
- CHANGE `tests/Shelfwise.ArchitectureTests/CleanArchitectureGuardTests.cs` – keep all Catalog rules and FF-xx prefixes; add Payments counterparts:
  - `FF01_Payments_Domain_Should_Not_Depend_On_Other_Layers_Or_Frameworks` (Application/Infrastructure/Presentation, EF Core, ASP.NET, `System.Net.Http`)
  - `FF02_Payments_Domain_Types_Should_Not_Have_Public_Setters`
  - `Payments_Domain_Exceptions_Should_Inherit_DomainException_And_Be_Sealed` (also asserts >= 1 type matched)
  - `FF03_Payments_Application_Should_Not_Depend_On_Infrastructure_Or_Presentation`
  - `FF04_Payments_Acl_Types_Should_Not_Be_Public` – every type in `Shelfwise.Payments.Infrastructure.Acl` (incl. `ExternalContracts`) non-public; asserts matched count > 0 (no vacuous pass)
  - `FF04_Payments_Domain_And_Application_Should_Not_Contain_Gateway_Dtos_Or_Depend_On_Acl` – no `*_DTO` / `Gateway*Dto` types, no dependency on `Shelfwise.Payments.Infrastructure.Acl`
  - `FF05_Payments_Should_Not_Reference_Other_Services` (Domain, Application, Infrastructure assemblies: no `Shelfwise.Catalog|Ordering|Pricing|Invoicing|Customers`)
  - Shared helpers (forbidden-namespace lists, setter check) refactored into private methods to avoid copy-paste; Catalog test names unchanged.

### CHANGE – Docs (F)
- `docs/architecture/fitness-functions.md` – rewrite the "CleanArchitectureGuardTests" table to the real test names/anchors (drop `BatchService` / stale anchors, add Payments rows, anchors: `ProductBatch`, `IBatchRepository`, `Catalog...DependencyInjection`, `Money`, `IPaymentGatewayPort`, `Payments...DependencyInjection`)
- `docs/architecture/rest-and-error-catalog.md` section 3 – `PaymentIntegrationException` row layer: `Payments.Infrastructure, ACL` -> `Payments.Application, ACL`

## Execution order
- **Step 1 Red:** skeleton for B, C, D (translator methods throw `NotImplementedException`; adapter/ACL minimal; `Money`/`PaymentId` are real since tests need them to compile), csproj/slnx wiring, all tests from E. `dotnet build` must succeed; `dotnet test` shows red translator tests with `NotImplementedException` (not compile errors). The new architecture rules for Payments should already pass or fail for a stated reason. STOP, wait for "continue".
- **Step 2 Green:** implement translator, adapter, ACL, DI, Program.cs, appsettings, part A, docs F. `dotnet build` + full `dotnet test` = `Failed: 0`. Rehearse the three mutations, revert each, leave tree green.

## Live defense
Each mutation is applied, `dotnet test` run, the named test must be red, then the change is reverted.

| # | Mutation | Test that must fail | Why |
|---|---|---|---|
| 1 | `internal sealed class PaymentGatewayTranslator` -> `public sealed class` (or make `GatewayChargeResponseDto` `public`) | `CleanArchitectureGuardTests.FF04_Payments_Acl_Types_Should_Not_Be_Public` (message lists the offending type) | ACL types must stay `internal`; foreign contracts must not leak |
| 2 | Comment out the `51 / 54 -> PaymentDeclinedException` branch in `PaymentGatewayTranslator.ToException` (falls to the generic integration exception) | `PaymentGatewayTranslatorTests.ToException_When51Or54_ReturnsPaymentDeclinedExceptionWithCode` (both theory cases) | a card decline would be reported as a retryable technical failure |
| 3 (bonus) | `ProductBatch.DeliveredQuantity`: `private set` -> `public set` | `CleanArchitectureGuardTests.FF02_Domain_Types_Should_Not_Have_Public_Setters` | domain state could be mutated bypassing invariants |

Talking points: red before green proves the tests can fail; mutation 1 shows the rule is not vacuous; mutation 2 shows the translator tests guard the mapping table row by row; no Moq anywhere in the ACL tests because the translator is pure.

## Verification
`dotnet build`; full `dotnet test` (incl. `CleanArchitectureGuardTests`) with zero failures; `git status` shows nothing outside this scope except the pre-existing `.devcontainer/docker-compose.yml` change (untouched).
