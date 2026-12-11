using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Shelfwise.Catalog.IntegrationTests.Infrastructure;

/// <summary>Raw HTTP/JSON helpers: the tests assert the wire format, not DTO types.</summary>
internal static class ApiClient
{
    // Far-future fixed date: independent of the system clock used by the API.
    public const string FarFutureExpiryDate = "2099-12-31";

    public static Task<HttpResponseMessage> PostAsync(HttpClient client, string url, object body, Guid? idempotencyKey)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };

        if (idempotencyKey is not null)
            request.Headers.Add("Idempotency-Key", idempotencyKey.Value.ToString());

        return client.SendAsync(request);
    }

    public static Task<HttpResponseMessage> RegisterBatchAsync(
        HttpClient client, Guid productId, int quantity, Guid? idempotencyKey = null) =>
        PostAsync(
            client,
            "/api/v1/batches",
            new { productId, quantity, expiryDate = FarFutureExpiryDate },
            idempotencyKey ?? Guid.NewGuid());

    public static Task<HttpResponseMessage> ReserveStockAsync(
        HttpClient client, Guid batchId, Guid orderId, int quantity, Guid idempotencyKey) =>
        PostAsync(client, $"/api/v1/batches/{batchId}/reservations", new { orderId, quantity }, idempotencyKey);

    public static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    public static bool IsReplayed(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Idempotent-Replayed", out var values) && values.Contains("true");

    public static string? MediaType(HttpResponseMessage response) =>
        response.Content.Headers.ContentType?.MediaType;
}
