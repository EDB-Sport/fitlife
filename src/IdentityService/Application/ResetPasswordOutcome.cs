namespace IdentityService.Application;

/// <summary>What <see cref="ResetPasswordHandler"/> did (#1097). Every value but <see cref="PasswordReset"/> is a 400 with its name as the code.</summary>
public enum ResetPasswordOutcome
{
    /// <summary>The account has the new password's hash, and the link is used.</summary>
    PasswordReset,

    /// <summary>No link has the token, or its account is gone: nothing changed.</summary>
    UnknownLink,

    /// <summary>The link was used before: nothing changed.</summary>
    LinkAlreadyUsed,

    /// <summary>The link's hour is over: nothing changed.</summary>
    LinkExpired,

    /// <summary>The new password is shorter than 8 characters, the rule of <c>POST /accounts</c>: nothing changed, and the link can still be used.</summary>
    PasswordTooShort,
}
