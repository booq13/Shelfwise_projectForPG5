using Moq;
using Shelfwise.Catalog.Application.Abstractions;
using Shelfwise.Catalog.Application.Features.Batches.Commands;
using Shelfwise.Catalog.Application.Features.Batches.Queries;
using Shelfwise.Catalog.Domain.Aggregates;
using Shelfwise.Catalog.Domain.Exceptions;

namespace Shelfwise.Catalog.Application.Tests;

public class DeleteBatchCommandHandlerTests
{
    private static readonly DateOnly Today = new(2026, 11, 4);

    private readonly Mock<IBatchRepository> _repositoryMock = new();
    private readonly DeleteBatchCommandHandler _sut;

    public DeleteBatchCommandHandlerTests()
    {
        _sut = new DeleteBatchCommandHandler(_repositoryMock.Object);
    }

    private ProductBatch GivenExistingBatch()
    {
        var batch = ProductBatch.Register(Guid.NewGuid(), 100, Today.AddDays(10), Today);
        _repositoryMock
            .Setup(r => r.GetByIdAsync(batch.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(batch);
        return batch;
    }

    private void VerifyNeverDeleted() =>
        _repositoryMock.Verify(
            r => r.DeleteAsync(It.IsAny<ProductBatch>(), It.IsAny<CancellationToken>()), Times.Never);

    [Fact]
    public async Task DeleteBatch_WhenBatchExists_DeletesIt()
    {
        var batch = GivenExistingBatch();

        await _sut.HandleAsync(new DeleteBatchCommand(batch.Id));

        _repositoryMock.Verify(r => r.DeleteAsync(batch, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteBatch_WhenBatchDoesNotExist_ThrowsBatchNotFoundAndNeverDeletes()
    {
        var missingBatchId = Guid.NewGuid();
        _repositoryMock
            .Setup(r => r.GetByIdAsync(missingBatchId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ProductBatch?)null);

        var ex = await Assert.ThrowsAsync<BatchNotFoundException>(
            () => _sut.HandleAsync(new DeleteBatchCommand(missingBatchId)));

        Assert.Equal(missingBatchId, ex.BatchId);
        VerifyNeverDeleted();
    }

    [Fact]
    public async Task DeleteBatch_WhenBatchHasReservations_ThrowsAndNeverDeletes()
    {
        var batch = GivenExistingBatch();
        batch.ReserveStock(Guid.NewGuid(), 5, Today);

        var ex = await Assert.ThrowsAsync<BatchHasReservationsException>(
            () => _sut.HandleAsync(new DeleteBatchCommand(batch.Id)));

        Assert.Equal("batch.has_reservations", ex.Code);
        Assert.Equal(1, ex.ReservationCount);
        VerifyNeverDeleted();
    }
}
