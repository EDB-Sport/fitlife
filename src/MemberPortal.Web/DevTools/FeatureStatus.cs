namespace MemberPortal.Web.DevTools;

/// <summary>The feature status file's contents (#723): one entry per milestone.</summary>
/// <param name="Milestones">The milestones, in the file's order.</param>
public sealed record FeatureStatus(IReadOnlyList<FeatureMilestone> Milestones);
