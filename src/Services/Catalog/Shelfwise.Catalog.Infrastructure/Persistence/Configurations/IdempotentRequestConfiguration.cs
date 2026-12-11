using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Shelfwise.Catalog.Infrastructure.Persistence.Idempotency;

namespace Shelfwise.Catalog.Infrastructure.Persistence.Configurations;

internal sealed class IdempotentRequestConfiguration : IEntityTypeConfiguration<IdempotentRequest>
{
    public void Configure(EntityTypeBuilder<IdempotentRequest> builder)
    {
        builder.ToTable("IdempotentRequests", schema: "catalog");

        builder.HasKey(r => new { r.IdempotencyKey, r.RequestPath });

        builder.Property(r => r.IdempotencyKey).ValueGeneratedNever();

        builder.Property(r => r.RequestPath)
            .HasColumnType("nvarchar(200)")
            .HasMaxLength(200);

        builder.Property(r => r.RequestPayloadHash)
            .HasColumnType("char(64)")
            .IsRequired();

        builder.Property(r => r.Status)
            .HasColumnType("nvarchar(20)")
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(r => r.ResponseStatusCode);

        builder.Property(r => r.ResponseBodyJson)
            .HasColumnType("nvarchar(max)");

        builder.Property(r => r.CreatedAtUtc).IsRequired();
        builder.Property(r => r.ExpiresAtUtc).IsRequired();

        builder.HasIndex(r => r.ExpiresAtUtc);
    }
}
