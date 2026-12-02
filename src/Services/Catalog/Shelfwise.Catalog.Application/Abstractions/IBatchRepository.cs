using Shelfwise.Catalog.Domain.Aggregates;

namespace Shelfwise.Catalog.Application.Abstractions;

public interface IBatchRepository
{
    Task<ProductBatch?> GetByIdAsync(Guid batchId, CancellationToken cancellationToken = default);
    Task<ProductBatch?> GetByIdReadOnlyAsync(Guid batchId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ProductBatch>> GetAllAsync(Guid? productId, CancellationToken cancellationToken = default);
    Task SaveAsync(ProductBatch batch, CancellationToken cancellationToken = default);
    Task DeleteAsync(ProductBatch batch, CancellationToken cancellationToken = default);
}