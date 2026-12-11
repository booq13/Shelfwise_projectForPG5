using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Shelfwise.Catalog.Application.Abstractions;

namespace Shelfwise.Catalog.Infrastructure.Persistence.Idempotency;

internal sealed class SqlIdempotencyStore : IIdempotencyStore
{
    // rest-and-error-catalog.md, section 2
    private static readonly TimeSpan TimeToLive = TimeSpan.FromHours(24);
    private static readonly TimeSpan StaleInProgressAfter = TimeSpan.FromSeconds(30);

    private readonly CatalogDbContext _dbContext;
    private readonly IClock _clock;

    public SqlIdempotencyStore(CatalogDbContext dbContext, IClock clock)
    {
        _dbContext = dbContext;
        _clock = clock;
    }

    public async Task<IdempotencyAcquireResult> TryAcquireAsync(
        Guid idempotencyKey, string requestPath, string payloadHash, CancellationToken cancellationToken = default)
    {
        var existing = await FindAsync(idempotencyKey, requestPath, cancellationToken);
        if (existing is null)
        {
            var inserted = await TryInsertAsync(idempotencyKey, requestPath, payloadHash, cancellationToken);
            if (inserted)
                return new IdempotencyAcquireResult(IdempotencyOutcome.Acquired);

            // Lost the race on the primary key: another request inserted the same key first
            existing = await FindAsync(idempotencyKey, requestPath, cancellationToken);
            if (existing is null)
                return new IdempotencyAcquireResult(IdempotencyOutcome.InProgress);
        }

        var now = _clock.UtcNow;

        // TTL: an expired record is treated as absent and its key can be used again
        if (existing.ExpiresAtUtc <= now)
            return await RestartAsync(existing, payloadHash, now, cancellationToken);

        // Path 4
        if (existing.RequestPayloadHash != payloadHash)
            return new IdempotencyAcquireResult(IdempotencyOutcome.PayloadMismatch);

        // Path 2
        if (existing.Status == IdempotentRequest.Completed)
            return new IdempotencyAcquireResult(
                IdempotencyOutcome.Replay, existing.ResponseStatusCode, existing.ResponseBodyJson);

        // InProgress older than 30 s: left by a crashed instance, can be taken over
        if (now - existing.CreatedAtUtc > StaleInProgressAfter)
            return await RestartAsync(existing, payloadHash, now, cancellationToken);

        // Path 3
        return new IdempotencyAcquireResult(IdempotencyOutcome.InProgress);
    }

    public async Task<IIdempotencyTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        // InMemory has no transactions: ignore them there
        if (!_dbContext.Database.IsRelational())
            return new EfIdempotencyTransaction(_dbContext, transaction: null);

        var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        return new EfIdempotencyTransaction(_dbContext, transaction);
    }

    public async Task CompleteAsync(
        Guid idempotencyKey, string requestPath, int responseStatusCode, string responseBodyJson,
        CancellationToken cancellationToken = default)
    {
        var record = await FindAsync(idempotencyKey, requestPath, cancellationToken)
            ?? throw new InvalidOperationException(
                $"Idempotency record ({idempotencyKey}, {requestPath}) does not exist and cannot be completed.");

        record.Complete(responseStatusCode, responseBodyJson);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task ReleaseAsync(Guid idempotencyKey, string requestPath, CancellationToken cancellationToken = default)
    {
        var record = await FindAsync(idempotencyKey, requestPath, cancellationToken);
        if (record is null)
            return;

        _dbContext.IdempotentRequests.Remove(record);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private Task<IdempotentRequest?> FindAsync(Guid key, string path, CancellationToken cancellationToken) =>
        _dbContext.IdempotentRequests
            .FirstOrDefaultAsync(r => r.IdempotencyKey == key && r.RequestPath == path, cancellationToken);

    private async Task<bool> TryInsertAsync(Guid key, string path, string payloadHash, CancellationToken cancellationToken)
    {
        var record = IdempotentRequest.Start(key, path, payloadHash, _clock.UtcNow, TimeToLive);
        _dbContext.IdempotentRequests.Add(record);
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException)
        {
            // Primary key violation (two requests with the same key at the same moment)
            _dbContext.Entry(record).State = EntityState.Detached;
            return false;
        }
    }

    private async Task<IdempotencyAcquireResult> RestartAsync(
        IdempotentRequest record, string payloadHash, DateTime now, CancellationToken cancellationToken)
    {
        record.Restart(payloadHash, now, TimeToLive);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return new IdempotencyAcquireResult(IdempotencyOutcome.Acquired);
    }

    private sealed class EfIdempotencyTransaction : IIdempotencyTransaction
    {
        private readonly CatalogDbContext _dbContext;
        private readonly IDbContextTransaction? _transaction;
        private bool _committed;

        public EfIdempotencyTransaction(CatalogDbContext dbContext, IDbContextTransaction? transaction)
        {
            _dbContext = dbContext;
            _transaction = transaction;
        }

        public async Task CommitAsync(CancellationToken cancellationToken = default)
        {
            if (_transaction is not null)
                await _transaction.CommitAsync(cancellationToken);

            _committed = true;
        }

        public async ValueTask DisposeAsync()
        {
            if (!_committed)
            {
                // Rolled back: forget everything the failed command left in the change tracker
                _dbContext.ChangeTracker.Clear();
            }

            if (_transaction is not null)
                await _transaction.DisposeAsync();
        }
    }
}
