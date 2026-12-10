namespace MemberPortal.Web.Clients.Membership;

/// <summary>The signed-in member's own membership: Membership's <c>MyMembershipResponse</c> (contracts/openapi/membershipservice.json).</summary>
/// <param name="MemberId">The member id.</param>
/// <param name="MembershipType">Medlemstype, by name, e.g. <c>Standard</c>.</param>
/// <param name="MembershipStatus">Medlemskabets tilstand, by name, e.g. <c>Active</c>.</param>
/// <param name="IsActive">Whether the member may book and enter.</param>
/// <param name="StartDate">The day the membership started.</param>
/// <param name="PausedFrom">The first day of the pause period, or null (#637).</param>
/// <param name="PausedTo">The last day of the pause period, or null.</param>
/// <param name="LastTrainingDay">The last day of a cancelled membership: it ends the day after. Null unless cancelled.</param>
/// <param name="OwesFee">Whether the member owes a fee that "Betal nu" can pay (#920).</param>
/// <param name="PaymentDeadline">Betalingsfrist: the day the member's bookings and waitlist places are freed. Null unless Betaling mangler (#1023).</param>
/// <param name="ShowsFirstName">Whether other members on the same class session see the first name (#1145).</param>
public sealed record MyMembershipResponse(Guid MemberId, string MembershipType, string MembershipStatus, bool IsActive, DateOnly StartDate, DateOnly? PausedFrom = null, DateOnly? PausedTo = null, DateOnly? LastTrainingDay = null, bool OwesFee = false, DateOnly? PaymentDeadline = null, bool ShowsFirstName = false);
