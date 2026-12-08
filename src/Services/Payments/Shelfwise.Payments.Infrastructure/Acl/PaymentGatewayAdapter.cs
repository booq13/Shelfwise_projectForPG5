using System.Net.Http.Json;
using System.Text.Json;
using Shelfwise.Payments.Application.Ports;
using Shelfwise.Payments.Infrastructure.Acl.ExternalContracts;

namespace Shelfwise.Payments.Infrastructure.Acl;

/// <summary>HTTP transport to the payment gateway. Technical failures become <see cref="PaymentIntegrationException"/>.</summary>
internal sealed class PaymentGatewayAdapter
{
    private readonly HttpClient _httpClient;

    public PaymentGatewayAdapter(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<GatewayChargeResponseDto> SendChargeAsync(GatewayChargeRequestDto request, CancellationToken ct)
    {
        try
        {
            using var response = await _httpClient.PostAsJsonAsync("/charge", request, ct);

            if ((int)response.StatusCode >= 500)
                throw new PaymentIntegrationException(
                    $"Payment gateway answered with HTTP {(int)response.StatusCode}.");

            if (!response.IsSuccessStatusCode)
                throw new PaymentIntegrationException(
                    $"Payment gateway rejected the request with HTTP {(int)response.StatusCode}.");

            return await response.Content.ReadFromJsonAsync<GatewayChargeResponseDto>(ct)
                   ?? throw new PaymentIntegrationException("Payment gateway returned an empty response.");
        }
        catch (HttpRequestException ex)
        {
            throw new PaymentIntegrationException("Payment gateway is not reachable.", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new PaymentIntegrationException("Payment gateway call timed out.", ex);
        }
        catch (JsonException ex)
        {
            throw new PaymentIntegrationException("Payment gateway returned an unreadable response.", ex);
        }
    }
}
