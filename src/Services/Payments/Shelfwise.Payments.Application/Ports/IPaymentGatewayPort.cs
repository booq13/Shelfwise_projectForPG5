using Shelfwise.Payments.Domain.ValueObjects;

namespace Shelfwise.Payments.Application.Ports;

public interface IPaymentGatewayPort
{
    Task<PaymentConfirmation> ChargeAsync(PaymentId paymentId, Money amount, CancellationToken ct);
}
