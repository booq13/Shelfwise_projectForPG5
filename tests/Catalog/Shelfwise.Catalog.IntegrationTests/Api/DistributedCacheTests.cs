using System.Text;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Shelfwise.Catalog.IntegrationTests.Infrastructure;
using StackExchange.Redis;

namespace Shelfwise.Catalog.IntegrationTests.Api;

[Collection(CatalogCollection.Name)]
public sealed class DistributedCacheTests
{
    private readonly CatalogContainerFactory _factory;

    public DistributedCacheTests(CatalogContainerFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task DistributedCache_SetAndGet_GoesThroughRedisContainer()
    {
        var cache = _factory.Services.GetRequiredService<IDistributedCache>();
        var key = $"test-{Guid.NewGuid()}";
        var value = Encoding.UTF8.GetBytes("hello-redis");

        await cache.SetAsync(key, value);
        var roundTrip = await cache.GetAsync(key);

        Assert.Equal(value, roundTrip);

        // StackExchangeRedis stores each entry as a Redis hash; field "data" holds the payload
        await using var redis = await ConnectionMultiplexer.ConnectAsync(_factory.RedisConnectionString);
        var raw = await redis.GetDatabase().HashGetAsync($"shelfwise:catalog:{key}", "data");

        Assert.True(raw.HasValue, "the entry must exist in Redis under the InstanceName prefix 'shelfwise:catalog:'");
        Assert.Equal(value, (byte[]?)raw);
    }
}
