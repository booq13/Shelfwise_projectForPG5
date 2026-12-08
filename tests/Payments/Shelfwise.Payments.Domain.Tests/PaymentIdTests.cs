using Shelfwise.Payments.Domain.ValueObjects;

namespace Shelfwise.Payments.Domain.Tests;

public sealed class PaymentIdTests
{
    [Fact]
    public void New_ReturnsNonEmptyUniqueId()
    {
        var a = PaymentId.New();
        var b = PaymentId.New();

        Assert.NotEqual(Guid.Empty, a.Value);
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void From_WhenEmptyGuid_Throws()
    {
        Assert.Throws<ArgumentException>(() => PaymentId.From(Guid.Empty));
    }
}
