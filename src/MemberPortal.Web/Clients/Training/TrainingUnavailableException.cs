namespace MemberPortal.Web.Clients.Training;

/// <summary>Training answered an error, or didn't answer at all.</summary>
public sealed class TrainingUnavailableException : Exception
{
    /// <summary>Creates the exception.</summary>
    public TrainingUnavailableException()
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    /// <param name="message">What went wrong. Never shown to the person.</param>
    public TrainingUnavailableException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and its cause.</summary>
    /// <param name="message">What went wrong. Never shown to the person.</param>
    /// <param name="innerException">The cause.</param>
    public TrainingUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
