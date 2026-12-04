namespace BookingService.Application;

/// <summary>The answer to <see cref="GetClassSessionsQuery"/> (#1205).</summary>
/// <param name="Outcome">How it went.</param>
/// <param name="ClassSessions">The class sessions of the window, by start. Empty unless listed.</param>
public sealed record GetClassSessionsResult(GetClassSessionsOutcome Outcome, IReadOnlyList<ClassSessionSummary> ClassSessions)
{
    /// <summary>An answer without class sessions.</summary>
    /// <param name="outcome">Why the window isn't answered.</param>
    /// <returns>The answer.</returns>
    public static GetClassSessionsResult Without(GetClassSessionsOutcome outcome)
    {
        return new GetClassSessionsResult(outcome, []);
    }
}
