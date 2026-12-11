using System.Net;
using System.Text.Json;
using Shelfwise.Catalog.IntegrationTests.Infrastructure;

namespace Shelfwise.Catalog.IntegrationTests.Api;

[Collection(CatalogCollection.Name)]
public sealed class BatchContractTests
{
    private static readonly string[] BatchDtoFields =
    [
        "availableQuantity", "batchId", "deliveredQuantity", "expiryDate",
        "productId", "reservations", "reservedQuantity", "status"
    ];

    private readonly HttpClient _client;

    public BatchContractTests(CatalogContainerFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task RegisterAndGetBatch_ReturnsContractShapeAndStringStatus()
    {
        var productId = Guid.NewGuid();

        var created = await ApiClient.RegisterBatchAsync(_client, productId, quantity: 10);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var createdJson = await ApiClient.ReadJsonAsync(created);
        var batch = createdJson.RootElement;
        var batchId = batch.GetProperty("batchId").GetGuid();
        Assert.Equal($"/api/v1/batches/{batchId}", created.Headers.Location!.OriginalString);
        Assert.Equal(BatchDtoFields, batch.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(JsonValueKind.String, batch.GetProperty("status").ValueKind);
        Assert.Equal("Active", batch.GetProperty("status").GetString());
        Assert.Equal(productId, batch.GetProperty("productId").GetGuid());
        Assert.Equal(ApiClient.FarFutureExpiryDate, batch.GetProperty("expiryDate").GetString());
        Assert.Equal(10, batch.GetProperty("deliveredQuantity").GetInt32());
        Assert.Equal(0, batch.GetProperty("reservedQuantity").GetInt32());
        Assert.Equal(10, batch.GetProperty("availableQuantity").GetInt32());
        Assert.Equal(JsonValueKind.Array, batch.GetProperty("reservations").ValueKind);
        Assert.Equal(0, batch.GetProperty("reservations").GetArrayLength());

        var fetched = await _client.GetAsync($"/api/v1/batches/{batchId}");

        Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);
        using var fetchedJson = await ApiClient.ReadJsonAsync(fetched);
        Assert.Equal(batch.GetRawText(), fetchedJson.RootElement.GetRawText());
    }

    [Fact]
    public async Task RegisterBatch_SameIdempotencyKey_ReplaysSavedResponseAndRejectsChangedBody()
    {
        var productId = Guid.NewGuid();
        var key = Guid.NewGuid();

        var first = await ApiClient.RegisterBatchAsync(_client, productId, quantity: 10, key);
        var second = await ApiClient.RegisterBatchAsync(_client, productId, quantity: 10, key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.False(ApiClient.IsReplayed(first));
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.True(ApiClient.IsReplayed(second), "Idempotent-Replayed: true is expected on the repeated call");
        using var firstJson = await ApiClient.ReadJsonAsync(first);
        using var secondJson = await ApiClient.ReadJsonAsync(second);
        Assert.Equal(
            firstJson.RootElement.GetProperty("batchId").GetGuid(),
            secondJson.RootElement.GetProperty("batchId").GetGuid());

        var list = await _client.GetAsync($"/api/v1/batches?productId={productId}");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var listJson = await ApiClient.ReadJsonAsync(list);
        Assert.Equal(1, listJson.RootElement.GetProperty("items").GetArrayLength());

        var changedBody = await ApiClient.RegisterBatchAsync(_client, productId, quantity: 99, key);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, changedBody.StatusCode);
        Assert.Equal("application/problem+json", ApiClient.MediaType(changedBody));
        using var problem = await ApiClient.ReadJsonAsync(changedBody);
        Assert.Equal("idempotency.payload_mismatch", problem.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task RegisterBatch_WithoutIdempotencyKey_Returns400ContractViolation()
    {
        var response = await ApiClient.PostAsync(
            _client,
            "/api/v1/batches",
            new { productId = Guid.NewGuid(), quantity = 10, expiryDate = ApiClient.FarFutureExpiryDate },
            idempotencyKey: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", ApiClient.MediaType(response));
        using var problem = await ApiClient.ReadJsonAsync(response);
        var root = problem.RootElement;
        Assert.Equal("validation.contract_violation", root.GetProperty("errorCode").GetString());
        Assert.Equal(400, root.GetProperty("status").GetInt32());
        Assert.Contains(
            root.GetProperty("errors").EnumerateObject(),
            e => e.Name == "Idempotency-Key");
    }

    [Fact]
    public async Task ReserveStock_RetryWithSameKey_DoesNotReserveTwice()
    {
        var registered = await ApiClient.RegisterBatchAsync(_client, Guid.NewGuid(), quantity: 10);
        using var registeredJson = await ApiClient.ReadJsonAsync(registered);
        var batchId = registeredJson.RootElement.GetProperty("batchId").GetGuid();
        var orderId = Guid.NewGuid();
        var key = Guid.NewGuid();

        var first = await ApiClient.ReserveStockAsync(_client, batchId, orderId, quantity: 4, key);
        var retry = await ApiClient.ReserveStockAsync(_client, batchId, orderId, quantity: 4, key);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.True(ApiClient.IsReplayed(retry), "the retry must be answered from the saved response");
        using var retryJson = await ApiClient.ReadJsonAsync(retry);
        Assert.Equal(4, retryJson.RootElement.GetProperty("reservedQuantity").GetInt32());

        var fetched = await _client.GetAsync($"/api/v1/batches/{batchId}");
        using var fetchedJson = await ApiClient.ReadJsonAsync(fetched);
        Assert.Equal(4, fetchedJson.RootElement.GetProperty("reservedQuantity").GetInt32());
        Assert.Equal(6, fetchedJson.RootElement.GetProperty("availableQuantity").GetInt32());
        Assert.Equal(1, fetchedJson.RootElement.GetProperty("reservations").GetArrayLength());
    }

    [Fact]
    public async Task ReserveStock_WhenNotEnoughStock_Returns422ProblemDetails()
    {
        var registered = await ApiClient.RegisterBatchAsync(_client, Guid.NewGuid(), quantity: 3);
        using var registeredJson = await ApiClient.ReadJsonAsync(registered);
        var batchId = registeredJson.RootElement.GetProperty("batchId").GetGuid();
        var path = $"/api/v1/batches/{batchId}/reservations";

        var response = await ApiClient.ReserveStockAsync(_client, batchId, Guid.NewGuid(), quantity: 10, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("application/problem+json", ApiClient.MediaType(response));
        using var problem = await ApiClient.ReadJsonAsync(response);
        var root = problem.RootElement;
        Assert.Equal("batch.insufficient_stock", root.GetProperty("errorCode").GetString());
        Assert.Equal("https://shelfwise.local/errors/batch.insufficient_stock", root.GetProperty("type").GetString());
        Assert.Equal("Insufficient stock", root.GetProperty("title").GetString());
        Assert.Equal(422, root.GetProperty("status").GetInt32());
        Assert.Equal(path, root.GetProperty("instance").GetString());
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("traceId").GetString()));
    }
}
