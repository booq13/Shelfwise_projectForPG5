using Shelfwise.Payments.Domain.ValueObjects;

namespace Shelfwise.Payments.Domain.Exceptions;

public sealed class PaymentDeclinedException : DomainException
{
    public PaymentId PaymentId { get; }
    public DeclineReason Reason { get; }

    public PaymentDeclinedException(PaymentId paymentId, DeclineReason reason)
        : base("payments.card_declined", $"Payment '{paymentId.Value}' was declined: {reason}.")
    {
        PaymentId = paymentId;
        Reason = reason;
    }
}
