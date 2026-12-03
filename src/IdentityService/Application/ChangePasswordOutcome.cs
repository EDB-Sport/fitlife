namespace IdentityService.Application;

/// <summary>What <see cref="ChangePasswordHandler"/> did (#1195).</summary>
public enum ChangePasswordOutcome
{
    /// <summary>The account has the new password's hash.</summary>
    Changed,

    /// <summary>The current password is wrong: nothing changed.</summary>
    WrongPassword,

    /// <summary>No account has the token's id.</summary>
    AccountNotFound,
}
