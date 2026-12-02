using Microsoft.Extensions.DependencyInjection;
using Shelfwise.Catalog.Application.Abstractions.Messaging;
using Shelfwise.Catalog.Application.DTOs;
using Shelfwise.Catalog.Application.Features.Batches.Commands;
using Shelfwise.Catalog.Application.Features.Batches.Queries;

namespace Shelfwise.Catalog.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ICommandHandler<RegisterBatchCommand, BatchDto>, RegisterBatchCommandHandler>();
        services.AddScoped<ICommandHandler<ReserveStockCommand, BatchDto>, ReserveStockCommandHandler>();
        services.AddScoped<ICommandHandler<DeleteBatchCommand, bool>, DeleteBatchCommandHandler>();
        services.AddScoped<IQueryHandler<GetBatchByIdQuery, BatchDto?>, GetBatchByIdQueryHandler>();
        services.AddScoped<IQueryHandler<GetAllBatchesQuery, IReadOnlyList<BatchDto>>, GetAllBatchesQueryHandler>();

        return services;
    }
}
