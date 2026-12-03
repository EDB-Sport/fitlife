using MembershipService.Domain;

namespace MembershipService.Api;

/// <summary>
/// The signed-in member's own membership, for the page "Mit medlemskab" (#210): the body of <c>GET /members/me</c>, and of
/// <c>POST /members/me/payment</c> and <c>PUT</c> and <c>DELETE /members/me/pause</c> (#675).
/// </summary>
/// <param name="MemberId">The member id.</param>
/// <param name="MembershipType">The kind of membership.</param>
/// <param name="MembershipStatus">Where the membership is in its life.</param>
/// <param name="IsActive">Whether the member may book and enter.</param>
/// <param name="StartDate">The day the membership started.</param>
/// <param name="PausedFrom">The first day of the pause period while it is running or still to come, else null (#676).</param>
/// <param name="PausedTo">The last day of the pause period while it is running or still to come, else null.</param>
/// <param name="LastTrainingDay">The last day of a cancelled membership: it ends the day after (UC8). Null unless cancelled.</param>
/// <param name="OwesFee">Whether a fee can be paid with <c>POST /members/me/payment</c>: Betaling mangler, or a declined charge of a cancelled membership (#920).</param>
/// <param name="PaymentDeadline">Betalingsfrist: from this day the member's reservations and waitlist entries are freed. Null unless Betaling mangler (#1023).</param>
/// <param name="ShowsFirstName">Whether other members on the same class session see the member's first name (#1145).</param>
public sealed record MyMembershipResponse(
    Guid MemberId, MembershipType MembershipType, MembershipStatus MembershipStatus, bool IsActive, DateOnly StartDate, DateOnly? PausedFrom, DateOnly? PausedTo, DateOnly? LastTrainingDay, bool OwesFee, DateOnly? PaymentDeadline, bool ShowsFirstName);
