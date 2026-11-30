namespace MemberPortal.Web.DevTools;

/// <summary>An open issue in the feature status file that <c>tools/dev/feature-status.sh</c> generates (#723).</summary>
/// <param name="Number">The issue's number in the repository.</param>
/// <param name="Title">The issue's title.</param>
public sealed record FeatureIssue(int Number, string Title);
