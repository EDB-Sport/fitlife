namespace MemberPortal.Web.Clients.Booking;

/// <summary>Booking answered 403: the account has no role Medlem, e.g. a staff-only account (#208).</summary>
public sealed class BookingForbiddenException : Exception
{
    /// <summary>Creates the exception.</summary>
    public BookingForbiddenException()
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    /// <param name="message">What went wrong. Never shown to the person.</param>
    public BookingForbiddenException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and its cause.</summary>
    /// <param name="message">What went wrong. Never shown to the person.</param>
    /// <param name="innerException">The cause.</param>
    public BookingForbiddenException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
