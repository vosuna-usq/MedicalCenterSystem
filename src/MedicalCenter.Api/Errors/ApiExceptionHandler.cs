using MedicalCenter.Application.Abstractions;
using MedicalCenter.Application.Common;
using MedicalCenter.Domain.Common;

using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;

using Npgsql;

namespace MedicalCenter.Api.Errors;

/// <summary>
/// Turns the exceptions use cases throw on purpose into ProblemDetails responses. A <c>code</c> extension carries
/// the stable error code for clients. Anything else falls through to the default 500 handler.
/// </summary>
internal sealed partial class ApiExceptionHandler(IProblemDetailsService problemDetails, ILogger<ApiExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, title, code) = exception switch
        {
            NotFoundException e => (StatusCodes.Status404NotFound, $"{e.Resource} not found.", null),
            DomainException e => (StatusCodes.Status422UnprocessableEntity, e.Message, e.Code),
            ConflictException e => (StatusCodes.Status409Conflict, e.Message, e.Code),
            DbUpdateConcurrencyException => (
                StatusCodes.Status409Conflict,
                "The data changed while your request was being processed. Please try again.",
                "concurrency_conflict"),
            _ when IsScopeViolation(exception) => (
                StatusCodes.Status403Forbidden,
                "You cannot change data outside your location.",
                (string?)null),
            _ => (0, string.Empty, null),
        };

        if (status == 0 || httpContext.Response.HasStarted)
        {
            return false;
        }

        if (status == StatusCodes.Status403Forbidden)
        {
            // Not expected from a well-behaved client: the application filters should have stopped it first.
            LogScopeViolation(logger, exception);
        }

        httpContext.Response.StatusCode = status;
        var context = new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = { Status = status, Title = title },
        };
        if (code is not null)
        {
            context.ProblemDetails.Extensions["code"] = code;
        }

        // OI-12: the service declines when the Accept header rules out JSON (and its WriteAsync then throws), which
        // would turn a mapped 404/409/422 into a 500. Once a status is mapped, the client gets ProblemDetails anyway.
        if (!await problemDetails.TryWriteAsync(context).ConfigureAwait(false))
        {
            await httpContext.Response.WriteAsJsonAsync(
                context.ProblemDetails,
                options: null,
                contentType: "application/problem+json",
                cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>The save interceptor (ADR-0002 layer 1) or Postgres RLS (layer 2, SQLSTATE 42501) refused a write.</summary>
    private static bool IsScopeViolation(Exception exception)
    {
        for (var e = exception; e is not null; e = e.InnerException)
        {
            if (e is LocationScopeViolationException or PostgresException { SqlState: PostgresErrorCodes.InsufficientPrivilege })
            {
                return true;
            }
        }

        return false;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Write refused by location scoping")]
    private static partial void LogScopeViolation(ILogger logger, Exception exception);
}
