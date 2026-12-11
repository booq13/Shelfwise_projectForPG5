namespace Shelfwise.Catalog.Presentation.ErrorHandling;

/// <summary>Turns model-state keys into the field names of the contract (camelCase, header name as is).</summary>
internal static class ErrorFieldName
{
    public static string Normalize(string modelStateKey)
    {
        if (string.Equals(modelStateKey, "idempotencyKey", StringComparison.OrdinalIgnoreCase))
            return "Idempotency-Key";

        var segments = modelStateKey
            .Split('.')
            .Select(segment => segment.Length == 0 || segment[0] == '$' || segment.Contains('-')
                ? segment
                : char.ToLowerInvariant(segment[0]) + segment[1..]);

        return string.Join('.', segments);
    }
}
