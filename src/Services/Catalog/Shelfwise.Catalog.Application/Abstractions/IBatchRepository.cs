using Shelfwise.Catalog.Application.DTOs;
using Shelfwise.Catalog.Domain.Aggregates;

namespace Shelfwise.Catalog.Application.Abstractions;

public enum BatchSortOrder
{
    ExpiryDateAscending,
    ExpiryDateDescending
}

/// <summary>Last item of the previous page (keyset paging).</summary>
public sealed record BatchCursorPosition(DateOnly ExpiryDate, Guid BatchId);

/// <param name="Take">Number of rows to read (page size + 1 to detect a next page).</param>
public sealed record BatchListCriteria(
    Guid? ProductId,
    BatchStatus? Status,
    DateOnly? ExpiresBefore,
    BatchSortOrder Sort,
    int Take,
    BatchCursorPosition? After);

public interface IBatchRepository
{
    Task<ProductBatch?> GetByIdAsync(Guid batchId, CancellationToken cancellationToken = default);
    Task<ProductBatch?> GetByIdReadOnlyAsync(Guid batchId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ProductBatch>> ListAsync(BatchListCriteria criteria, DateOnly today, CancellationToken cancellationToken = default);
    Task SaveAsync(ProductBatch batch, CancellationToken cancellationToken = default);
    Task DeleteAsync(ProductBatch batch, CancellationToken cancellationToken = default);
}
