using Shelfwise.Catalog.Application.DTOs;
using Shelfwise.Catalog.Domain.Aggregates;

namespace Shelfwise.Catalog.Application.Features.Batches;

internal static class BatchMapping
{
    public static BatchDto ToDto(this ProductBatch batch, DateOnly today) =>
        new(
            batch.Id,
            batch.ProductId,
            batch.ExpiryDate,
            DeriveStatus(batch, today),
            batch.DeliveredQuantity,
            batch.ReservedQuantity,
            batch.AvailableQuantity,
            batch.Reservations
                .Select(r => new StockReservationDto(r.Id, r.OrderId, r.Quantity, r.ReservedOn))
                .ToList());

    // The status is not stored yet: it is derived from the expiry date and the available stock.
    private static BatchStatus DeriveStatus(ProductBatch batch, DateOnly today)
    {
        if (batch.IsExpiredOn(today))
            return BatchStatus.Expired;

        return batch.AvailableQuantity == 0 ? BatchStatus.SoldOut : BatchStatus.Active;
    }
}
