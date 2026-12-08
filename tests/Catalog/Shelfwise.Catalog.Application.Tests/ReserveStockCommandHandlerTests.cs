using Moq;
using Shelfwise.Catalog.Application.Abstractions;
using Shelfwise.Catalog.Application.Features.Batches.Commands;
using Shelfwise.Catalog.Application.Features.Batches.Queries;
using Shelfwise.Catalog.Domain.Aggregates;
using Shelfwise.Catalog.Domain.Exceptions;

namespace Shelfwise.Catalog.Application.Tests;

public class ReserveStockCommandHandlerTests
{
    private static readonly DateOnly Today = new(2026, 11, 4);

    private readonly Mock<IBatchRepository> _repositoryMock = new();
    private readonly Mock<IClock> _clockMock = new();
    private readonly ReserveStockCommandHandler _sut;

    public ReserveStockCommandHandlerTests()
    {
        _clockMock.Setup(c => c.Today).Returns(Today);
        _sut = new ReserveStockCommandHandler(_repositoryMock.Object, _clockMock.Object);
    }

    private ProductBatch GivenExistingBatch(int quantity = 100)
    {
        var batch = ProductBatch.Register(Guid.NewGuid(), quantity, Today.AddDays(10), Today);
        _repositoryMock
            .Setup(r => r.GetByIdAsync(batch.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(batch);
        return batch;
    }

    private void VerifyNeverSaved() =>
        _repositoryMock.Verify(
            r => r.SaveAsync(It.IsAny<ProductBatch>(), It.IsAny<CancellationToken>()), Times.Never);

    [Fact]
    public async Task ReserveStock_WhenBatchExists_ReservesStockAndSaves()
    {
        var batch = GivenExistingBatch(quantity: 100);
        var orderId = Guid.NewGuid();

        var result = await _sut.HandleAsync(new ReserveStockCommand(batch.Id, orderId, 25));

        Assert.Equal(25, result.ReservedQuantity);
        Assert.Equal(75, result.AvailableQuantity);
        var reservation = Assert.Single(result.Reservations);
        Assert.Equal(orderId, reservation.OrderId);
        _repositoryMock.Verify(r => r.SaveAsync(batch, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ReserveStock_WhenBatchDoesNotExist_ThrowsBatchNotFoundAndNeverSaves()
    {
        var missingBatchId = Guid.NewGuid();
        _repositoryMock
            .Setup(r => r.GetByIdAsync(missingBatchId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ProductBatch?)null);

        var ex = await Assert.ThrowsAsync<BatchNotFoundException>(
            () => _sut.HandleAsync(new ReserveStockCommand(missingBatchId, Guid.NewGuid(), 5)));

        Assert.Equal("batch.not_found", ex.Code);
        Assert.Equal(missingBatchId, ex.BatchId);
        VerifyNeverSaved();
    }

    [Fact]
    public async Task ReserveStock_WhenInsufficientStock_PropagatesExceptionAndNeverSaves()
    {
        var batch = GivenExistingBatch(quantity: 3);

        var ex = await Assert.ThrowsAsync<InsufficientStockException>(
            () => _sut.HandleAsync(new ReserveStockCommand(batch.Id, Guid.NewGuid(), 10)));

        Assert.Equal("batch.insufficient_stock", ex.Code);
        Assert.Empty(batch.Reservations);
        Assert.Equal(3, batch.AvailableQuantity);
        VerifyNeverSaved();
    }

    [Fact]
    public async Task ReserveStock_UsesTodayFromClock_SoExpiredBatchIsRejected()
    {
        var batch = GivenExistingBatch();
        _clockMock.Setup(c => c.Today).Returns(Today.AddDays(11));

        var ex = await Assert.ThrowsAsync<BatchExpiredException>(
            () => _sut.HandleAsync(new ReserveStockCommand(batch.Id, Guid.NewGuid(), 1)));

        Assert.Equal("batch.expired", ex.Code);
        Assert.Empty(batch.Reservations);
        Assert.Equal(100, batch.AvailableQuantity);
        VerifyNeverSaved();
    }
}
