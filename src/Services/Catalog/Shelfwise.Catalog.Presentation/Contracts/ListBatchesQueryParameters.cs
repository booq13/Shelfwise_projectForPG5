using System.ComponentModel.DataAnnotations;
using Shelfwise.Catalog.Application.DTOs;
using Shelfwise.Catalog.Application.Features.Batches;

namespace Shelfwise.Catalog.Presentation.Contracts;

/// <summary>Query string of GET /api/v1/batches (openapi-catalog.yaml, listBatches).</summary>
public sealed class ListBatchesQueryParameters : IValidatableObject
{
    public Guid? ProductId { get; init; }

    public BatchStatus? Status { get; init; }

    public DateOnly? ExpiresBefore { get; init; }

    [RegularExpression("^-?expiryDate$", ErrorMessage = "The value must be 'expiryDate' or '-expiryDate'.")]
    public string Sort { get; init; } = "expiryDate";

    [Range(1, 100, ErrorMessage = "The value must be between 1 and 100.")]
    public int PageSize { get; init; } = 20;

    [StringLength(200)]
    public string? Cursor { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Cursor is not null && !BatchCursor.TryDecode(Cursor, out _))
            yield return new ValidationResult("The cursor is not valid.", [nameof(Cursor)]);
    }
}
