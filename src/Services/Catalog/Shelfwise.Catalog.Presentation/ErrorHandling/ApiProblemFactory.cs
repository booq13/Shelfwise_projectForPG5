using System.Data.Common;
using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Shelfwise.Catalog.Domain.Exceptions;

namespace Shelfwise.Catalog.Presentation.ErrorHandling;

/// <summary>Builds RFC 9457 problem details exactly as described in rest-and-error-catalog.md, section 3.</summary>
internal static class ApiProblemFactory
{
    public const string ContentType = "application/problem+json";

    public static ProblemDetails Create(
        HttpContext httpContext,
        string errorCode,
        string? detail = null,
        IDictionary<string, string[]>? errors = null)
    {
        var entry = ProblemDetailsCatalog.Get(errorCode);

        var problem = new ProblemDetails
        {
            Type = $"https://shelfwise.local/errors/{errorCode}",
            Title = entry.Title,
            Status = entry.Status,
            Detail = entry.FixedDetail ?? detail,
            Instance = httpContext.Request.Path.Value
        };

        problem.Extensions["errorCode"] = errorCode;
        problem.Extensions["traceId"] = Activity.Current?.Id ?? httpContext.TraceIdentifier;

        if (errors is not null)
            problem.Extensions["errors"] = errors;

        return problem;
    }

    public static ProblemDetails ContractViolation(HttpContext httpContext, IDictionary<string, string[]> errors) =>
        Create(httpContext, ProblemDetailsCatalog.ContractViolation, errors: errors);

    /// <summary>Maps any exception: DomainException by its code, database failures to 503, everything else to 500.</summary>
    public static ProblemDetails ForException(HttpContext httpContext, Exception exception, ILogger logger)
    {
        if (exception is DomainException domainException)
        {
            if (ProblemDetailsCatalog.TryGet(domainException.Code, out _))
                return Create(httpContext, domainException.Code, domainException.Message);

            logger.LogError(exception, "DomainException with unmapped error code {ErrorCode}", domainException.Code);
            return Create(httpContext, ProblemDetailsCatalog.Unexpected);
        }

        if (exception is DbException or TimeoutException)
        {
            logger.LogError(exception, "Catalog database is not available");
            return Create(httpContext, ProblemDetailsCatalog.Unavailable);
        }

        // The stack trace goes to the log only, never to the response
        logger.LogError(exception, "Unhandled exception");
        return Create(httpContext, ProblemDetailsCatalog.Unexpected);
    }
}
