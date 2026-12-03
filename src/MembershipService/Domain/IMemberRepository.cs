namespace MembershipService.Domain;

/// <summary>Stores members. An account id belongs to at most one member.</summary>
public interface IMemberRepository
{
    /// <summary>Finds the member who joined with the account.</summary>
    /// <param name="accountId">The account id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The member, or null.</returns>
    Task<Member?> FindByAccountIdAsync(string accountId, CancellationToken cancellationToken);

    /// <summary>Finds the members with the ids. An id no member has is left out.</summary>
    /// <param name="memberIds">The member ids.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The members found, in no particular order.</returns>
    Task<IReadOnlyList<Member>> FindByIdsAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken);

    /// <summary>Stores a new member, unless the account is already a member.</summary>
    /// <param name="member">The new member.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>False when the account is already a member.</returns>
    Task<bool> TryAddAsync(Member member, CancellationToken cancellationToken);

    /// <summary>Stores a change to a member.</summary>
    /// <param name="member">The member.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>When the change is stored.</returns>
    Task SaveAsync(Member member, CancellationToken cancellationToken);
}
