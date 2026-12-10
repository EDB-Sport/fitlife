namespace IdentityService.Application;

/// <summary>A person logs in with the e-mail address and the password of their account (Konto), and gets a token.</summary>
/// <param name="Email">The e-mail address of the account, in any letter case.</param>
/// <param name="Password">The password. It is only checked against the stored hash, and never logged.</param>
public sealed record LogInCommand(string Email, string Password)
{
    /// <summary>Prints no member. MVC logs an action's arguments with ToString(), and neither the e-mail address (personal
    /// data, #1283) nor the password is ever logged.</summary>
    /// <returns>The type's name only.</returns>
    public override string ToString()
    {
        return $"{nameof(LogInCommand)} {{ }}";
    }
}
