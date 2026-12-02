using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;

namespace FitLife.Correlation;

/// <summary>
/// Writes one line when a request has finished: method, route template, status code and elapsed milliseconds (#976).
/// The RED panels and the latency alert in deploy/compose/grafana read these fields from Loki. The route template is
/// logged and never the path, so no id from a path reaches the log. <c>/health</c> and <c>/health/live</c> are left out.
/// Register it after <see cref="CorrelationIdMiddleware"/>, so the line carries the request's correlation ID.
/// </summary>
/// <param name="next">The rest of the pipeline.</param>
/// <param name="logger">Where the line goes.</param>
/// <param name="timeProvider">The clock the request is timed with.</param>
public sealed partial class RequestLogMiddleware(RequestDelegate next, ILogger<RequestLogMiddleware> logger, TimeProvider timeProvider)
{
    /// <summary>Handles one request and logs it when it has finished, also when it ends in an exception.</summary>
    /// <param name="context">The request.</param>
    /// <returns>A task that completes when the rest of the pipeline has handled the request.</returns>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        // Read before the rest of the pipeline runs: UseExceptionHandler clears the endpoint
        string route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "(no route)";
        long started = timeProvider.GetTimestamp();
        int? failedStatus = StatusCodes.Status500InternalServerError;
        try
        {
            await next(context).ConfigureAwait(false);
            failedStatus = null;
        }
        catch (BadHttpRequestException exception)
        {
            failedStatus = exception.StatusCode;
            throw;
        }
        finally
        {
            long elapsedMs = (long)timeProvider.GetElapsedTime(started).TotalMilliseconds;
            LogRequestFinished(context.Request.Method, route, failedStatus ?? context.Response.StatusCode, elapsedMs);
        }
    }

    // The names in the template are the JSON fields in Loki (libs/nlog.config)
    [LoggerMessage(Level = LogLevel.Information, Message = "RequestFinished {Method} {Route} {StatusCode} {ElapsedMs}")]
    private partial void LogRequestFinished(string method, string route, int statusCode, long elapsedMs);
}
