using MembershipService.Jobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MembershipService.Tests.Jobs;

/// <summary>The monthly charge job runs only where MonthlyCharge:Enabled says so (compose, #753).</summary>
public sealed class MonthlyChargeRegistrationTests
{
    [TestCase("true", 1)]
    [TestCase("false", 0)]
    [TestCase(null, 0)]
    public void AddMonthlyCharge_RegistersTheJobOnlyWhenEnabled(string? enabled, int jobs)
    {
        // Arrange
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { ["MonthlyCharge:Enabled"] = enabled })
            .Build();
        var services = new ServiceCollection();

        // Act
        services.AddMonthlyCharge(configuration);

        // Assert
        Assert.That(services.Count(IsTheJob), Is.EqualTo(jobs));
    }

    private static bool IsTheJob(ServiceDescriptor descriptor)
    {
        return descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationType == typeof(MonthlyChargeJob);
    }
}
