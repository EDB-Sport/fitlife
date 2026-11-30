namespace McpServer.Booking;

/// <summary>
/// Booking's answer to a member's call (#704): ok with the value, or a rejection with its status and the problem details' <c>code</c>.
/// A server error or no answer is a <see cref="BookingUnavailableException"/> instead. Made by <see cref="BookingAnswer"/>.
/// </summary>
/// <typeparam name="T">The value of an ok answer.</typeparam>
public sealed record BookingAnswer<T>
{
    internal BookingAnswer(bool isOk, T? value, int status, string code)
    {
        IsOk = isOk;
        Value = value;
        Status = status;
        Code = code;
    }

    /// <summary>Whether Booking did what was asked.</summary>
    public bool IsOk { get; }

    /// <summary>The value of an ok answer; the default for a rejection.</summary>
    public T? Value { get; }

    /// <summary>The rejection's status, e.g. 403; 200 for an ok answer.</summary>
    public int Status { get; }

    /// <summary>The problem details' <c>code</c>; empty for an ok answer or a rejection without one.</summary>
    public string Code { get; }
}

/// <summary>Makes a <see cref="BookingAnswer{T}"/>.</summary>
public static class BookingAnswer
{
    /// <summary>Placeholder until the red tests are green (#704).</summary>
    /// <typeparam name="T">The value's type.</typeparam>
    /// <param name="value">The value.</param>
    /// <returns>An unset answer.</returns>
    public static BookingAnswer<T> Ok<T>(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new BookingAnswer<T>(isOk: false, value: default, 0, "unset");
    }

    /// <summary>Placeholder until the red tests are green (#704).</summary>
    /// <typeparam name="T">The value's type.</typeparam>
    /// <param name="status">The status.</param>
    /// <param name="code">The code.</param>
    /// <returns>An unset answer.</returns>
    public static BookingAnswer<T> Rejected<T>(int status, string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentOutOfRangeException.ThrowIfNegative(status);
        return new BookingAnswer<T>(isOk: false, value: default, 0, "unset");
    }
}
