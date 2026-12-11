using System.ComponentModel.DataAnnotations;

namespace Shelfwise.Catalog.Presentation.Contracts;

/// <summary>Rejects <see cref="Guid.Empty"/>; a missing (null) value is reported by [Required].</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class NotEmptyGuidAttribute : ValidationAttribute
{
    public NotEmptyGuidAttribute() : base("The value must not be an empty UUID.")
    {
    }

    public override bool IsValid(object? value) => value is null || value is Guid guid && guid != Guid.Empty;
}
