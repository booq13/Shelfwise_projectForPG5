namespace Shelfwise.Catalog.Application.Abstractions;

public enum IdempotencyOutcome
{
    /// <summary>Path 1: first call, an InProgress record was inserted.</summary>
    Acquired,
    /// <summary>Path 2: Completed record with the same payload hash.</summary>
    Replay,
    /// <summary>Path 3: another request with this key is still running.</summary>
    InProgress,
    /// <summary>Path 4: the key was used with a different payload.</summary>
    PayloadMismatch
}

public sealed record IdempotencyAcquireResult(
    IdempotencyOutcome Outcome,
    int? ResponseStatusCode = null,
    string? ResponseBodyJson = null);

public interface IIdempotencyTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken = default);
}

public interface IIdempotencyStore
{
    Task<IdempotencyAcquireResult> TryAcquireAsync(
        Guid idempotencyKey, string requestPath, string payloadHash, CancellationToken cancellationToken = default);

    /// <summary>One database transaction around the handler's SaveChanges and <see cref="CompleteAsync"/>.</summary>
    Task<IIdempotencyTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default);

    Task CompleteAsync(
        Guid idempotencyKey, string requestPath, int responseStatusCode, string responseBodyJson,
        CancellationToken cancellationToken = default);

    /// <summary>Removes the InProgress record (5xx), so the client can retry.</summary>
    Task ReleaseAsync(Guid idempotencyKey, string requestPath, CancellationToken cancellationToken = default);
}
