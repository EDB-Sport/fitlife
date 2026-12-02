using System.Diagnostics;
using System.Net;
using BookingService.Application;
using BookingService.Clients;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BookingService.Tests.Clients;

// Booking's own resilience settings (#991): the other half of the class, apart for the file-size limit
public sealed partial class MembershipClientTests
{
    [Test]
    public async Task FindMemberAsync_WithBookingsOwnSettings_WhenMembershipNeverAnswers_ReturnsUnavailableWithin2Seconds()
    {
        // Arrange (#991): the service's own appsettings.json, not ShortDelays. "Under 2 sek." is TO-BE section 5
        using var membership = StubMembership.ThatNeverAnswers();
        using ServiceProvider services = ServicesWithBookingsOwnSettings(membership);
        long start = Stopwatch.GetTimestamp();

        // Act
        MemberLookup result = await Find(services);

        // Assert
        TimeSpan took = Stopwatch.GetElapsedTime(start);
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(MemberLookup.Unavailable));
            Assert.That(took, Is.LessThan(TimeSpan.FromSeconds(2)));
        });
    }

    [Test]
    public async Task FindMemberAsync_WithBookingsOwnSettings_WhenMembershipAnswersAtOnce_ReturnsTheMember()
    {
        // Arrange (#991)
        using var membership = new StubMembership(HttpStatusCode.OK);
        using ServiceProvider services = ServicesWithBookingsOwnSettings(membership);

        // Act
        MemberLookup result = await Find(services);

        // Assert
        Assert.That(result, Is.EqualTo(MemberLookup.Found(MemberId, isActive: true)));
    }

    [Test]
    public async Task FindMemberAsync_WithBookingsOwnSettings_WhenTheFirstAnswerIs500_TriesAgainAndReturnsTheMember()
    {
        // Arrange (#991): the short time-outs must leave a retry
        using var membership = new StubMembership(HttpStatusCode.InternalServerError, HttpStatusCode.OK);
        using ServiceProvider services = ServicesWithBookingsOwnSettings(membership);

        // Act
        MemberLookup result = await Find(services);

        // Assert
        Assert.That(result, Is.EqualTo(MemberLookup.Found(MemberId, isActive: true)));
    }

    [Test]
    public void AddMembershipClient_WithoutResilienceSettings_ThrowsAndNamesTheKey()
    {
        // Arrange (#991): no section means the library's defaults, up to 30 s in all, which nobody chose
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { [MembershipClient.BaseUrlConfigurationKey] = "https://membership.test" })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddMembershipClient();
        using ServiceProvider provider = services.BuildServiceProvider();

        // Act
        InvalidOperationException? failure = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IMembershipClient>());

        // Assert
        Assert.That(failure?.Message, Does.Contain(MembershipClientRegistration.ResilienceConfigurationKey));
    }

    /// <summary>The real registration with the settings of Booking's own <c>appsettings.json</c>, copied next to the tests.</summary>
    private static ServiceProvider ServicesWithBookingsOwnSettings(StubMembership membership)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false)
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { [MembershipClient.BaseUrlConfigurationKey] = "https://membership.test" })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddMembershipClient();
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => membership));
        return services.BuildServiceProvider();
    }
}
