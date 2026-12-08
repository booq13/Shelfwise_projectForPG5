namespace Shelfwise.Payments.Domain.Exceptions;

public sealed class InvalidCurrencyException : DomainException
{
    public string? Currency { get; }

    public InvalidCurrencyException(string? currency)
        : base("money.invalid_currency", $"Currency must be PLN or EUR, but was '{currency}'.")
    {
        Currency = currency;
    }
}
