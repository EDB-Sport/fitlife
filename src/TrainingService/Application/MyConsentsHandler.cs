using TrainingService.Clients;
using TrainingService.Domain;
using TrainingService.Repositories;

namespace TrainingService.Application;

/// <summary>
/// The member's own Samtykke (#1112): give it to a trainer, withdraw it, list the given ones, and read the log of who read
/// the member's helbredsdata. Each asks Membership first who the member behind the account is.
/// </summary>
/// <param name="membership">Who the member behind an account is.</param>
/// <param name="consents">The stored Samtykke.</param>
/// <param name="reads">The log of helbredsdata reads.</param>
/// <param name="time">The clock.</param>
public sealed class MyConsentsHandler(IMembershipClient membership, IConsentRepository consents, IHealthDataReadLog reads, TimeProvider time)
{
    /// <summary>The member gives their Samtykke to the trainer; giving it again changes nothing.</summary>
    /// <param name="account">The member's account and token.</param>
    /// <param name="trainerId">The trainer's account id.</param>
    /// <param name="cancellationToken">Stops the calls.</param>
    /// <returns>Done, or why not.</returns>
    public async Task<ConsentOutcome> GiveAsync(MemberAccount account, Guid trainerId, CancellationToken cancellationToken)
    {
        MembershipLookup member = await FindAsync(account, cancellationToken).ConfigureAwait(false);
        if (member.Outcome != MembershipLookupOutcome.Found)
        {
            return Refusal(member);
        }

        DateTimeOffset now = time.GetUtcNow();
        Consent? consent = await consents.FindAsync(member.MemberId, trainerId, cancellationToken).ConfigureAwait(false);
        if (consent is null)
        {
            consent = Consent.Give(member.MemberId, trainerId, now);
        }
        else if (!consent.GiveAgain(now))
        {
            // Already given: saving the unchanged copy could undo a withdrawal saved since it was read
            return ConsentOutcome.Done;
        }

        await consents.SaveAsync(consent, cancellationToken).ConfigureAwait(false);
        return ConsentOutcome.Done;
    }

    /// <summary>The member withdraws their Samtykke to the trainer.</summary>
    /// <param name="account">The member's account and token.</param>
    /// <param name="trainerId">The trainer's account id.</param>
    /// <param name="cancellationToken">Stops the calls.</param>
    /// <returns>Done, <see cref="ConsentOutcome.ConsentNotGiven"/> when none is given to that trainer, or why not.</returns>
    public async Task<ConsentOutcome> WithdrawAsync(MemberAccount account, Guid trainerId, CancellationToken cancellationToken)
    {
        MembershipLookup member = await FindAsync(account, cancellationToken).ConfigureAwait(false);
        if (member.Outcome != MembershipLookupOutcome.Found)
        {
            return Refusal(member);
        }

        Consent? consent = await consents.FindAsync(member.MemberId, trainerId, cancellationToken).ConfigureAwait(false);
        if (consent is null || !consent.Withdraw(time.GetUtcNow()))
        {
            return ConsentOutcome.ConsentNotGiven;
        }

        await consents.SaveAsync(consent, cancellationToken).ConfigureAwait(false);
        return ConsentOutcome.Done;
    }

    /// <summary>The Samtykke the member has given now, the oldest first.</summary>
    /// <param name="account">The member's account and token.</param>
    /// <param name="cancellationToken">Stops the calls.</param>
    /// <returns>The given ones.</returns>
    public async Task<MemberList<Consent>> ListAsync(MemberAccount account, CancellationToken cancellationToken)
    {
        MembershipLookup member = await FindAsync(account, cancellationToken).ConfigureAwait(false);
        if (member.Outcome != MembershipLookupOutcome.Found)
        {
            return new MemberList<Consent>(member.Outcome == MembershipLookupOutcome.Unavailable, []);
        }

        return new MemberList<Consent>(false, await consents.ListGivenAsync(member.MemberId, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Who read the member's helbredsdata, and when, the newest first.</summary>
    /// <param name="account">The member's account and token.</param>
    /// <param name="cancellationToken">Stops the calls.</param>
    /// <returns>The reads.</returns>
    public async Task<MemberList<HealthDataRead>> ListReadsAsync(MemberAccount account, CancellationToken cancellationToken)
    {
        MembershipLookup member = await FindAsync(account, cancellationToken).ConfigureAwait(false);
        if (member.Outcome != MembershipLookupOutcome.Found)
        {
            return new MemberList<HealthDataRead>(member.Outcome == MembershipLookupOutcome.Unavailable, []);
        }

        return new MemberList<HealthDataRead>(false, await reads.ListForMemberAsync(member.MemberId, cancellationToken).ConfigureAwait(false));
    }

    private static ConsentOutcome Refusal(MembershipLookup member)
    {
        if (member.Outcome == MembershipLookupOutcome.Unavailable)
        {
            return ConsentOutcome.MembershipUnavailable;
        }

        return ConsentOutcome.NotAMember;
    }

    private Task<MembershipLookup> FindAsync(MemberAccount account, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        return membership.FindMemberAsync(account.AccountId, account.BearerToken, cancellationToken);
    }
}
