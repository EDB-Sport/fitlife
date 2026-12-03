namespace MembershipService.Jobs;

/// <summary>The <c>PendingEvents</c> configuration section of <see cref="PendingEventsJob"/> (#1032, as Booking's since #980).</summary>
public sealed class PendingEventsOptions
{
    /// <summary>The configuration section.</summary>
    public const string Section = "PendingEvents";

    /// <summary>Gets or sets how often the job publishes what is pending; <c>appsettings.json</c> sets it.</summary>
    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(2);
}
