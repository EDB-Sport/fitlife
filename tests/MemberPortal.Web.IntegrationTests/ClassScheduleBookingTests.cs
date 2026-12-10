using System.Net;
using System.Text.RegularExpressions;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>
/// "Tilmeld" on <c>/hold</c> posts its own form through the real pipeline (#207, #1104): with one form per class session, the posted
/// form name decides which class session is reserved, and the antiforgery token is checked.
/// </summary>
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed partial class ClassScheduleBookingTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 17, 30, 0, TimeSpan.FromHours(1));
    private static readonly ClassSessionResponse First = Session(new Guid("11111111-1111-4111-8111-111111111111"), freeSeats: 3);
    private static readonly ClassSessionResponse Second = Session(new Guid("22222222-2222-4222-8222-222222222222"), freeSeats: 1);

    private readonly PortalFactory _factory = new();
    private readonly HttpClient _client;

    public ClassScheduleBookingTests()
    {
        // HTTPS, because the cookie is Secure; no auto-redirect, so the log-in's redirect is seen and not followed
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Test]
    public async Task ClassSchedule_Book_PostsTheFormOfThatClassSessionAndShowsTheAnswer()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync().ConfigureAwait(false);
        string page = await _client.GetStringAsync(new Uri("/hold", UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);

        // Act: what the browser sends for the second class session's "Tilmeld": that form's name and the antiforgery token
        fields["_handler"] = FormNames(page).Single(name => name.Contains(Second.Id.ToString(), StringComparison.Ordinal) && name.StartsWith("book", StringComparison.Ordinal));
        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri("/hold", UriKind.Relative), form).ConfigureAwait(false);

        // Assert
        string answer = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(_factory.Booking.Reserved, Is.EqualTo(new[] { Second.Id }));
            Assert.That(answer, Does.Contain("Du har en plads på holdet."));
        });
    }

    [Test]
    public async Task ClassSchedule_Book_WithoutTheAntiforgeryToken_IsRefused()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync().ConfigureAwait(false);
        string page = await _client.GetStringAsync(new Uri("/hold", UriKind.Relative)).ConfigureAwait(false);
        var fields = new Dictionary<string, string>(StringComparer.Ordinal) { ["_handler"] = FormNames(page).First(name => name.StartsWith("book", StringComparison.Ordinal)) };

        // Act
        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri("/hold", UriKind.Relative), form).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(_factory.Booking.Reserved, Is.Empty);
        });
    }

    [Test]
    public async Task ClassSchedule_Book_WhenTheClassSessionIsFullByThen_ShowsBookingsSentence()
    {
        // Arrange: the page shows "Tilmeld", then the last seats go before the POST arrives
        using HttpResponseMessage logIn = await LogInAsync().ConfigureAwait(false);
        string page = await _client.GetStringAsync(new Uri("/hold", UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields["_handler"] = FormNames(page).Single(name => name.Contains(First.Id.ToString(), StringComparison.Ordinal) && name.StartsWith("book", StringComparison.Ordinal));
        _factory.Booking.Sessions = [First with { FreeSeats = 0 }, Second];

        // Act
        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri("/hold", UriKind.Relative), form).ConfigureAwait(false);

        // Assert
        string answer = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(_factory.Booking.Asked, Is.EqualTo(new[] { First.Id }));
            Assert.That(answer, Does.Contain(ErrorSentences.ClassSessionFull));
        });
    }

    [Test]
    public async Task ClassSchedule_JoinWaitlist_WhenASeatIsFreeByThen_ShowsBookingsSentence()
    {
        // Arrange: the page shows "Skriv på venteliste", then a seat frees up before the POST arrives
        _factory.Booking.Sessions = [First with { FreeSeats = 0 }, Second];
        using HttpResponseMessage logIn = await LogInAsync().ConfigureAwait(false);
        string page = await _client.GetStringAsync(new Uri("/hold", UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields["_handler"] = FormNames(page).Single(name => name.Contains(First.Id.ToString(), StringComparison.Ordinal) && name.StartsWith("venteliste", StringComparison.Ordinal));
        _factory.Booking.Sessions = [First, Second];

        // Act
        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri("/hold", UriKind.Relative), form).ConfigureAwait(false);

        // Assert
        string answer = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(_factory.Booking.Asked, Is.EqualTo(new[] { First.Id }));
            Assert.That(answer, Does.Contain(ErrorSentences.ClassSessionNotFull));
        });
    }

    private async Task<HttpResponseMessage> LogInAsync()
    {
        string page = await _client.GetStringAsync(new Uri("/log-ind", UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields[PortalForms.FieldName(page, "log-ind", "email")] = "medlem@fitlife.test";
        fields[PortalForms.FieldName(page, "log-ind", "password")] = "hemmelig-adgangskode";
        using var form = new FormUrlEncodedContent(fields);
        return await _client.PostAsync(new Uri("/log-ind", UriKind.Relative), form).ConfigureAwait(false);
    }

    // Every form's name on the page: Blazor writes it as the hidden field _handler, once per form
    private static List<string> FormNames(string page)
    {
        return [.. HandlerField().Matches(page).Select(match => WebUtility.HtmlDecode(match.Groups["name"].Value))];
    }

    private static ClassSessionResponse Session(Guid id, int freeSeats)
    {
        return new ClassSessionResponse(id, Guid.NewGuid(), "FitLife Aarhus", Guid.NewGuid(), "Spinning", "Louise", Start, 60, 20, freeSeats, IsCancelled: false);
    }

    [GeneratedRegex("""<input type="hidden" name="_handler" value="(?<name>[^"]*)" */?>""", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HandlerField();

    private sealed class PortalFactory : WebApplicationFactory<Program>
    {
        public FakeBooking Booking { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IIdentityClient>(new FakeIdentity());
                services.AddSingleton<IBookingClient>(Booking);
            });
        }
    }

    private sealed class FakeIdentity : IIdentityClient
    {
        public Task<IReadOnlyList<AccountResponse>> GetAccountsAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This test lists no accounts.");
        }

        public Task GiveTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This test gives no role.");
        }

        public Task<TakeTraenerAnswer> TakeTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This test takes no role.");
        }

        public Task<CreateAccountAnswer> CreateAccountAsync(CreateAccountRequest request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The class schedule creates no account.");
        }

        public Task<TokenResponse?> LogInAsync(LogInRequest request, CancellationToken cancellationToken)
        {
            return Task.FromResult<TokenResponse?>(new TokenResponse("header.payload.signature", new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero)));
        }
    }

    /// <summary>
    /// Two class sessions with free seats unless a test changes them; answers like Booking: a full class session refuses a
    /// reservation, one with a free seat refuses a waitlist entry.
    /// </summary>
    private sealed class FakeBooking : IBookingClient
    {
        public IReadOnlyList<ClassSessionResponse> Sessions { get; set; } = [First, Second];

        public List<Guid> Reserved { get; } = [];

        /// <summary>Every class session a reservation or a waitlist entry was asked for, accepted or not.</summary>
        public List<Guid> Asked { get; } = [];

        public Task<IReadOnlyList<ClassSessionResponse>> GetClassSessionsAsync(DateOnly? from, DateOnly? until, CancellationToken cancellationToken)
        {
            return Task.FromResult(Sessions);
        }

        public Task<ClientResult<int?>> ReserveAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            Asked.Add(classSessionId);
            if (Sessions.Single(session => session.Id == classSessionId).FreeSeats <= 0)
            {
                return Task.FromResult(ClientResult.Problem<int?>(HttpStatusCode.Conflict, "ClassSessionFull"));
            }

            Reserved.Add(classSessionId);
            return Task.FromResult(ClientResult.Ok<int?>(null));
        }

        public Task<ClientResult<int?>> JoinWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            Asked.Add(classSessionId);
            if (Sessions.Single(session => session.Id == classSessionId).FreeSeats > 0)
            {
                return Task.FromResult(ClientResult.Problem<int?>(HttpStatusCode.Conflict, "ClassSessionNotFull"));
            }

            return Task.FromResult(ClientResult.Ok<int?>(1));
        }

        public Task<ClientResult<int?>> ScheduleClassSessionAsync(ScheduleClassSessionRequest request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("A member schedules no class session.");
        }

        public Task<ClientResult<int?>> ChangeStartAsync(Guid classSessionId, DateTimeOffset startsAt, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("A member moves no class session.");
        }

        public Task<ClientResult<int?>> ChangeCapacityAsync(Guid classSessionId, int capacity, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("A member changes no capacity.");
        }

        public Task<ClientResult<int?>> CancelClassSessionAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("A member cancels no class session.");
        }

        // /hold asks which class sessions the member holds (#1049): none here
        public Task<ParticipantsResponse> GetParticipantsAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The list isn't opened here.");
        }

        public Task<MyReservationsResponse> GetMyReservationsAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(new MyReservationsResponse([], []));
        }

        public Task<ClientResult<int?>> CancelReservationAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Only /hold is under test.");
        }

        public Task<ClientResult<int?>> LeaveWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Only /hold is under test.");
        }
    }
}
