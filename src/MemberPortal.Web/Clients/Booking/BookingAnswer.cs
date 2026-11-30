using System.Net;

namespace MemberPortal.Web.Clients.Booking;

/// <summary>Booking's answer to reserving a seat or joining the waitlist (#207).</summary>
/// <param name="IsAccepted">Booking said yes: 201.</param>
/// <param name="Position">The place on the waitlist, 1 for the first, when Booking sends it; else <see langword="null"/>.</param>
/// <param name="RejectionCode">The problem details' <c>code</c> when Booking said no, e.g. <c>ClassSessionFull</c>; <see langword="null"/> when it is accepted, or the answer has no readable code.</param>
public sealed record BookingAnswer(bool IsAccepted, int? Position, string? RejectionCode)
{
    /// <summary>
    /// The portal's own code for a 404 on cancelling a reservation or leaving a waitlist: there was nothing to remove (#208).
    /// Booking sends that 404 without a body.
    /// </summary>
    public const string NotFoundCode = "NotFound";

    /// <summary>
    /// The HTTP status Booking answered a member's reserve, waitlist or delete with, for the status page's flow buttons (#719);
    /// <see langword="null"/> on a staff answer.
    /// </summary>
    public HttpStatusCode? Status { get; init; }

    /// <summary>Booking said yes.</summary>
    /// <param name="position">The place on the waitlist, if Booking sent it.</param>
    /// <returns>An accepted answer.</returns>
    public static BookingAnswer Accepted(int? position = null)
    {
        return new BookingAnswer(IsAccepted: true, position, RejectionCode: null);
    }

    /// <summary>Booking said no.</summary>
    /// <param name="code">The problem details' <c>code</c>, or <see langword="null"/>.</param>
    /// <returns>A rejected answer.</returns>
    public static BookingAnswer Rejected(string? code)
    {
        return new BookingAnswer(IsAccepted: false, Position: null, code);
    }
}
