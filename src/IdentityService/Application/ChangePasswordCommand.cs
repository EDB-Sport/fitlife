using System.Text;

namespace IdentityService.Application;

/// <summary>A logged-in person changes their own password (#1195).</summary>
/// <param name="AccountId">The account, from the token's <c>sub</c>.</param>
/// <param name="CurrentPassword">The password the account has now. Never stored or logged.</param>
/// <param name="NewPassword">The new password. Only its hash is stored, and it is never logged.</param>
public sealed record ChangePasswordCommand(Guid AccountId, string CurrentPassword, string NewPassword)
{
    /// <summary>Prints the account id only: neither password is ever logged.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("AccountId = ").Append(AccountId);
        return true;
    }
}
