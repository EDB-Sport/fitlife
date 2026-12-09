using Microsoft.AspNetCore.Diagnostics;
using TrainingService.Domain;

namespace TrainingService.Api;

/// <summary>The one mapping of a refused save to HTTP: 409 problem details with <c>code: ConcurrentChange</c>, never a 500.</summary>
public sealed class ConcurrentChangeExceptionHandler : IExceptionHandler
{
    /// <summary>What went wrong, for a person.</summary>
    public const string Title = "Another request changed it at the same time. Try again.";

    /// <inheritdoc />
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not ConcurrencyConflictException)
        {
            return false;
        }

        var code = new Dictionary<string, object?>(StringComparer.Ordinal) { [TrainingProblems.CodeExtension] = TrainingProblems.ConcurrentChange };
        await TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: Title, extensions: code)
            .ExecuteAsync(httpContext)
            .ConfigureAwait(false);
        return true;
    }
}
