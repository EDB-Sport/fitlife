using System.ComponentModel.DataAnnotations;

namespace IdentityService.Api;

/// <summary>Glemt adgangskode (#1097): a person asks for a Nulstillingslink to the e-mail address of their account.</summary>
/// <param name="Email">The address they gave. The answer is the same whether or not an account has it.</param>
public sealed record CreatePasswordResetLinkRequest([Required] string Email)
{
    /// <summary>Prints no member. MVC logs an action's arguments with ToString(), and an address is never logged.</summary>
    /// <returns>The type's name only.</returns>
    public override string ToString()
    {
        return $"{nameof(CreatePasswordResetLinkRequest)} {{ }}";
    }
}
