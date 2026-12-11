using Shelfwise.Catalog.Application.Abstractions;
using Shelfwise.Catalog.Application.Abstractions.Messaging;
using Shelfwise.Catalog.Application.DTOs;

namespace Shelfwise.Catalog.Application.Features.Batches.Queries;

public sealed record ListBatchesQuery(
    Guid? ProductId,
    BatchStatus? Status,
    DateOnly? ExpiresBefore,
    BatchSortOrder Sort,
    int PageSize,
    BatchCursorPosition? After) : IQuery<BatchPageDto>;
