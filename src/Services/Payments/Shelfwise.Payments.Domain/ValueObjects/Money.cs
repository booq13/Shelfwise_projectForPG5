using Shelfwise.Payments.Domain.Exceptions;

namespace Shelfwise.Payments.Domain.ValueObjects;

public sealed record Money
{
    public decimal Amount { get; }
    public string Currency { get; }

    private Money(decimal amount, string currency)
    {
        Amount = amount;
        Currency = currency;
    }

    public static Money Of(decimal amount, string currency)
    {
        if (amount < 0)
            throw new InvalidMoneyAmountException(amount);

        if (currency is not ("PLN" or "EUR"))
            throw new InvalidCurrencyException(currency);

        return new Money(Math.Round(amount, 2, MidpointRounding.AwayFromZero), currency);
    }
}
