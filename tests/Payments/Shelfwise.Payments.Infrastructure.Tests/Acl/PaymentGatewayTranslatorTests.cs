using System.Globalization;
using Shelfwise.Payments.Application.Ports;
using Shelfwise.Payments.Domain.Exceptions;
using Shelfwise.Payments.Domain.ValueObjects;
using Shelfwise.Payments.Infrastructure.Acl;
using Shelfwise.Payments.Infrastructure.Acl.ExternalContracts;

namespace Shelfwise.Payments.Infrastructure.Tests.Acl;

public sealed class PaymentGatewayTranslatorTests
{
    private static readonly PaymentId SomePaymentId = PaymentId.From(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private readonly PaymentGatewayTranslator _translator = new();

    [Fact]
    public void ToGatewayRequest_WhenPln249_MapsTo24900And985()
    {
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("pl-PL");
        try
        {
            var request = _translator.ToGatewayRequest(SomePaymentId, Money.Of(249m, "PLN"));

            Assert.Equal("24900", request.AmtMinor);
            Assert.Equal(985, request.CurrIso);
            Assert.Equal(SomePaymentId.Value.ToString(), request.PaymentRef);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void ToGatewayRequest_WhenEur_MapsCurrencyTo978()
    {
        var request = _translator.ToGatewayRequest(SomePaymentId, Money.Of(10.5m, "EUR"));

        Assert.Equal(978, request.CurrIso);
        Assert.Equal("1050", request.AmtMinor);
    }

    [Fact]
    public void ToMoney_When24900And985_Returns249PlnMoney()
    {
        var money = _translator.ToMoney("24900", 985);

        Assert.Equal(249.00m, money.Amount);
        Assert.Equal("PLN", money.Currency);
    }

    [Fact]
    public void ToMoney_WhenUnknownCurrencyCode_ThrowsPaymentIntegrationException()
    {
        var ex = Assert.Throws<PaymentIntegrationException>(() => _translator.ToMoney("24900", 840));

        Assert.Contains("840", ex.Message);
    }

    [Fact]
    public void ToConfirmation_WhenResultCode0_MapsTxnRefAndUnixTimestamp()
    {
        var response = new GatewayChargeResponseDto { ResultCode = 0, TxnRef = "TXN-123", Ts = 1_700_000_000 };

        var confirmation = _translator.ToConfirmation(response);

        Assert.Equal("TXN-123", confirmation.GatewayReference);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_700_000_000), confirmation.ChargedAt);
    }

    [Theory]
    [InlineData(51, DeclineReason.InsufficientFunds)]
    [InlineData(54, DeclineReason.ExpiredCard)]
    public void ToException_When51Or54_ReturnsPaymentDeclinedExceptionWithCode(int resultCode, DeclineReason reason)
    {
        var exception = _translator.ToException(resultCode, SomePaymentId);

        var declined = Assert.IsType<PaymentDeclinedException>(exception);
        Assert.Equal("payments.card_declined", declined.Code);
        Assert.Equal(SomePaymentId, declined.PaymentId);
        Assert.Equal(reason, declined.Reason);
    }

    [Theory]
    [InlineData(91)]
    [InlineData(5)]
    [InlineData(999)]
    public void ToException_When91OrUnknown_ReturnsPaymentIntegrationException(int resultCode)
    {
        var exception = _translator.ToException(resultCode, SomePaymentId);

        var integration = Assert.IsType<PaymentIntegrationException>(exception);
        Assert.Contains(resultCode.ToString(CultureInfo.InvariantCulture), integration.Message);
    }
}
