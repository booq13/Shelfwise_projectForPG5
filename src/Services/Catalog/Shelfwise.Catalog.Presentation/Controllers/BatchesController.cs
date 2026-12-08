using Microsoft.AspNetCore.Mvc;
using Shelfwise.Catalog.Application.Abstractions.Messaging;
using Shelfwise.Catalog.Application.DTOs;
using Shelfwise.Catalog.Application.Features.Batches.Commands;
using Shelfwise.Catalog.Application.Features.Batches.Queries;
using Shelfwise.Catalog.Domain.Exceptions;
using Shelfwise.Catalog.Presentation.Contracts;

namespace Shelfwise.Catalog.Presentation.Controllers;

[ApiController]
[Route("api/v1/batches")]
public sealed class BatchesController : ControllerBase
{
    private readonly ICommandHandler<RegisterBatchCommand, BatchDto> _registerBatch;
    private readonly ICommandHandler<ReserveStockCommand, BatchDto> _reserveStock;
    private readonly ICommandHandler<DeleteBatchCommand, bool> _deleteBatch;
    private readonly IQueryHandler<GetBatchByIdQuery, BatchDto?> _getBatchById;
    private readonly IQueryHandler<GetAllBatchesQuery, IReadOnlyList<BatchDto>> _getAllBatches;

    public BatchesController(
        ICommandHandler<RegisterBatchCommand, BatchDto> registerBatch,
        ICommandHandler<ReserveStockCommand, BatchDto> reserveStock,
        ICommandHandler<DeleteBatchCommand, bool> deleteBatch,
        IQueryHandler<GetBatchByIdQuery, BatchDto?> getBatchById,
        IQueryHandler<GetAllBatchesQuery, IReadOnlyList<BatchDto>> getAllBatches)
    {
        _registerBatch = registerBatch;
        _reserveStock = reserveStock;
        _deleteBatch = deleteBatch;
        _getBatchById = getBatchById;
        _getAllBatches = getAllBatches;
    }

    // Command: Register batch -> 201 Created
    [HttpPost]
    public async Task<ActionResult<BatchDto>> RegisterBatch(
        [FromBody] RegisterBatchRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var batch = await _registerBatch.HandleAsync(
                new RegisterBatchCommand(request.ProductId, request.Quantity, request.ExpiryDate),
                cancellationToken);

            return CreatedAtAction(nameof(GetBatch), new { batchId = batch.BatchId }, batch);
        }
        catch (DomainException ex)
        {
            return MapDomainException(ex);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { code = "validation.invalid_argument", message = ex.Message });
        }
    }

    // Query: Available stock per batch -> 200 / 404
    [HttpGet("{batchId:guid}")]
    public async Task<ActionResult<BatchDto>> GetBatch(Guid batchId, CancellationToken cancellationToken)
    {
        var batch = await _getBatchById.HandleAsync(new GetBatchByIdQuery(batchId), cancellationToken);
        if (batch is null)
        {
            return NotFound(new { code = "batch.not_found", message = $"Batch '{batchId}' was not found." });
        }

        return Ok(batch);
    }

    // Query: list of batches (optionally by product, earliest expiry first) -> 200
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<BatchDto>>> GetBatches(
        [FromQuery] Guid? productId,
        CancellationToken cancellationToken)
    {
        var batches = await _getAllBatches.HandleAsync(new GetAllBatchesQuery(productId), cancellationToken);
        return Ok(batches);
    }

    // Command: delete a batch -> 204 / 404 / 422
    [HttpDelete("{batchId:guid}")]
    public async Task<IActionResult> DeleteBatch(Guid batchId, CancellationToken cancellationToken)
    {
        try
        {
            await _deleteBatch.HandleAsync(new DeleteBatchCommand(batchId), cancellationToken);
            return NoContent();
        }
        catch (DomainException ex)
        {
            return MapDomainException(ex);
        }
    }

    // Command: Reserve stock -> 200 / 400 / 404 / 422
    [HttpPost("{batchId:guid}/reservations")]
    public async Task<ActionResult<BatchDto>> ReserveStock(
        Guid batchId,
        [FromBody] ReserveStockRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var batch = await _reserveStock.HandleAsync(
                new ReserveStockCommand(batchId, request.OrderId, request.Quantity),
                cancellationToken);

            return Ok(batch);
        }
        catch (DomainException ex)
        {
            return MapDomainException(ex);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { code = "validation.invalid_argument", message = ex.Message });
        }
    }

    // Domain exception -> HTTP status code (this mapping belongs only to Presentation)
    private ActionResult MapDomainException(DomainException ex) => ex switch
    {
        BatchNotFoundException => NotFound(new { code = ex.Code, message = ex.Message }),

        InvalidQuantityException =>
            BadRequest(new { code = ex.Code, message = ex.Message }),

        InvalidExpiryDateException =>
            UnprocessableEntity(new { code = ex.Code, message = ex.Message }),

        InsufficientStockException stockEx => UnprocessableEntity(new
        {
            code = stockEx.Code,
            message = stockEx.Message,
            requestedQuantity = stockEx.RequestedQuantity,
            availableQuantity = stockEx.AvailableQuantity
        }),

        BatchExpiredException expiredEx => UnprocessableEntity(new
        {
            code = expiredEx.Code,
            message = expiredEx.Message,
            expiryDate = expiredEx.ExpiryDate
        }),

        BatchHasReservationsException reservationsEx => UnprocessableEntity(new
        {
            code = reservationsEx.Code,
            message = reservationsEx.Message,
            reservationCount = reservationsEx.ReservationCount
        }),

        _ => UnprocessableEntity(new { code = ex.Code, message = ex.Message })
    };
}
