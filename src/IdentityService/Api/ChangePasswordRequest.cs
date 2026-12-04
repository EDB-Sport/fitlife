using System.ComponentModel.DataAnnotations;

namespace IdentityService.Api;

/// <summary>A logged-in person changes their own password (#1195). The account is the token's, never named here.</summary>
/// <param name="CurrentPassword">The password the account has now.</param>
/// <param name="NewPassword">At least 8 characters, the rule of <c>POST /accounts</c>. Only its hash is stored.</param>
public sealed record ChangePasswordRequest(
    [Required] string CurrentPassword,
    [Required, MinLength(8)] string NewPassword)
{
    /// <summary>Prints no member. MVC logs an action's arguments with ToString(), and a password is never logged.</summary>
    /// <returns>The type's name only.</returns>
    public override string ToString()
    {
        return $"{nameof(ChangePasswordRequest)} {{ }}";
    }
}
