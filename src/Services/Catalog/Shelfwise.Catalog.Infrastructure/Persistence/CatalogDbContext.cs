using Microsoft.EntityFrameworkCore;
using Shelfwise.Catalog.Domain.Aggregates;
using Shelfwise.Catalog.Infrastructure.Persistence.Idempotency;

namespace Shelfwise.Catalog.Infrastructure.Persistence;

internal sealed class CatalogDbContext : DbContext
{
    public CatalogDbContext(DbContextOptions<CatalogDbContext> options)
        : base(options)
    {
    }

    public DbSet<ProductBatch> Batches => Set<ProductBatch>();
    public DbSet<IdempotentRequest> IdempotentRequests => Set<IdempotentRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CatalogDbContext).Assembly);
    }
}