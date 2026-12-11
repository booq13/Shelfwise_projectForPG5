using Shelfwise.Catalog.Application.Abstractions;
using Shelfwise.Catalog.Application.Abstractions.Messaging;
using Shelfwise.Catalog.Application.DTOs;

namespace Shelfwise.Catalog.Application.Features.Batches.Queries;

internal sealed class ListBatchesQueryHandler : IQueryHandler<ListBatchesQuery, BatchPageDto>
{
    private readonly IBatchRepository _batchRepository;
    private readonly IClock _clock;

    public ListBatchesQueryHandler(IBatchRepository batchRepository, IClock clock)
    {
        _batchRepository = batchRepository;
        _clock = clock;
    }

    public async Task<BatchPageDto> HandleAsync(ListBatchesQuery query, CancellationToken cancellationToken = default)
    {
        var today = _clock.Today;
        var criteria = new BatchListCriteria(
            query.ProductId, query.Status, query.ExpiresBefore, query.Sort,
            Take: query.PageSize + 1, query.After);

        // One extra row tells us whether a next page exists
        var rows = await _batchRepository.ListAsync(criteria, today, cancellationToken);

        var hasNextPage = rows.Count > query.PageSize;
        var pageRows = rows.Take(query.PageSize).ToList();
        var nextCursor = hasNextPage
            ? BatchCursor.Encode(pageRows[^1].ExpiryDate, pageRows[^1].Id)
            : null;

        return new BatchPageDto(
            pageRows.Select(b => b.ToDto(today)).ToList(),
            query.PageSize,
            hasNextPage,
            nextCursor);
    }
}
