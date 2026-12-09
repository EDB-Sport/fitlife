namespace MemberPortal.Web.Clients.Identity;

/// <summary>A new password set with a Nulstillingslink: Identity's <c>ResetPasswordRequest</c> (contracts/openapi/identityservice.json, #1097, #1098).</summary>
/// <param name="Token">The token from the link in the e-mail.</param>
/// <param name="NewPassword">At least 8 characters. Identity checks it, not the portal.</param>
public sealed record ResetPasswordRequest(string Token, string NewPassword)
{
    /// <summary>Prints no member, so neither the token nor the password reaches a log line.</summary>
    /// <returns>The type's name only.</returns>
    public override string ToString()
    {
        return $"{nameof(ResetPasswordRequest)} {{ }}";
    }
}
