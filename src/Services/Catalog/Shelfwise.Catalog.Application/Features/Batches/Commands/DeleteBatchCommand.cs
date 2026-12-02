using Shelfwise.Catalog.Application.Abstractions.Messaging;

namespace Shelfwise.Catalog.Application.Features.Batches.Commands;

public sealed record DeleteBatchCommand(Guid BatchId) : ICommand<bool>;
