using Shelfwise.Catalog.Application.Abstractions.Messaging;
using Shelfwise.Catalog.Application.DTOs;

namespace Shelfwise.Catalog.Application.Features.Batches.Queries;

public sealed record GetBatchByIdQuery(Guid BatchId) : IQuery<BatchDto?>;
