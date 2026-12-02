using Shelfwise.Catalog.Application.DTOs;
using Shelfwise.Catalog.Domain.Aggregates;

namespace Shelfwise.Catalog.Application.Features.Batches;

internal static class BatchMapping
{
    public static BatchDto ToDto(this ProductBatch batch) =>
        new(
            batch.Id,
            batch.ProductId,
            batch.ExpiryDate,
            batch.DeliveredQuantity,
            batch.ReservedQuantity,
            batch.AvailableQuantity,
            batch.Reservations
                .Select(r => new StockReservationDto(r.Id, r.OrderId, r.Quantity, r.ReservedOn))
                .ToList());
}
