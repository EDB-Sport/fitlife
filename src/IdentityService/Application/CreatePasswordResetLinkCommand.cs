namespace IdentityService.Application;

/// <summary>Glemt adgangskode (#1097): a person asks for a Nulstillingslink to the e-mail address of their account.</summary>
/// <param name="Email">The e-mail address they gave.</param>
public sealed record CreatePasswordResetLinkCommand(string Email);
