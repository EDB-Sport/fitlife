using BookingService.Domain;

namespace BookingService.Application;

/// <summary>Whether an instructor already leads a class session at a time (#1143). Two handlers ask: scheduling and moving.</summary>
internal static class InstructorSchedule
{
    // Read this far back, so a class session that started before the new one and is still going is found
    private static readonly TimeSpan LongestDuration = TimeSpan.FromDays(1);

    /// <summary>Whether the instructor leads another class session that shares time with the one that starts at <paramref name="start"/>.</summary>
    /// <param name="classSessions">Where class sessions are stored.</param>
    /// <param name="details">The instructor and the duration. An instructor with no account is never busy: there is nobody to compare with.</param>
    /// <param name="start">When the class session is to start.</param>
    /// <param name="exceptId">The class session that is moved, which isn't in its own way; null when a new one is scheduled.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    public static async Task<bool> IsInstructorBusyAsync(
        this IClassSessionRepository classSessions,
        ClassSessionDetails details,
        DateTimeOffset start,
        Guid? exceptId,
        CancellationToken cancellationToken)
    {
        if (details.Instructor.AccountId is not { } accountId)
        {
            return false;
        }

        IReadOnlyList<ClassSession> led = await classSessions.ListByInstructorAsync(accountId, start - LongestDuration, cancellationToken).ConfigureAwait(false);
        return led.Any(classSession => classSession.Id != exceptId && classSession.Overlaps(start, details.Duration));
    }
}
