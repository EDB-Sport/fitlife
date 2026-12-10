using System.ComponentModel.DataAnnotations;

namespace IdentityService.Api;

/// <summary>A person asks for an account.</summary>
/// <param name="Email">The e-mail address to log in with.</param>
/// <param name="Password">At least 8 characters. Only its hash is stored.</param>
public sealed record CreateAccountRequest(
    [Required, EmailAddress] string Email,
    [Required, MinLength(8)] string Password)
{
    /// <summary>Prints no member. MVC logs an action's arguments with ToString(), and neither the e-mail address (personal
    /// data, #1283) nor the password is ever logged.</summary>
    /// <returns>The type's name only.</returns>
    public override string ToString()
    {
        return $"{nameof(CreateAccountRequest)} {{ }}";
    }
}
