namespace MemberPortal.Web.Clients.Identity;

/// <summary>What Identity answers when the logged-in person changes their own password (#1195).</summary>
public enum ChangePasswordAnswer
{
    /// <summary>204: the password is changed.</summary>
    Changed,

    /// <summary>400: the new password breaks Identity's rule (at least 8 characters).</summary>
    Rejected,

    /// <summary>409 with the code <c>WrongPassword</c>: the current password is wrong, and nothing changed.</summary>
    WrongPassword,
}
