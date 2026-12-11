using Microsoft.EntityFrameworkCore;
using Shelfwise.Catalog.Application.Abstractions;
using Shelfwise.Catalog.Application.DTOs;
using Shelfwise.Catalog.Domain.Aggregates;

namespace Shelfwise.Catalog.Infrastructure.Persistence.Repositories;

internal sealed class SqlBatchRepository : IBatchRepository
{
    private readonly CatalogDbContext _dbContext;

    public SqlBatchRepository(CatalogDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<ProductBatch?> GetByIdAsync(Guid batchId, CancellationToken cancellationToken = default)
    {
        return await _dbContext.Batches
            .Include(b => b.Reservations)
            .FirstOrDefaultAsync(b => b.Id == batchId, cancellationToken);
    }

    public async Task<ProductBatch?> GetByIdReadOnlyAsync(Guid batchId, CancellationToken cancellationToken = default)
    {
        return await _dbContext.Batches
            .AsNoTracking()
            .Include(b => b.Reservations)
            .FirstOrDefaultAsync(b => b.Id == batchId, cancellationToken);
    }


    public async Task<IReadOnlyList<ProductBatch>> ListAsync(
        BatchListCriteria criteria, DateOnly today, CancellationToken cancellationToken = default)
    {
        IQueryable<ProductBatch> query = _dbContext.Batches
            .AsNoTracking()
            .Include(b => b.Reservations);

        if (criteria.ProductId is { } productId)
            query = query.Where(b => b.ProductId == productId);

        if (criteria.ExpiresBefore is { } expiresBefore)
            query = query.Where(b => b.ExpiryDate < expiresBefore);

        // Status is derived (see BatchMapping): Expired > SoldOut > Active; WrittenOff is not reachable yet
        query = criteria.Status switch
        {
            BatchStatus.Expired => query.Where(b => b.ExpiryDate < today),
            BatchStatus.SoldOut => query.Where(b =>
                b.ExpiryDate >= today && b.Reservations.Sum(r => r.Quantity) >= b.DeliveredQuantity),
            BatchStatus.Active => query.Where(b =>
                b.ExpiryDate >= today && b.Reservations.Sum(r => r.Quantity) < b.DeliveredQuantity),
            BatchStatus.WrittenOff => query.Where(_ => false),
            _ => query
        };

        // Keyset condition is evaluated by SQL Server: its uniqueidentifier ordering differs from .NET's Guid ordering
        if (criteria.After is { } after)
        {
            var afterDate = after.ExpiryDate;
            var afterId = after.BatchId;
            query = criteria.Sort == BatchSortOrder.ExpiryDateAscending
                ? query.Where(b => b.ExpiryDate > afterDate || (b.ExpiryDate == afterDate && b.Id.CompareTo(afterId) > 0))
                : query.Where(b => b.ExpiryDate < afterDate || (b.ExpiryDate == afterDate && b.Id.CompareTo(afterId) < 0));
        }

        var ordered = criteria.Sort == BatchSortOrder.ExpiryDateAscending
            ? query.OrderBy(b => b.ExpiryDate).ThenBy(b => b.Id)
            : query.OrderByDescending(b => b.ExpiryDate).ThenByDescending(b => b.Id);

        return await ordered
            .Take(criteria.Take)
            .ToListAsync(cancellationToken);
    }

    public async Task SaveAsync(ProductBatch batch, CancellationToken cancellationToken = default)
    {
        if (_dbContext.Entry(batch).State == EntityState.Detached)
        {
            await _dbContext.Batches.AddAsync(batch, cancellationToken);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(ProductBatch batch, CancellationToken cancellationToken = default)
    {
        _dbContext.Batches.Remove(batch);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
