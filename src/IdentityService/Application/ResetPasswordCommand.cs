namespace IdentityService.Application;

/// <summary>A person sets a new password with the token of a Nulstillingslink (#1097).</summary>
/// <param name="Token">The token from the link. Never stored or logged; only its hash is looked up.</param>
/// <param name="NewPassword">The new password. Only its hash is stored, and it is never logged.</param>
public sealed record ResetPasswordCommand(string Token, string NewPassword)
{
    /// <summary>Prints no member: neither the token nor the password is ever logged.</summary>
    /// <returns>The type's name only.</returns>
    public override string ToString()
    {
        return $"{nameof(ResetPasswordCommand)} {{ }}";
    }
}
