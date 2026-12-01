namespace MemberPortal.Web.Clients.Membership;

/// <summary>Membership's answer to a cancellation (#210): its <c>MembershipCancellationResponse</c> (contracts/openapi/membershipservice.json).</summary>
/// <param name="LastTrainingDay">The last day of the month after the month the member cancelled in.</param>
public sealed record MembershipCancellationResponse(DateOnly LastTrainingDay);
