namespace IdentityService.Application;

/// <summary>The outcome of a <see cref="GiveMedlemCommand"/>, and the fresh token when the role was given.</summary>
/// <param name="Outcome">What happened.</param>
/// <param name="Token">The fresh token with the account's roles; only for <see cref="GiveMedlemOutcome.Given"/>.</param>
public sealed record GiveMedlemResult(GiveMedlemOutcome Outcome, LogInResult? Token = null);
