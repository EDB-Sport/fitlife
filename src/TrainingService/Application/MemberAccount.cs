namespace TrainingService.Application;

/// <summary>The account behind a member's request, and its token, which Membership gets unchanged to tell who the member is.</summary>
/// <param name="AccountId">The account id from the token (<c>sub</c>).</param>
/// <param name="BearerToken">The member's token, without the <c>Bearer</c> prefix.</param>
public sealed record MemberAccount(Guid AccountId, string BearerToken);
