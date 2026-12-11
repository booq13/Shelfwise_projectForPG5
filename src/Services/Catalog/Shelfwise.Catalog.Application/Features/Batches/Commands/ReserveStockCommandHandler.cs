using Shelfwise.Catalog.Application.Abstractions;
using Shelfwise.Catalog.Application.Abstractions.Messaging;
using Shelfwise.Catalog.Application.DTOs;
using Shelfwise.Catalog.Domain.Aggregates;
using Shelfwise.Catalog.Domain.Exceptions;

namespace Shelfwise.Catalog.Application.Features.Batches.Commands;

internal sealed class ReserveStockCommandHandler : ICommandHandler<ReserveStockCommand, BatchDto>
{
    private readonly IBatchRepository _batchRepository;
    private readonly IClock _clock;

    public ReserveStockCommandHandler(IBatchRepository batchRepository, IClock clock)
    {
        _batchRepository = batchRepository;
        _clock = clock;
    }

    public async Task<BatchDto> HandleAsync(ReserveStockCommand command, CancellationToken cancellationToken = default)
    {
        var batch = await _batchRepository.GetByIdAsync(command.BatchId, cancellationToken)
            ?? throw new BatchNotFoundException(command.BatchId);

        batch.ReserveStock(command.OrderId, command.Quantity, _clock.Today);

        await _batchRepository.SaveAsync(batch, cancellationToken);
        return batch.ToDto(_clock.Today);
    }
}
