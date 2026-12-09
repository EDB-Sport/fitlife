using System.ComponentModel.DataAnnotations;

namespace IdentityService.Api;

/// <summary>A person sets a new password with the token of a Nulstillingslink (#1097).</summary>
/// <param name="Token">The token from the link in the e-mail.</param>
/// <param name="NewPassword">At least 8 characters, the rule of <c>POST /accounts</c>. Only its hash is stored.</param>
public sealed record ResetPasswordRequest([Required] string Token, [Required(AllowEmptyStrings = true)] string NewPassword)
{
    /// <summary>Prints no member. MVC logs an action's arguments with ToString(), and neither the token nor the password is ever logged.</summary>
    /// <returns>The type's name only.</returns>
    public override string ToString()
    {
        return $"{nameof(ResetPasswordRequest)} {{ }}";
    }
}
