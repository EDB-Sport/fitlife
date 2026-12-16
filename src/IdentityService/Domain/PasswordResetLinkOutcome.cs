namespace IdentityService.Domain;

/// <summary>What <see cref="PasswordResetLink.Use"/> did (#1097).</summary>
public enum PasswordResetLinkOutcome
{
    /// <summary>The link was unused and within its hour: it is used now, and may set the new password.</summary>
    Used,

    /// <summary>The link was used before: nothing changed.</summary>
    AlreadyUsed,

    /// <summary>The link's hour is over: nothing changed.</summary>
    Expired,
}
