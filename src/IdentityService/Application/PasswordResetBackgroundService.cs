namespace IdentityService.Application;

/// <summary>
/// Handles the requests in <see cref="PendingPasswordResets"/> in order, after their answer (#1097): each with
/// <see cref="CreatePasswordResetLinkHandler"/> in its own scope. A request that fails (e.g. the database is down) is logged,
/// without its address, and the next is still handled.
/// </summary>
public sealed partial class PasswordResetBackgroundService : BackgroundService
{
    private readonly PendingPasswordResets _pending;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<PasswordResetBackgroundService> _logger;

    /// <summary>Creates the service.</summary>
    /// <param name="pending">The requests to handle.</param>
    /// <param name="scopes">Makes a scope per request, for the scoped handler.</param>
    /// <param name="logger">Logs a failed request, without its address.</param>
    public PasswordResetBackgroundService(PendingPasswordResets pending, IServiceScopeFactory scopes, ILogger<PasswordResetBackgroundService> logger)
    {
        _pending = pending;
        _scopes = scopes;
        _logger = logger;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (CreatePasswordResetLinkCommand command in _pending.ReadAllAsync(stoppingToken).ConfigureAwait(false))
        {
            AsyncServiceScope scope = _scopes.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                try
                {
                    await scope.ServiceProvider.GetRequiredService<CreatePasswordResetLinkHandler>().HandleAsync(command, stoppingToken).ConfigureAwait(false);
                }
#pragma warning disable CA1031 // #1097: one failed request must not stop the handling of the next
                catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
                {
                    LogRequestFailed(exception);
                }
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "PasswordResetFailed: the request could not be handled")]
    private partial void LogRequestFailed(Exception exception);
}
