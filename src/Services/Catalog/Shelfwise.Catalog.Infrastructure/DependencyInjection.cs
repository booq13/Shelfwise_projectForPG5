using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shelfwise.Catalog.Infrastructure.Persistence;
using Shelfwise.Catalog.Application.Abstractions;
using Shelfwise.Catalog.Infrastructure.Persistence.Repositories;
using Shelfwise.Catalog.Infrastructure.Time;
using Shelfwise.Catalog.Infrastructure.Persistence.Seeders;
using Shelfwise.Catalog.Infrastructure.Persistence.Idempotency;

namespace Shelfwise.Catalog.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var useInMemory = configuration.GetValue<bool>("Persistence:UseInMemoryDatabase");

        services.AddDbContext<CatalogDbContext>(options =>
        {
            if (useInMemory)
            {
                var dbName = configuration["Persistence:InMemoryDatabaseName"] ?? "ShelfwiseCatalogInMemoryDb";
                options.UseInMemoryDatabase(dbName);
            }
            else
            {
                var connectionString = configuration.GetConnectionString("CatalogDb")
                    ?? throw new InvalidOperationException("Missing connection string 'CatalogDb' in configuration.");

                options.UseSqlServer(connectionString, sqlOptions =>
                {
                    sqlOptions.MigrationsHistoryTable("__EFMigrationsHistory", "catalog");
                });
            }
        });

        // Scoped: the same lifetime as CatalogDbContext (one per HTTP request)
        services.AddScoped<IBatchRepository, SqlBatchRepository>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<ICatalogDataSeeder, CatalogDataSeeder>();
        services.AddScoped<IIdempotencyStore, SqlIdempotencyStore>();

        // Distributed cache: Redis when a connection string is configured, in-memory fallback otherwise
        var redisConnectionString = configuration.GetConnectionString("Redis");
        if (!string.IsNullOrWhiteSpace(redisConnectionString))
        {
            services.AddStackExchangeRedisCache(options =>
            {
                options.Configuration = redisConnectionString;
                options.InstanceName = "shelfwise:catalog:";
            });
        }
        else
        {
            services.AddDistributedMemoryCache();
        }

        return services;
    }

    /// <summary>Prepares the database for the active provider: migrations for SQL Server, EnsureCreated for InMemory.</summary>
    public static async Task ApplyCatalogMigrationsAsync(this IServiceProvider serviceProvider, CancellationToken cancellationToken = default)
    {
        await using var scope = serviceProvider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();

        if (dbContext.Database.IsRelational())
        {
            await dbContext.Database.MigrateAsync(cancellationToken);
        }
        else
        {
            await dbContext.Database.EnsureCreatedAsync(cancellationToken);
        }
    }
}