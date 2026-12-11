namespace Shelfwise.Catalog.Application.DTOs;

public enum BatchStatus
{
    Active,
    SoldOut,
    Expired,
    // Not reachable yet: write-off is not implemented in this lab.
    WrittenOff
}

public sealed record StockReservationDto(Guid ReservationId, Guid OrderId, int Quantity, DateOnly ReservedOn);

public sealed record BatchDto(
    Guid BatchId,
    Guid ProductId,
    DateOnly ExpiryDate,
    BatchStatus Status,
    int DeliveredQuantity,
    int ReservedQuantity,
    int AvailableQuantity,
    IReadOnlyList<StockReservationDto> Reservations);

public sealed record BatchPageDto(
    IReadOnlyList<BatchDto> Items,
    int PageSize,
    bool HasNextPage,
    string? NextCursor);
