namespace MemberPortal.Web.Clients.Identity;

/// <summary>A person asks for a Nulstillingslink: Identity's <c>CreatePasswordResetLinkRequest</c> (contracts/openapi/identityservice.json, #1097, #1098).</summary>
/// <param name="Email">The e-mail address the person logs in with.</param>
public sealed record PasswordResetLinkRequest(string Email)
{
    /// <summary>Prints no member, so the address reaches no log line.</summary>
    /// <returns>The type's name only.</returns>
    public override string ToString()
    {
        return $"{nameof(PasswordResetLinkRequest)} {{ }}";
    }
}
