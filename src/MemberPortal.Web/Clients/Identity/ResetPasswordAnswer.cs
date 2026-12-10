namespace MemberPortal.Web.Clients.Identity;

/// <summary>What Identity answers when a Nulstillingslink sets a new password (#1097, #1098).</summary>
public enum ResetPasswordAnswer
{
    /// <summary>204: the password is set; the next log-in takes the new one.</summary>
    PasswordReset,

    /// <summary>400 <c>UnknownLink</c>: no link has the token.</summary>
    UnknownLink,

    /// <summary>400 <c>LinkAlreadyUsed</c>: the link set a password before.</summary>
    LinkAlreadyUsed,

    /// <summary>400 <c>LinkExpired</c>: the link's hour is over.</summary>
    LinkExpired,

    /// <summary>400 <c>PasswordTooShort</c>: the new password is shorter than 8 characters; the link can still be used.</summary>
    PasswordTooShort,
}
