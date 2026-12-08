using Shelfwise.Payments.Domain.Exceptions;
using Shelfwise.Payments.Domain.ValueObjects;

namespace Shelfwise.Payments.Domain.Tests;

public sealed class MoneyTests
{
    [Fact]
    public void Of_WhenNegative_ThrowsInvalidMoneyAmountException()
    {
        var ex = Assert.Throws<InvalidMoneyAmountException>(() => Money.Of(-0.01m, "PLN"));

        Assert.Equal("money.invalid_amount", ex.Code);
    }

    [Theory]
    [InlineData("USD")]
    [InlineData("")]
    [InlineData("pln")]
    public void Of_WhenCurrencyNotPlnOrEur_ThrowsInvalidCurrencyException(string currency)
    {
        var ex = Assert.Throws<InvalidCurrencyException>(() => Money.Of(1m, currency));

        Assert.Equal("money.invalid_currency", ex.Code);
    }

    [Fact]
    public void Of_WhenMoreThanTwoDecimals_RoundsToTwo()
    {
        Assert.Equal(10.13m, Money.Of(10.125m, "EUR").Amount);
    }

    [Fact]
    public void Of_WhenZero_IsAllowed()
    {
        Assert.Equal(0m, Money.Of(0m, "PLN").Amount);
    }
}
