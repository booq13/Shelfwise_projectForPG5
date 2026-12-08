using System.Text.Json.Serialization;

namespace Shelfwise.Payments.Infrastructure.Acl.ExternalContracts;

internal sealed class GatewayChargeRequestDto
{
    [JsonPropertyName("amt_minor")]
    public string AmtMinor { get; init; } = string.Empty;

    [JsonPropertyName("curr_iso")]
    public int CurrIso { get; init; }

    [JsonPropertyName("payment_ref")]
    public string PaymentRef { get; init; } = string.Empty;
}
