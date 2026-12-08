using System.Globalization;
using Shelfwise.Payments.Application.Ports;
using Shelfwise.Payments.Domain.Exceptions;
using Shelfwise.Payments.Domain.ValueObjects;
using Shelfwise.Payments.Infrastructure.Acl.ExternalContracts;

namespace Shelfwise.Payments.Infrastructure.Acl;

/// <summary>Pure mapping between gateway contracts and our types. No I/O.</summary>
internal sealed class PaymentGatewayTranslator
{
    private const int PlnIso = 985;
    private const int EurIso = 978;
    private const int InsufficientFundsCode = 51;
    private const int ExpiredCardCode = 54;

    public GatewayChargeRequestDto ToGatewayRequest(PaymentId paymentId, Money amount)
    {
        var minorUnits = decimal.Round(amount.Amount * 100m, 0, MidpointRounding.AwayFromZero);

        return new GatewayChargeRequestDto
        {
            AmtMinor = minorUnits.ToString("0", CultureInfo.InvariantCulture),
            CurrIso = ToIsoNumber(amount.Currency),
            PaymentRef = paymentId.Value.ToString("D", CultureInfo.InvariantCulture)
        };
    }

    public Money ToMoney(string amtMinor, int currIso)
    {
        var currency = currIso switch
        {
            PlnIso => "PLN",
            EurIso => "EUR",
            _ => throw new PaymentIntegrationException(
                $"Payment gateway returned unsupported currency code {currIso.ToString(CultureInfo.InvariantCulture)}.")
        };

        if (!long.TryParse(amtMinor, NumberStyles.None, CultureInfo.InvariantCulture, out var minorUnits))
            throw new PaymentIntegrationException($"Payment gateway returned invalid amount '{amtMinor}'.");

        return Money.Of(minorUnits / 100m, currency);
    }

    public PaymentConfirmation ToConfirmation(GatewayChargeResponseDto response) =>
        new(response.TxnRef, DateTimeOffset.FromUnixTimeSeconds(response.Ts));

    public Exception ToException(int resultCode, PaymentId paymentId) => resultCode switch
    {
        InsufficientFundsCode => new PaymentDeclinedException(paymentId, DeclineReason.InsufficientFunds),
        ExpiredCardCode => new PaymentDeclinedException(paymentId, DeclineReason.ExpiredCard),
        _ => new PaymentIntegrationException(
            $"Payment gateway failed with result_code {resultCode.ToString(CultureInfo.InvariantCulture)}.")
    };

    private static int ToIsoNumber(string currency) => currency switch
    {
        "PLN" => PlnIso,
        "EUR" => EurIso,
        _ => throw new PaymentIntegrationException($"Currency '{currency}' is not supported by the payment gateway.")
    };
}
