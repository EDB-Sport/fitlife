using System.ComponentModel.DataAnnotations;

namespace IdentityService.Api;

/// <summary>A person logs in.</summary>
/// <param name="Email">The e-mail address of the account, in any letter case.</param>
/// <param name="Password">The password of the account.</param>
public sealed record LogInRequest(
    [Required] string Email,
    [Required] string Password)
{
    /// <summary>Prints no member. MVC logs an action's arguments with ToString(), and neither the e-mail address (personal
    /// data, #1283) nor the password is ever logged.</summary>
    /// <returns>The type's name only.</returns>
    public override string ToString()
    {
        return $"{nameof(LogInRequest)} {{ }}";
    }
}
