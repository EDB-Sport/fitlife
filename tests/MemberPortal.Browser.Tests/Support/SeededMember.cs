namespace MemberPortal.Browser.Tests.Support;

/// <summary>The fresh member a browser flow logs in with, made over HTTP (#937).</summary>
/// <param name="Email">The account's unique e-mail address.</param>
/// <param name="Password">The account's password.</param>
public sealed record SeededMember(string Email, string Password);
