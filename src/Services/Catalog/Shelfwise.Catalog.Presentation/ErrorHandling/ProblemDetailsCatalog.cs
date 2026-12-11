namespace Shelfwise.Catalog.Presentation.ErrorHandling;

/// <summary>Error matrix from rest-and-error-catalog.md, section 3 (Catalog rows that exist in code).</summary>
internal static class ProblemDetailsCatalog
{
    public const string ContractViolation = "validation.contract_violation";
    public const string RequestInProgress = "idempotency.request_in_progress";
    public const string PayloadMismatch = "idempotency.payload_mismatch";
    public const string Unavailable = "catalog.unavailable";
    public const string Unexpected = "internal.unexpected_error";

    public sealed record Entry(int Status, string Title, string? FixedDetail = null);

    private static readonly Dictionary<string, Entry> Entries = new(StringComparer.Ordinal)
    {
        ["batch.invalid_quantity"] = new(400, "Invalid quantity"),
        [ContractViolation] = new(400, "Input contract validation error",
            "One or more request fields do not meet the constraints of the OpenAPI schema."),
        ["batch.not_found"] = new(404, "Batch not found"),
        [RequestInProgress] = new(409, "Request in progress",
            "A request with this Idempotency-Key is still being processed."),
        ["batch.invalid_expiry_date"] = new(422, "Invalid expiry date"),
        ["batch.insufficient_stock"] = new(422, "Insufficient stock"),
        ["batch.expired"] = new(422, "Batch expired"),
        ["batch.has_reservations"] = new(422, "Batch has reservations"),
        [PayloadMismatch] = new(422, "Idempotency key payload mismatch",
            "This Idempotency-Key was already used with a different request body."),
        [Unavailable] = new(503, "Service unavailable",
            "Catalog database is not available. Retry with the same Idempotency-Key."),
        [Unexpected] = new(500, "Unexpected error",
            "An unexpected error occurred. Use traceId to find it in the logs.")
    };

    public static bool TryGet(string errorCode, out Entry entry) => Entries.TryGetValue(errorCode, out entry!);

    public static Entry Get(string errorCode) => Entries[errorCode];
}
