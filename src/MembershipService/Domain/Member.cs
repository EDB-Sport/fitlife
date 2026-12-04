namespace MembershipService.Domain;

/// <summary>
/// Medlem: a person with a membership at FitLife. Keeps the id of the <c>Account</c> in Identity that joined,
/// so other services can find the member from the token (CONTEXT-MAP section 3).
/// </summary>
public sealed class Member
{
    /// <summary>The most characters a name may have.</summary>
    public const int NameMaxLength = 100;

    private Member(Guid id, string accountId, string? name, bool showsFirstName)
    {
        Id = id;
        AccountId = accountId;
        Name = name;
        ShowsFirstName = showsFirstName;
    }

    /// <summary>The member id other contexts refer to.</summary>
    public Guid Id { get; }

    /// <summary>The id of the account in Identity.</summary>
    public string AccountId { get; }

    /// <summary>The name given when joining. Null when none was given, as for a member who joined before #1024.</summary>
    public string? Name { get; }

    /// <summary>The first word of <see cref="Name"/>, the only part other members can see (#1145). Null without a name.</summary>
    public string? FirstName => Name?.Split(' ', 2)[0];

    /// <summary>Whether other members on the same class session see the first name (#1145). False until the member chooses it.</summary>
    public bool ShowsFirstName { get; private set; }

    /// <summary>A person with an account joins FitLife.</summary>
    /// <param name="accountId">The account id from the token.</param>
    /// <param name="name">The person's name, kept trimmed. A blank one counts as none.</param>
    /// <returns>The new member.</returns>
    public static Member Join(string accountId, string? name = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        string? trimmed = name?.Trim();
        return new Member(Guid.NewGuid(), accountId, string.IsNullOrEmpty(trimmed) ? null : trimmed, showsFirstName: false);
    }

    /// <summary>Rebuilds a stored member.</summary>
    /// <param name="id">The member id.</param>
    /// <param name="accountId">The account id.</param>
    /// <param name="name">The name, or null.</param>
    /// <param name="showsFirstName">Whether other members see the first name.</param>
    /// <returns>The member.</returns>
    public static Member Restore(Guid id, string accountId, string? name, bool showsFirstName)
    {
        return new Member(id, accountId, name, showsFirstName);
    }

    /// <summary>The member chooses whether other members on the same class session see their first name (#1145).</summary>
    /// <param name="visible">True to show it, false to hide it again.</param>
    public void ChooseNameVisibility(bool visible)
    {
        ShowsFirstName = visible;
    }
}
