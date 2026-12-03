namespace MemberPortal.Web.Clients.Identity;

/// <summary>The logged-in person changes their own password: Identity's <c>ChangePasswordRequest</c> (contracts/openapi/identityservice.json, #1195).</summary>
/// <param name="CurrentPassword">The password the account has now.</param>
/// <param name="NewPassword">At least 8 characters. Identity checks it, not the portal.</param>
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword)
{
    /// <summary>Prints no member, so neither password reaches a log line.</summary>
    /// <returns>The type's name only.</returns>
    public override string ToString()
    {
        return $"{nameof(ChangePasswordRequest)} {{ }}";
    }
}
