namespace Shelfwise.Catalog.Infrastructure.Persistence.Idempotency;

/// <summary>Row of catalog.IdempotentRequests (see rest-and-error-catalog.md, section 2).</summary>
internal sealed class IdempotentRequest
{
    public const string InProgress = "InProgress";
    public const string Completed = "Completed";

    public Guid IdempotencyKey { get; private set; }
    public string RequestPath { get; private set; } = string.Empty;
    public string RequestPayloadHash { get; private set; } = string.Empty;
    public string Status { get; private set; } = InProgress;
    public int? ResponseStatusCode { get; private set; }
    public string? ResponseBodyJson { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }

    // Used only by EF Core
    private IdempotentRequest()
    {
    }

    public static IdempotentRequest Start(Guid key, string path, string payloadHash, DateTime nowUtc, TimeSpan timeToLive) =>
        new()
        {
            IdempotencyKey = key,
            RequestPath = path,
            RequestPayloadHash = payloadHash,
            Status = InProgress,
            CreatedAtUtc = nowUtc,
            ExpiresAtUtc = nowUtc + timeToLive
        };

    public void Complete(int statusCode, string responseBodyJson)
    {
        Status = Completed;
        ResponseStatusCode = statusCode;
        ResponseBodyJson = responseBodyJson;
    }

    /// <summary>Takes over a record left by a crashed instance, or reuses an expired key.</summary>
    public void Restart(string payloadHash, DateTime nowUtc, TimeSpan timeToLive)
    {
        RequestPayloadHash = payloadHash;
        Status = InProgress;
        ResponseStatusCode = null;
        ResponseBodyJson = null;
        CreatedAtUtc = nowUtc;
        ExpiresAtUtc = nowUtc + timeToLive;
    }
}
