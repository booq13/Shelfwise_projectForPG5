namespace Shelfwise.Payments.Domain.ValueObjects;

public sealed record PaymentId
{
    public Guid Value { get; }

    private PaymentId(Guid value)
    {
        Value = value;
    }

    public static PaymentId New() => new(Guid.NewGuid());

    public static PaymentId From(Guid value) =>
        value == Guid.Empty
            ? throw new ArgumentException("PaymentId must not be an empty Guid.", nameof(value))
            : new PaymentId(value);

    public override string ToString() => Value.ToString();
}
