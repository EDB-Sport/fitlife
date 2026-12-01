using BookingService.Jobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace BookingService.Tests.Jobs;

/// <summary>The membership end job runs only where MembershipEnd:Enabled says so (compose and Azure, #913).</summary>
public sealed class MembershipEndRegistrationTests
{
    [TestCase("true", 1)]
    [TestCase("false", 0)]
    [TestCase(null, 0)]
    public void AddMembershipEnd_RegistersTheJobOnlyWhenEnabled(string? enabled, int jobs)
    {
        // Arrange
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { ["MembershipEnd:Enabled"] = enabled })
            .Build();
        var services = new ServiceCollection();

        // Act
        services.AddMembershipEnd(configuration);

        // Assert
        Assert.That(services.Count(IsTheJob), Is.EqualTo(jobs));
    }

    private static bool IsTheJob(ServiceDescriptor descriptor)
    {
        return descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationType == typeof(MembershipEndJob);
    }
}
