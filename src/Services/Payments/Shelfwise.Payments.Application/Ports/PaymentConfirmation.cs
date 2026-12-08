namespace Shelfwise.Payments.Application.Ports;

public sealed record PaymentConfirmation(string GatewayReference, DateTimeOffset ChargedAt);
