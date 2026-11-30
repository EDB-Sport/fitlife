namespace MemberPortal.Web.Clients.Membership;

/// <summary>Membership's answer to cancelling (#210).</summary>
/// <param name="LastTrainingDay">The last training day after a 200, or <see langword="null"/> when Membership said no.</param>
/// <param name="RejectionCode">The problem details' <c>code</c> of a 409, e.g. <c>MembershipAlreadyCancelled</c>; <see langword="null"/> on a 200 and on an answer without a code.</param>
public sealed record CancellationAnswer(DateOnly? LastTrainingDay, string? RejectionCode);
