using Microsoft.AspNetCore.Mvc;

namespace Shelfwise.Catalog.Presentation.Idempotency;

/// <summary>Marks a POST action that requires an Idempotency-Key (rest-and-error-catalog.md, section 2).</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class IdempotentAttribute : TypeFilterAttribute
{
    public IdempotentAttribute() : base(typeof(IdempotencyFilter))
    {
    }
}
