using Shelfwise.Catalog.Application.Abstractions;
using Shelfwise.Catalog.Application.Abstractions.Messaging;
using Shelfwise.Catalog.Application.DTOs;
using Shelfwise.Catalog.Domain.Aggregates;
using Shelfwise.Catalog.Domain.Exceptions;

namespace Shelfwise.Catalog.Application.Features.Batches.Commands;

internal sealed class RegisterBatchCommandHandler : ICommandHandler<RegisterBatchCommand, BatchDto>
{
    private readonly IBatchRepository _batchRepository;
    private readonly IClock _clock;

    public RegisterBatchCommandHandler(IBatchRepository batchRepository, IClock clock)
    {
        _batchRepository = batchRepository;
        _clock = clock;
    }

    public async Task<BatchDto> HandleAsync(RegisterBatchCommand command, CancellationToken cancellationToken = default)
    {
        var batch = ProductBatch.Register(command.ProductId, command.Quantity, command.ExpiryDate, _clock.Today);

        await _batchRepository.SaveAsync(batch, cancellationToken);
        return batch.ToDto(_clock.Today);
    }
}
