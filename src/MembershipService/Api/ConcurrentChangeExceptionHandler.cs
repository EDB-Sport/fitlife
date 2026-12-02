using MembershipService.Domain;
using Microsoft.AspNetCore.Diagnostics;

namespace MembershipService.Api;

/// <summary>
/// The one mapping of a refused save to HTTP (#945, as Booking's #245): 409 problem details with <c>code: ConcurrentChange</c>,
/// never a 500. Any endpoint that lets <see cref="ConcurrencyConflictException"/> through gets it.
/// </summary>
internal sealed class ConcurrentChangeExceptionHandler : IExceptionHandler
{
    /// <summary>The problem code.</summary>
    public const string Code = "ConcurrentChange";

    /// <summary>What went wrong, for a person.</summary>
    public const string Title = "The membership changed at the same time. Try again.";

    /// <summary>
    /// The status of an exception no handler took: a request the framework couldn't read, such as a malformed date, keeps its
    /// own (400); anything else is 500.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <returns>The status code.</returns>
    public static int StatusCodeOf(Exception exception)
    {
        if (exception is BadHttpRequestException badRequest)
        {
            return badRequest.StatusCode;
        }

        return StatusCodes.Status500InternalServerError;
    }

    /// <inheritdoc />
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not ConcurrencyConflictException)
        {
            return false;
        }

        var code = new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = Code };
        await TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: Title, extensions: code)
            .ExecuteAsync(httpContext)
            .ConfigureAwait(false);
        return true;
    }
}
