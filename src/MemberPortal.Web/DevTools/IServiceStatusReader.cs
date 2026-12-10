namespace MemberPortal.Web.DevTools;

/// <summary>Reads the status of every service for the local status page (#714).</summary>
public interface IServiceStatusReader
{
    /// <summary>Reads every service at the same time. A service that can't be read is down; it is not an exception.</summary>
    /// <param name="cancellationToken">Cancels all the reads.</param>
    /// <returns>One status per configured service.</returns>
    Task<IReadOnlyList<ServiceStatus>> ReadAllAsync(CancellationToken cancellationToken);
}
