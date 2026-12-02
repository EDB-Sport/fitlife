using IdentityService.Domain;

namespace IdentityService.Application;

/// <summary>
/// Handles <see cref="GiveMedlemCommand"/> (#1101): asks Membership, with the caller's own token, whether the account has a
/// membership, gives it the role Medlem with <see cref="Account.GiveRole"/>, stores the roles only when they changed, and writes
/// a fresh token with <see cref="TokenWriter"/>, so the role applies at once instead of from the next log-in.
/// </summary>
/// <param name="repository">The accounts.</param>
/// <param name="membership">Membership, asked before the role is given.</param>
/// <param name="tokens">Writes the fresh token.</param>
public sealed class GiveMedlemHandler(IAccountRepository repository, IMembershipClient membership, TokenWriter tokens)
{
    /// <summary>Gives the account in the token the role Medlem, if it has a membership.</summary>
    /// <param name="command">The account and the caller's token.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>The outcome, with the fresh token when the role was given.</returns>
    public async Task<GiveMedlemResult> HandleAsync(GiveMedlemCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        Account? account = await repository.FindByIdAsync(command.AccountId, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return new GiveMedlemResult(GiveMedlemOutcome.AccountNotFound);
        }

        switch (await membership.FindMembershipAsync(command.BearerToken, cancellationToken).ConfigureAwait(false))
        {
            case MembershipAnswer.NoMembership:
                return new GiveMedlemResult(GiveMedlemOutcome.NoMembership);
            case MembershipAnswer.Unavailable:
                return new GiveMedlemResult(GiveMedlemOutcome.MembershipUnavailable);
            default:
                break;
        }

        if (account.GiveRole(Role.Medlem) == RoleChange.Changed && !await repository.SaveRolesAsync(account, cancellationToken).ConfigureAwait(false))
        {
            return new GiveMedlemResult(GiveMedlemOutcome.AccountNotFound);
        }

        return new GiveMedlemResult(GiveMedlemOutcome.Given, tokens.Write(account));
    }
}
