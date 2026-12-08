namespace Shelfwise.Payments.Domain.Exceptions;

public sealed class InvalidMoneyAmountException : DomainException
{
    public decimal Amount { get; }

    public InvalidMoneyAmountException(decimal amount)
        : base("money.invalid_amount", $"Money amount must not be negative, but was {amount}.")
    {
        Amount = amount;
    }
}
