namespace MemberPortal.Web.DevTools;

/// <summary>One milestone in the feature status file (#723), as the status page shows it.</summary>
/// <param name="Title">The milestone's title.</param>
/// <param name="Open">How many of its issues are open.</param>
/// <param name="Closed">How many of its issues are closed.</param>
/// <param name="Issues">Its open issues, with their titles.</param>
public sealed record FeatureMilestone(string Title, int Open, int Closed, IReadOnlyList<FeatureIssue> Issues);
