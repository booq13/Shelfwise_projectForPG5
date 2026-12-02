using Moq;
using Shelfwise.Catalog.Application.Abstractions;
using Shelfwise.Catalog.Application.Features.Batches.Commands;
using Shelfwise.Catalog.Application.Features.Batches.Queries;
using Shelfwise.Catalog.Domain.Aggregates;
using Shelfwise.Catalog.Domain.Exceptions;

namespace Shelfwise.Catalog.Application.Tests;

public class GetAllBatchesQueryHandlerTests
{
    private static readonly DateOnly Today = new(2026, 11, 4);

    private readonly Mock<IBatchRepository> _repositoryMock = new();
    private readonly GetAllBatchesQueryHandler _sut;

    public GetAllBatchesQueryHandlerTests()
    {
        _sut = new GetAllBatchesQueryHandler(_repositoryMock.Object);
    }

    [Fact]
    public async Task GetAllBatches_ReturnsAllBatchesAsDtos()
    {
        var first = ProductBatch.Register(Guid.NewGuid(), 10, Today.AddDays(5), Today);
        var second = ProductBatch.Register(Guid.NewGuid(), 20, Today.AddDays(9), Today);
        _repositoryMock
            .Setup(r => r.GetAllAsync(null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ProductBatch> { first, second });

        var result = await _sut.HandleAsync(new GetAllBatchesQuery(null));

        Assert.Equal(2, result.Count);
        Assert.Contains(result, b => b.BatchId == first.Id && b.AvailableQuantity == 10);
        Assert.Contains(result, b => b.BatchId == second.Id && b.AvailableQuantity == 20);
    }

    [Fact]
    public async Task GetAllBatches_WhenProductIdGiven_PassesFilterToRepository()
    {
        var productId = Guid.NewGuid();
        _repositoryMock
            .Setup(r => r.GetAllAsync(productId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ProductBatch>());

        await _sut.HandleAsync(new GetAllBatchesQuery(productId));

        _repositoryMock.Verify(r => r.GetAllAsync(productId, It.IsAny<CancellationToken>()), Times.Once);
    }
}
