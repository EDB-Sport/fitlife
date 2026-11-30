using MemberPortal.Web.DevTools;

namespace MemberPortal.Web.Tests;

/// <summary>Answers with the statuses the test sets, without reading any service.</summary>
internal sealed class FakeServiceStatusReader : IServiceStatusReader
{
    public IReadOnlyList<ServiceStatus> Statuses { get; set; } = [];

    public Task<IReadOnlyList<ServiceStatus>> ReadAllAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(Statuses);
    }
}
