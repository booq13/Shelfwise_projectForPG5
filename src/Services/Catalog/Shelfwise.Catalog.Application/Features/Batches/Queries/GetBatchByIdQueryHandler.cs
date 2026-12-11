using Shelfwise.Catalog.Application.Abstractions;
using Shelfwise.Catalog.Application.Abstractions.Messaging;
using Shelfwise.Catalog.Application.DTOs;

namespace Shelfwise.Catalog.Application.Features.Batches.Queries;

internal sealed class GetBatchByIdQueryHandler : IQueryHandler<GetBatchByIdQuery, BatchDto?>
{
    private readonly IBatchRepository _batchRepository;
    private readonly IClock _clock;

    public GetBatchByIdQueryHandler(IBatchRepository batchRepository, IClock clock)
    {
        _batchRepository = batchRepository;
        _clock = clock;
    }

    public async Task<BatchDto?> HandleAsync(GetBatchByIdQuery query, CancellationToken cancellationToken = default)
    {
        var batch = await _batchRepository.GetByIdReadOnlyAsync(query.BatchId, cancellationToken);
        return batch?.ToDto(_clock.Today);
    }
}
