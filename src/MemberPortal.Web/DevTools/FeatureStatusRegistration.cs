using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MemberPortal.Web.DevTools;

/// <summary>Registers the status page's feature status reader. <c>Program.cs</c> calls it only when <c>DevTools:Enabled</c> is on.</summary>
public static class FeatureStatusRegistration
{
    /// <summary>Adds <see cref="FeatureStatusReader"/> as the <see cref="IFeatureStatusReader"/>.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddFeatureStatusReader(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IFeatureStatusReader, FeatureStatusReader>();

        return services;
    }
}
