using Shelfwise.Catalog.Application.Abstractions;
using Shelfwise.Catalog.Application.Abstractions.Messaging;
using Shelfwise.Catalog.Application.DTOs;

namespace Shelfwise.Catalog.Application.Features.Batches.Queries;

internal sealed class GetAllBatchesQueryHandler : IQueryHandler<GetAllBatchesQuery, IReadOnlyList<BatchDto>>
{
    private readonly IBatchRepository _batchRepository;

    public GetAllBatchesQueryHandler(IBatchRepository batchRepository)
    {
        _batchRepository = batchRepository;
    }

    public async Task<IReadOnlyList<BatchDto>> HandleAsync(GetAllBatchesQuery query, CancellationToken cancellationToken = default)
    {
        var batches = await _batchRepository.GetAllAsync(query.ProductId, cancellationToken);
        return batches.Select(b => b.ToDto()).ToList();
    }
}
