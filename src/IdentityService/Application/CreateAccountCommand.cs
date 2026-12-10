namespace IdentityService.Application;

/// <summary>A person creates an account (Konto) with an e-mail address and a password: the first of the two sign-up steps.</summary>
/// <param name="Email">The e-mail address the person will log in with.</param>
/// <param name="Password">The password. Only its hash is stored, and it is never logged.</param>
public sealed record CreateAccountCommand(string Email, string Password)
{
    /// <summary>Prints no member. MVC logs an action's arguments with ToString(), and neither the e-mail address (personal
    /// data, #1283) nor the password is ever logged.</summary>
    /// <returns>The type's name only.</returns>
    public override string ToString()
    {
        return $"{nameof(CreateAccountCommand)} {{ }}";
    }
}
