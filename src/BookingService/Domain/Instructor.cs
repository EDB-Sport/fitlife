namespace BookingService.Domain;

/// <summary>Instruktør: the trainer who leads a class session (GLOSSARY.md). Booking knows the name and, for a Træner with a log-in, the account (#1143).</summary>
public sealed record Instructor
{
    /// <summary>Creates an instructor with a name.</summary>
    /// <param name="name">The instructor's name; not empty or white space.</param>
    /// <param name="accountId">The Træner's account, or null when it isn't known; not empty or white space.</param>
    public Instructor(string name, string? accountId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (accountId is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        }

        Name = name;
        AccountId = accountId;
    }

    /// <summary>The instructor's name.</summary>
    public string Name { get; }

    /// <summary>The Træner's account, as in the token's <c>sub</c>; null when it isn't known, as on a class session from before #1143.</summary>
    public string? AccountId { get; }
}
