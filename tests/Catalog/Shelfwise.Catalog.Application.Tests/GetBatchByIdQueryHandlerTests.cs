using Moq;
using Shelfwise.Catalog.Application.Abstractions;
using Shelfwise.Catalog.Application.Features.Batches.Commands;
using Shelfwise.Catalog.Application.Features.Batches.Queries;
using Shelfwise.Catalog.Domain.Aggregates;
using Shelfwise.Catalog.Domain.Exceptions;

namespace Shelfwise.Catalog.Application.Tests;

public class GetBatchByIdQueryHandlerTests
{
    private static readonly DateOnly Today = new(2026, 11, 4);

    private readonly Mock<IBatchRepository> _repositoryMock = new();
    private readonly GetBatchByIdQueryHandler _sut;

    public GetBatchByIdQueryHandlerTests()
    {
        _sut = new GetBatchByIdQueryHandler(_repositoryMock.Object);
    }

    [Fact]
    public async Task GetBatchById_WhenBatchDoesNotExist_ReturnsNull()
    {
        var missingBatchId = Guid.NewGuid();
        _repositoryMock
            .Setup(r => r.GetByIdReadOnlyAsync(missingBatchId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ProductBatch?)null);

        var result = await _sut.HandleAsync(new GetBatchByIdQuery(missingBatchId));

        Assert.Null(result);
    }

    [Fact]
    public async Task GetBatchById_UsesGetByIdReadOnlyAsync_NeverGetByIdAsync()
    {
        var batch = ProductBatch.Register(Guid.NewGuid(), 30, Today.AddDays(5), Today);
        _repositoryMock
            .Setup(r => r.GetByIdReadOnlyAsync(batch.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(batch);

        var result = await _sut.HandleAsync(new GetBatchByIdQuery(batch.Id));

        Assert.NotNull(result);
        Assert.Equal(batch.Id, result.BatchId);
        Assert.Equal(30, result.AvailableQuantity);
        _repositoryMock.Verify(
            r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
