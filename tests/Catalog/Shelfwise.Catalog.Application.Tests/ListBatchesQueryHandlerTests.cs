using Moq;
using Shelfwise.Catalog.Application.Abstractions;
using Shelfwise.Catalog.Application.DTOs;
using Shelfwise.Catalog.Application.Features.Batches;
using Shelfwise.Catalog.Application.Features.Batches.Queries;
using Shelfwise.Catalog.Domain.Aggregates;

namespace Shelfwise.Catalog.Application.Tests;

public class ListBatchesQueryHandlerTests
{
    private static readonly DateOnly Today = new(2026, 11, 4);

    private readonly Mock<IBatchRepository> _repositoryMock = new();
    private readonly Mock<IClock> _clockMock = new();
    private readonly ListBatchesQueryHandler _sut;

    public ListBatchesQueryHandlerTests()
    {
        _clockMock.Setup(c => c.Today).Returns(Today);
        _sut = new ListBatchesQueryHandler(_repositoryMock.Object, _clockMock.Object);
    }

    private static ListBatchesQuery QueryWithPageSize(int pageSize, Guid? productId = null) =>
        new(productId, null, null, BatchSortOrder.ExpiryDateAscending, pageSize, null);

    private void GivenRepositoryReturns(params ProductBatch[] batches) =>
        _repositoryMock
            .Setup(r => r.ListAsync(It.IsAny<BatchListCriteria>(), Today, It.IsAny<CancellationToken>()))
            .ReturnsAsync(batches);

    [Fact]
    public async Task ListBatches_WhenFewerRowsThanPageSize_ReturnsLastPageWithoutCursor()
    {
        var first = ProductBatch.Register(Guid.NewGuid(), 10, Today.AddDays(5), Today);
        var second = ProductBatch.Register(Guid.NewGuid(), 20, Today.AddDays(9), Today);
        GivenRepositoryReturns(first, second);

        var page = await _sut.HandleAsync(QueryWithPageSize(5));

        Assert.Equal(2, page.Items.Count);
        Assert.Equal(5, page.PageSize);
        Assert.False(page.HasNextPage);
        Assert.Null(page.NextCursor);
        Assert.Contains(page.Items, b => b.BatchId == first.Id && b.AvailableQuantity == 10 && b.Status == BatchStatus.Active);
    }

    [Fact]
    public async Task ListBatches_WhenOneExtraRowExists_ReturnsPageSizeItemsAndCursorOfLastItem()
    {
        var first = ProductBatch.Register(Guid.NewGuid(), 10, Today.AddDays(5), Today);
        var second = ProductBatch.Register(Guid.NewGuid(), 20, Today.AddDays(9), Today);
        var extra = ProductBatch.Register(Guid.NewGuid(), 30, Today.AddDays(12), Today);
        GivenRepositoryReturns(first, second, extra);

        var page = await _sut.HandleAsync(QueryWithPageSize(2));

        Assert.Equal([first.Id, second.Id], page.Items.Select(b => b.BatchId));
        Assert.True(page.HasNextPage);
        Assert.Equal(BatchCursor.Encode(second.ExpiryDate, second.Id), page.NextCursor);
        Assert.True(BatchCursor.TryDecode(page.NextCursor, out var position));
        Assert.Equal(new BatchCursorPosition(second.ExpiryDate, second.Id), position);
    }

    [Fact]
    public async Task ListBatches_AsksRepositoryForPageSizePlusOneRowsWithTheGivenFilters()
    {
        var productId = Guid.NewGuid();
        GivenRepositoryReturns();

        await _sut.HandleAsync(QueryWithPageSize(7, productId));

        _repositoryMock.Verify(
            r => r.ListAsync(
                It.Is<BatchListCriteria>(c => c.ProductId == productId && c.Take == 8 && c.After == null),
                Today,
                It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
