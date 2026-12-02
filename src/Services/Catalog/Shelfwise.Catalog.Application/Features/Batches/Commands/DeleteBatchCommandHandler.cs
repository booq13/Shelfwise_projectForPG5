using Shelfwise.Catalog.Application.Abstractions;
using Shelfwise.Catalog.Application.Abstractions.Messaging;
using Shelfwise.Catalog.Application.DTOs;
using Shelfwise.Catalog.Domain.Aggregates;
using Shelfwise.Catalog.Domain.Exceptions;

namespace Shelfwise.Catalog.Application.Features.Batches.Commands;

internal sealed class DeleteBatchCommandHandler : ICommandHandler<DeleteBatchCommand, bool>
{
    private readonly IBatchRepository _batchRepository;

    public DeleteBatchCommandHandler(IBatchRepository batchRepository)
    {
        _batchRepository = batchRepository;
    }

    public async Task<bool> HandleAsync(DeleteBatchCommand command, CancellationToken cancellationToken = default)
    {
        var batch = await _batchRepository.GetByIdAsync(command.BatchId, cancellationToken)
            ?? throw new BatchNotFoundException(command.BatchId);

        batch.EnsureCanBeDeleted();

        await _batchRepository.DeleteAsync(batch, cancellationToken);
        return true;
    }
}
