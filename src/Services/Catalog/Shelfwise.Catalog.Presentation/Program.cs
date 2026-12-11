using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Scalar.AspNetCore;
using Shelfwise.Catalog.Application;
using Shelfwise.Catalog.Infrastructure;
using Shelfwise.Catalog.Infrastructure.Persistence.Seeders;
using Shelfwise.Catalog.Presentation.ErrorHandling;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddControllers()
    .AddJsonOptions(options =>
    {
        // Enums travel as strings (BatchStatus: "Active", ...), as in the OpenAPI contract
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    })
    .ConfigureApiBehaviorOptions(options =>
    {
        // Model validation errors -> 400 validation.contract_violation (+ errors by field)
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState
                .Where(entry => entry.Value is { Errors.Count: > 0 })
                .ToDictionary(
                    entry => ErrorFieldName.Normalize(entry.Key),
                    entry => entry.Value!.Errors
                        .Select(e => string.IsNullOrEmpty(e.ErrorMessage) ? "The value is invalid." : e.ErrorMessage)
                        .ToArray());

            var problem = ApiProblemFactory.ContractViolation(context.HttpContext, errors);
            return new ObjectResult(problem)
            {
                StatusCode = problem.Status,
                ContentTypes = { ApiProblemFactory.ContentType }
            };
        };
    });

builder.Services.AddOpenApi();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();

// Application layer: CQRS command/query handlers
builder.Services.AddApplication();

// Infrastructure layer: CatalogDbContext, SqlBatchRepository, SystemClock, idempotency store, cache, seeder
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

// Migrations (SQL Server) or EnsureCreated (InMemory) in every environment, before the Development seeder
await app.Services.ApplyCatalogMigrationsAsync();

if (app.Environment.IsDevelopment())
{
    await using var scope = app.Services.CreateAsyncScope();
    var seeder = scope.ServiceProvider.GetRequiredService<ICatalogDataSeeder>();
    await seeder.SeedAsync();
}

app.UseExceptionHandler(_ => { });

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();   // /scalar/v1
}

app.MapControllers();
app.Run();

// Makes the entry point visible to WebApplicationFactory<Program> in the integration tests
public partial class Program { }
