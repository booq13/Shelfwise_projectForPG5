using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Shelfwise.Catalog.Application.Abstractions;
using Shelfwise.Catalog.Application.Abstractions.Messaging;
using Shelfwise.Catalog.Application.DTOs;
using Shelfwise.Catalog.Application.Features.Batches;
using Shelfwise.Catalog.Application.Features.Batches.Commands;
using Shelfwise.Catalog.Application.Features.Batches.Queries;
using Shelfwise.Catalog.Domain.Exceptions;
using Shelfwise.Catalog.Presentation.Contracts;
using Shelfwise.Catalog.Presentation.Idempotency;

namespace Shelfwise.Catalog.Presentation.Controllers;

/// <summary>
/// Endpoints and schemas follow docs/contracts/openapi-catalog.yaml 1:1.
/// There is no try/catch here: DomainExceptionHandler maps every exception to application/problem+json.
/// </summary>
[ApiController]
[Route("api/v1/batches")]
public sealed class BatchesController : ControllerBase
{
    private readonly ICommandHandler<RegisterBatchCommand, BatchDto> _registerBatch;
    private readonly ICommandHandler<ReserveStockCommand, BatchDto> _reserveStock;
    private readonly ICommandHandler<DeleteBatchCommand, bool> _deleteBatch;
    private readonly IQueryHandler<GetBatchByIdQuery, BatchDto?> _getBatchById;
    private readonly IQueryHandler<ListBatchesQuery, BatchPageDto> _listBatches;

    public BatchesController(
        ICommandHandler<RegisterBatchCommand, BatchDto> registerBatch,
        ICommandHandler<ReserveStockCommand, BatchDto> reserveStock,
        ICommandHandler<DeleteBatchCommand, bool> deleteBatch,
        IQueryHandler<GetBatchByIdQuery, BatchDto?> getBatchById,
        IQueryHandler<ListBatchesQuery, BatchPageDto> listBatches)
    {
        _registerBatch = registerBatch;
        _reserveStock = reserveStock;
        _deleteBatch = deleteBatch;
        _getBatchById = getBatchById;
        _listBatches = listBatches;
    }

    // registerBatch: 201 / 400 / 409 / 422
    [HttpPost]
    [Idempotent]
    [ProducesResponseType<BatchDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<BatchDto>> RegisterBatch(
        [FromHeader(Name = IdempotencyFilter.HeaderName), Required] Guid? idempotencyKey,
        [FromBody] RegisterBatchRequest request,
        CancellationToken cancellationToken)
    {
        var batch = await _registerBatch.HandleAsync(
            new RegisterBatchCommand(request.ProductId!.Value, request.Quantity!.Value, request.ExpiryDate!.Value),
            cancellationToken);

        return Created($"/api/v1/batches/{batch.BatchId}", batch);
    }

    // listBatches: 200 / 400
    [HttpGet]
    [ProducesResponseType<BatchPageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<BatchPageDto>> ListBatches(
        [FromQuery] ListBatchesQueryParameters parameters,
        CancellationToken cancellationToken)
    {
        // The cursor was already validated by ListBatchesQueryParameters (400 on a broken cursor)
        BatchCursor.TryDecode(parameters.Cursor, out var after);

        var sort = parameters.Sort.StartsWith('-') ? BatchSortOrder.ExpiryDateDescending : BatchSortOrder.ExpiryDateAscending;

        var page = await _listBatches.HandleAsync(
            new ListBatchesQuery(
                parameters.ProductId, parameters.Status, parameters.ExpiresBefore, sort, parameters.PageSize, after),
            cancellationToken);

        return Ok(page);
    }

    // getBatch: 200 / 400 / 404
    [HttpGet("{batchId:guid}")]
    [ProducesResponseType<BatchDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<BatchDto>> GetBatch(Guid batchId, CancellationToken cancellationToken)
    {
        var batch = await _getBatchById.HandleAsync(new GetBatchByIdQuery(batchId), cancellationToken);

        return batch is null
            ? throw new BatchNotFoundException(batchId)
            : Ok(batch);
    }

    // deleteBatch: 204 / 400 / 404 / 422
    [HttpDelete("{batchId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> DeleteBatch(Guid batchId, CancellationToken cancellationToken)
    {
        await _deleteBatch.HandleAsync(new DeleteBatchCommand(batchId), cancellationToken);
        return NoContent();
    }

    // reserveStock: 200 / 400 / 404 / 409 / 422
    [HttpPost("{batchId:guid}/reservations")]
    [Idempotent]
    [ProducesResponseType<BatchDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<ActionResult<BatchDto>> ReserveStock(
        Guid batchId,
        [FromHeader(Name = IdempotencyFilter.HeaderName), Required] Guid? idempotencyKey,
        [FromBody] ReserveStockRequest request,
        CancellationToken cancellationToken)
    {
        var batch = await _reserveStock.HandleAsync(
            new ReserveStockCommand(batchId, request.OrderId!.Value, request.Quantity!.Value),
            cancellationToken);

        return Ok(batch);
    }
}
