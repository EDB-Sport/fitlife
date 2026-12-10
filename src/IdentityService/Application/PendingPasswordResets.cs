using System.Threading.Channels;

namespace IdentityService.Application;

/// <summary>
/// The Glemt adgangskode requests (#1097) not handled yet, in order. <c>POST /password-reset</c> adds one and answers at once;
/// <see cref="PasswordResetBackgroundService"/> makes and mails the Nulstillingslink after the answer, so the answer time doesn't
/// show whether an account has the address. Kept in memory: a request still here when the service stops is lost, and the person
/// asks again.
/// </summary>
public sealed partial class PendingPasswordResets
{
    private const int DefaultCapacity = 1000;

    private readonly Channel<CreatePasswordResetLinkCommand> _requests;
    private readonly ILogger<PendingPasswordResets> _logger;

    /// <summary>Creates an empty list with room for 1000 requests.</summary>
    /// <param name="logger">Logs a dropped request, without its address.</param>
    public PendingPasswordResets(ILogger<PendingPasswordResets> logger)
        : this(logger, DefaultCapacity)
    {
    }

    /// <summary>Creates an empty list with room for <paramref name="capacity"/> requests.</summary>
    /// <param name="logger">Logs a dropped request, without its address.</param>
    /// <param name="capacity">How many requests wait at most; one more is dropped.</param>
    public PendingPasswordResets(ILogger<PendingPasswordResets> logger, int capacity)
    {
        _logger = logger;
        _requests = Channel.CreateBounded<CreatePasswordResetLinkCommand>(
            new BoundedChannelOptions(capacity) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
    }

    /// <summary>Adds a request; when the list is full, drops it with a warning, as the answer must stay the same.</summary>
    /// <param name="command">The e-mail address.</param>
    public void Add(CreatePasswordResetLinkCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!_requests.Writer.TryWrite(command))
        {
            LogDropped();
        }
    }

    /// <summary>Reads the requests in order, waiting for the next, until <paramref name="cancellationToken"/> stops it.</summary>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <returns>The requests.</returns>
    public IAsyncEnumerable<CreatePasswordResetLinkCommand> ReadAllAsync(CancellationToken cancellationToken)
    {
        return _requests.Reader.ReadAllAsync(cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "PasswordResetDropped: too many requests are waiting")]
    private partial void LogDropped();
}
