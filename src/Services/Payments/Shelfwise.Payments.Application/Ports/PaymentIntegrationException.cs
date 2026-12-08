namespace Shelfwise.Payments.Application.Ports;

/// <summary>Technical failure when talking to the payment gateway. Can be retried.</summary>
public sealed class PaymentIntegrationException : Exception
{
    public PaymentIntegrationException(string message) : base(message) { }

    public PaymentIntegrationException(string message, Exception innerException)
        : base(message, innerException) { }
}
