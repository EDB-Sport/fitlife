using MembershipService.Jobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace MembershipService.Tests.Jobs;

/// <summary>The job that publishes the saved events always runs, with its interval from configuration (#1032).</summary>
public sealed class PendingEventsRegistrationTests
{
    [Test]
    public void AddPendingEvents_TakesTheIntervalFromConfiguration()
    {
        // Arrange
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { ["PendingEvents:Interval"] = "00:00:07" })
            .Build();
        var services = new ServiceCollection();

        // Act
        services.AddPendingEvents(configuration);

        // Assert
        using ServiceProvider provider = services.BuildServiceProvider();
        Assert.That(provider.GetRequiredService<IOptions<PendingEventsOptions>>().Value.Interval, Is.EqualTo(TimeSpan.FromSeconds(7)));
    }

    [Test]
    public void AddPendingEvents_RegistersTheJobAsAHostedService()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddPendingEvents(new ConfigurationBuilder().Build());

        // Assert
        Assert.That(services.Count(descriptor => descriptor.ServiceType == typeof(IHostedService)), Is.EqualTo(1));
    }

    [Test]
    public void AppSettings_SetsAnIntervalOfAFewSeconds()
    {
        // Arrange: the service's own appsettings.json, copied next to the tests
        IConfiguration settings = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false)
            .Build();

        // Act
        TimeSpan? interval = settings.GetSection("PendingEvents").Get<PendingEventsOptions>()?.Interval;

        // Assert: within goal M2's 5 minutes with room to spare, and not a busy loop on MongoDB
        Assert.That(interval, Is.InRange(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(10)));
    }
}
