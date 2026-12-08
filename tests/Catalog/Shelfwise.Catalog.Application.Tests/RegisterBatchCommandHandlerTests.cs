using Moq;
using Shelfwise.Catalog.Application.Abstractions;
using Shelfwise.Catalog.Application.Features.Batches.Commands;
using Shelfwise.Catalog.Application.Features.Batches.Queries;
using Shelfwise.Catalog.Domain.Aggregates;
using Shelfwise.Catalog.Domain.Exceptions;

namespace Shelfwise.Catalog.Application.Tests;

public class RegisterBatchCommandHandlerTests
{
    private static readonly DateOnly Today = new(2026, 11, 4);

    private readonly Mock<IBatchRepository> _repositoryMock = new();
    private readonly Mock<IClock> _clockMock = new();
    private readonly RegisterBatchCommandHandler _sut;

    public RegisterBatchCommandHandlerTests()
    {
        _clockMock.Setup(c => c.Today).Returns(Today);
        _sut = new RegisterBatchCommandHandler(_repositoryMock.Object, _clockMock.Object);
    }

    [Fact]
    public async Task RegisterBatch_WhenValidData_SavesBatchAndReturnsDto()
    {
        var productId = Guid.NewGuid();
        var expiryDate = Today.AddDays(7);

        var result = await _sut.HandleAsync(new RegisterBatchCommand(productId, 40, expiryDate));

        Assert.NotEqual(Guid.Empty, result.BatchId);
        Assert.Equal(productId, result.ProductId);
        Assert.Equal(expiryDate, result.ExpiryDate);
        Assert.Equal(40, result.AvailableQuantity);
        _repositoryMock.Verify(
            r => r.SaveAsync(
                It.Is<ProductBatch>(b => b.ProductId == productId && b.DeliveredQuantity == 40),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task RegisterBatch_WhenExpiryDateInThePast_ThrowsAndNeverSaves()
    {
        var ex = await Assert.ThrowsAsync<InvalidExpiryDateException>(
            () => _sut.HandleAsync(new RegisterBatchCommand(Guid.NewGuid(), 10, Today.AddDays(-1))));

        Assert.Equal("batch.invalid_expiry_date", ex.Code);
        _repositoryMock.Verify(
            r => r.SaveAsync(It.IsAny<ProductBatch>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
