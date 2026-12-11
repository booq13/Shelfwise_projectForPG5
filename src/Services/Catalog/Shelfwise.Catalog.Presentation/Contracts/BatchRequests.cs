using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Shelfwise.Catalog.Presentation.Contracts;

// Nullable value types make a missing field detectable by [Required];
// Disallow = "additionalProperties: false" of the OpenAPI schema.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RegisterBatchRequest
{
    [Required, NotEmptyGuid]
    public Guid? ProductId { get; init; }

    [Required, Range(1, int.MaxValue)]
    public int? Quantity { get; init; }

    [Required]
    public DateOnly? ExpiryDate { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReserveStockRequest
{
    [Required, NotEmptyGuid]
    public Guid? OrderId { get; init; }

    [Required, Range(1, int.MaxValue)]
    public int? Quantity { get; init; }
}
