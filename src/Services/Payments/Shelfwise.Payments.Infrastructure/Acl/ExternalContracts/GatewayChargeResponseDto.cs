using System.Text.Json.Serialization;

namespace Shelfwise.Payments.Infrastructure.Acl.ExternalContracts;

internal sealed class GatewayChargeResponseDto
{
    [JsonPropertyName("result_code")]
    public int ResultCode { get; init; }

    [JsonPropertyName("txn_ref")]
    public string TxnRef { get; init; } = string.Empty;

    /// <summary>Unix seconds.</summary>
    [JsonPropertyName("ts")]
    public long Ts { get; init; }
}
