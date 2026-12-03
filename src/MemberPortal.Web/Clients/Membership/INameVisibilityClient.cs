namespace MemberPortal.Web.Clients.Membership;

/// <summary>
/// The first names members choose to show each other, and the choice itself (#1145). Apart from <see cref="IMembershipClient"/>,
/// because few pages need it.
/// </summary>
public interface INameVisibilityClient
{
    /// <summary>The first names of those who chose to show it, with <c>GET api/membership/members/first-names</c>.</summary>
    /// <param name="memberIds">The members.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The first names, without ids.</returns>
    /// <exception cref="MembershipUnavailableException">Membership answered an error, an answer that can't be read, or nothing.</exception>
    Task<IReadOnlyList<string>> GetFirstNamesAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken);

    /// <summary>Shows or hides the logged-in member's first name, with <c>PUT api/membership/members/me/name-visibility</c>.</summary>
    /// <param name="visible">Whether other members on the same class session see it.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>OK, or the 404 of an account that has not joined.</returns>
    /// <exception cref="MembershipUnavailableException">Membership answered another error, or nothing.</exception>
    Task<ClientResult<int?>> ChooseAsync(bool visible, CancellationToken cancellationToken);
}
