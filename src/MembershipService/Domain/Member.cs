namespace MembershipService.Domain;

/// <summary>
/// Medlem: a person with a membership at FitLife. Keeps the id of the <c>Account</c> in Identity that joined,
/// so other services can find the member from the token (CONTEXT-MAP section 3).
/// </summary>
public sealed class Member
{
    /// <summary>The most characters a name may have.</summary>
    public const int NameMaxLength = 100;

    private Member(Guid id, string accountId, string? name)
    {
        Id = id;
        AccountId = accountId;
        Name = name;
    }

    /// <summary>The member id other contexts refer to.</summary>
    public Guid Id { get; }

    /// <summary>The id of the account in Identity.</summary>
    public string AccountId { get; }

    /// <summary>The name given when joining. Null when none was given, as for a member who joined before #1024.</summary>
    public string? Name { get; }

    /// <summary>A person with an account joins FitLife.</summary>
    /// <param name="accountId">The account id from the token.</param>
    /// <param name="name">The person's name, kept trimmed. A blank one counts as none.</param>
    /// <returns>The new member.</returns>
    public static Member Join(string accountId, string? name = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        string? trimmed = name?.Trim();
        return new Member(Guid.NewGuid(), accountId, string.IsNullOrEmpty(trimmed) ? null : trimmed);
    }

    /// <summary>Rebuilds a stored member.</summary>
    /// <param name="id">The member id.</param>
    /// <param name="accountId">The account id.</param>
    /// <param name="name">The name, or null.</param>
    /// <returns>The member.</returns>
    public static Member Restore(Guid id, string accountId, string? name)
    {
        return new Member(id, accountId, name);
    }
}
