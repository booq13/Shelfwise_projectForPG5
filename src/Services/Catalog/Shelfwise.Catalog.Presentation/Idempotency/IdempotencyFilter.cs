using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Options;
using Shelfwise.Catalog.Application.Abstractions;
using Shelfwise.Catalog.Domain.Exceptions;
using Shelfwise.Catalog.Presentation.ErrorHandling;

namespace Shelfwise.Catalog.Presentation.Idempotency;

/// <summary>
/// Idempotency-Key on the server, four paths from rest-and-error-catalog.md section 2:
/// 1 first call, 2 replay of a Completed record, 3 InProgress -> 409, 4 other payload -> 422.
/// </summary>
internal sealed class IdempotencyFilter : IAsyncActionFilter
{
    public const string HeaderName = "Idempotency-Key";
    public const string ReplayedHeaderName = "Idempotent-Replayed";

    private readonly IIdempotencyStore _store;
    private readonly JsonSerializerOptions _jsonOptions;
    private readonly ILogger<IdempotencyFilter> _logger;

    public IdempotencyFilter(
        IIdempotencyStore store,
        IOptions<Microsoft.AspNetCore.Mvc.JsonOptions> jsonOptions,
        ILogger<IdempotencyFilter> logger)
    {
        _store = store;
        _jsonOptions = jsonOptions.Value.JsonSerializerOptions;
        _logger = logger;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var httpContext = context.HttpContext;
        var cancellationToken = httpContext.RequestAborted;

        if (!Guid.TryParse(httpContext.Request.Headers[HeaderName].ToString(), out var key) || key == Guid.Empty)
        {
            var errors = new Dictionary<string, string[]>
            {
                [HeaderName] = ["The Idempotency-Key header is required and must be a non-empty UUID."]
            };
            context.Result = ProblemResult(ApiProblemFactory.ContractViolation(httpContext, errors));
            return;
        }

        var path = httpContext.Request.Path.Value ?? string.Empty;
        var payloadHash = CanonicalJson.Hash(FindRequestBody(context));

        var acquired = await _store.TryAcquireAsync(key, path, payloadHash, cancellationToken);

        switch (acquired.Outcome)
        {
            case IdempotencyOutcome.Replay:
                context.Result = BuildReplay(httpContext, acquired);
                return;

            case IdempotencyOutcome.InProgress:
                httpContext.Response.Headers.RetryAfter = "2";
                context.Result = ProblemResult(
                    ApiProblemFactory.Create(httpContext, ProblemDetailsCatalog.RequestInProgress));
                return;

            case IdempotencyOutcome.PayloadMismatch:
                context.Result = ProblemResult(
                    ApiProblemFactory.Create(httpContext, ProblemDetailsCatalog.PayloadMismatch));
                return;
        }

        // Path 1: the aggregate change and the Completed record commit in ONE transaction
        ActionExecutedContext executed;
        await using (var transaction = await _store.BeginTransactionAsync(cancellationToken))
        {
            executed = await next();

            if (executed.Exception is null && executed.Result is ObjectResult { StatusCode: < 400 } success)
            {
                await _store.CompleteAsync(
                    key, path, success.StatusCode!.Value, JsonSerializer.Serialize(success.Value, _jsonOptions), cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return;
            }
        } // not committed -> rolled back, change tracker cleared

        if (executed.Exception is DomainException domainException)
        {
            // Business error: saved as Completed as well, a retry gets the same answer
            var problem = ApiProblemFactory.ForException(httpContext, domainException, _logger);
            await _store.CompleteAsync(
                key, path, problem.Status!.Value, JsonSerializer.Serialize(problem, _jsonOptions), cancellationToken);

            executed.Result = ProblemResult(problem);
            executed.ExceptionHandled = true;
            return;
        }

        // 5xx or unexpected exception: remove the InProgress record so the retry can run the command again
        await ReleaseQuietlyAsync(key, path);
    }

    private static object FindRequestBody(ActionExecutingContext context)
    {
        var bodyParameter = ((ControllerActionDescriptor)context.ActionDescriptor).Parameters
            .First(p => p.BindingInfo?.BindingSource == BindingSource.Body);

        return context.ActionArguments[bodyParameter.Name]
            ?? throw new InvalidOperationException("The request body is missing.");
    }

    private static ObjectResult ProblemResult(ProblemDetails problem) =>
        new(problem)
        {
            StatusCode = problem.Status,
            ContentTypes = { ApiProblemFactory.ContentType }
        };

    private static ContentResult BuildReplay(HttpContext httpContext, IdempotencyAcquireResult saved)
    {
        var status = saved.ResponseStatusCode ?? StatusCodes.Status200OK;
        httpContext.Response.Headers[ReplayedHeaderName] = "true";

        if (status == StatusCodes.Status201Created)
        {
            using var document = JsonDocument.Parse(saved.ResponseBodyJson!);
            var batchId = document.RootElement.GetProperty("batchId").GetGuid();
            httpContext.Response.Headers.Location = $"/api/v1/batches/{batchId}";
        }

        return new ContentResult
        {
            StatusCode = status,
            Content = saved.ResponseBodyJson,
            ContentType = status >= 400 ? ApiProblemFactory.ContentType : "application/json"
        };
    }

    private async Task ReleaseQuietlyAsync(Guid key, string path)
    {
        try
        {
            await _store.ReleaseAsync(key, path, CancellationToken.None);
        }
        catch (Exception ex)
        {
            // The record becomes stale after 30 s and can be taken over
            _logger.LogError(ex, "Could not remove the InProgress idempotency record ({Key}, {Path})", key, path);
        }
    }
}
