namespace MemberPortal.Web.Clients.Identity;

/// <summary>What Identity answers when the Admin takes the role Træner from an account (#365).</summary>
public enum TakeTraenerAnswer
{
    /// <summary>204: the account doesn't have Træner, also when it never had it.</summary>
    Taken,

    /// <summary>409: Træner is the account's only role, and an account always keeps one. Identity's answer has no <c>code</c>.</summary>
    OnlyRole,
}
