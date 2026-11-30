namespace MemberPortal.Web.DevTools;

/// <summary>Reads the feature status file for the local status page (#723).</summary>
public interface IFeatureStatusReader
{
    /// <summary>Reads the file. Returns null when it was not generated: no setting, or no file.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The milestones, or null when there is no file.</returns>
    Task<FeatureStatus?> ReadAsync(CancellationToken cancellationToken);
}
