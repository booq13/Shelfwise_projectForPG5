namespace Shelfwise.Catalog.Domain.Exceptions;

public sealed class BatchHasReservationsException : DomainException
{
    public Guid BatchId { get; }
    public int ReservationCount { get; }

    public BatchHasReservationsException(Guid batchId, int reservationCount)
        : base(
            code: "batch.has_reservations",
            message: $"Batch '{batchId}' cannot be deleted because it has {reservationCount} reservation(s).")
    {
        BatchId = batchId;
        ReservationCount = reservationCount;
    }
}
