using TrainingService.Clients;
using TrainingService.Domain;
using TrainingService.Repositories;

namespace TrainingService.Application;

/// <summary>
/// PT-forløb (#1331): the trainer starts one with a member, adds its træningspas and lists their own; the member lists theirs,
/// after asking Membership who the member behind the account is.
/// </summary>
/// <param name="programs">The stored PT-forløb.</param>
/// <param name="membership">Who the member behind an account is.</param>
/// <param name="time">The clock.</param>
public sealed class TrainingProgramsHandler(ITrainingProgramRepository programs, IMembershipClient membership, TimeProvider time)
{
    /// <summary>The trainer starts a PT-forløb with the member.</summary>
    /// <param name="trainerId">The trainer's account id, from the token.</param>
    /// <param name="memberId">The member.</param>
    /// <param name="cancellationToken">Stops the calls.</param>
    /// <returns>Done with the PT-forløb, or why not.</returns>
    public async Task<(TrainingProgramOutcome Outcome, TrainingProgram? Program)> StartAsync(Guid trainerId, Guid memberId, CancellationToken cancellationToken)
    {
        if (memberId == Guid.Empty)
        {
            return (TrainingProgramOutcome.MemberIdMissing, null);
        }

        if (await programs.FindAsync(memberId, trainerId, cancellationToken).ConfigureAwait(false) is not null)
        {
            return (TrainingProgramOutcome.ProgramAlreadyStarted, null);
        }

        var program = TrainingProgram.Start(memberId, trainerId, time.GetUtcNow());
        try
        {
            await programs.SaveAsync(program, cancellationToken).ConfigureAwait(false);
        }
        catch (ConcurrencyConflictException)
        {
            // Another request started it in the meantime
            return (TrainingProgramOutcome.ProgramAlreadyStarted, null);
        }

        return (TrainingProgramOutcome.Done, program);
    }

    /// <summary>The trainer adds a træningspas to their PT-forløb with the member.</summary>
    /// <param name="trainerId">The trainer's account id, from the token.</param>
    /// <param name="memberId">The member.</param>
    /// <param name="start">When the træningspas starts.</param>
    /// <param name="cancellationToken">Stops the calls.</param>
    /// <returns>Done with the new træningspas, or why not.</returns>
    public async Task<(TrainingProgramOutcome Outcome, TrainingSession? Session)> AddSessionAsync(
        Guid trainerId, Guid memberId, DateTimeOffset start, CancellationToken cancellationToken)
    {
        TrainingProgram? program = await programs.FindAsync(memberId, trainerId, cancellationToken).ConfigureAwait(false);
        var sessionId = Guid.NewGuid();
        if (program is null || program.AddSession(sessionId, trainerId, start) != AddSessionResult.Added)
        {
            return (TrainingProgramOutcome.ProgramNotFound, null);
        }

        try
        {
            await programs.SaveAsync(program, cancellationToken).ConfigureAwait(false);
        }
        catch (ConcurrencyConflictException)
        {
            return (TrainingProgramOutcome.ConcurrentChange, null);
        }

        return (TrainingProgramOutcome.Done, program.Sessions.Single(session => session.Id == sessionId));
    }

    /// <summary>The trainer's own PT-forløb, the first started first.</summary>
    /// <param name="trainerId">The trainer's account id, from the token.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The PT-forløb.</returns>
    public Task<IReadOnlyList<TrainingProgram>> ListForTrainerAsync(Guid trainerId, CancellationToken cancellationToken)
    {
        return programs.ListForTrainerAsync(trainerId, cancellationToken);
    }

    /// <summary>The member's own PT-forløb, the first started first; empty for an account that is not a member.</summary>
    /// <param name="account">The member's account and token.</param>
    /// <param name="cancellationToken">Stops the calls.</param>
    /// <returns>The PT-forløb, or that Membership was unavailable.</returns>
    public async Task<MemberList<TrainingProgram>> ListMineAsync(MemberAccount account, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        MembershipLookup member = await membership.FindMemberAsync(account.AccountId, account.BearerToken, cancellationToken).ConfigureAwait(false);
        if (member.Outcome != MembershipLookupOutcome.Found)
        {
            return new MemberList<TrainingProgram>(member.Outcome == MembershipLookupOutcome.Unavailable, []);
        }

        return new MemberList<TrainingProgram>(false, await programs.ListForMemberAsync(member.MemberId, cancellationToken).ConfigureAwait(false));
    }
}
