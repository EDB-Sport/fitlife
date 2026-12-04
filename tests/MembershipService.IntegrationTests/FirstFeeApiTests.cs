using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace MembershipService.IntegrationTests;

/// <summary>
/// What the first fee at Indmeldelse costs today (#1294): <c>/bliv-medlem</c> shows it before the person has an account, so
/// it needs no token. No MongoDB: nothing is read.
/// </summary>
public sealed class FirstFeeApiTests
{
    // 24 November: 7 of November's 30 days are left, the joining day included
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 24, 9, 0, 0, TimeSpan.Zero));
    private readonly MembershipFactory _factory = new();
    private WebApplicationFactory<Program>? _app;

    private WebApplicationFactory<Program> App => _app ??= _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_clock)));

    [OneTimeTearDown]
    public async Task Stop()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync().ConfigureAwait(false);
        }

        await _factory.DisposeAsync().ConfigureAwait(false);
    }

    [Test]
    public async Task GetFirstFee_WithoutAToken_ReturnsTodaysFirstFeeAndTheMonthlyFee()
    {
        // Arrange
        using HttpClient client = App.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/members/first-fee", UriKind.Relative)).ConfigureAwait(false);

        // Assert: 350 * 7 / 30 = 81.666..., rounded to whole øre
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        FirstFee? body = await response.Content.ReadFromJsonAsync<FirstFee>().ConfigureAwait(false);
        Assert.That(body, Is.EqualTo(new FirstFee(81.67m, 350m)));
    }

    private sealed record FirstFee(decimal FirstFeeDkk, decimal MonthlyFeeDkk);
}
