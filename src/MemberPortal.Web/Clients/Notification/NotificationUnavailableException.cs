namespace MemberPortal.Web.Clients.Notification;

/// <summary>Notification answered an error, or didn't answer at all.</summary>
public sealed class NotificationUnavailableException : Exception
{
    /// <summary>Creates the exception.</summary>
    public NotificationUnavailableException()
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    /// <param name="message">What went wrong. Never shown to the person.</param>
    public NotificationUnavailableException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and its cause.</summary>
    /// <param name="message">What went wrong. Never shown to the person.</param>
    /// <param name="innerException">The cause.</param>
    public NotificationUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
