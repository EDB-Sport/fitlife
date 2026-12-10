using System.Net;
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
/// <c>/mine-hold</c> needs a log-in, and "Afmeld" and "Forlad ventelisten" post through the real pipeline (#208, #1104).
/// The forms are always on the page, so a reservation or waitlist entry that is gone by the POST still gets its sentence.
/// </summary>
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class MyReservationsTests : IDisposable
{
    private static readonly Guid Yoga = new("11111111-1111-4111-8111-111111111111");
    private static readonly Guid Spinning = new("22222222-2222-4222-8222-222222222222");
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 17, 30, 0, TimeSpan.Zero);

    private readonly PortalFactory _factory = new();
    private readonly HttpClient _client;

    public MyReservationsTests()
    {
        // HTTPS, because the cookie is Secure; no auto-redirect, so the tests see the redirects
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Test]
    public async Task MyReservations_WithoutLogIn_RedirectsToLogInd()
    {
        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri(PortalRoutes.MyHold, UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(PortalForms.RedirectPath(_client, response), Is.EqualTo("/log-ind"));
    }

    [Test]
    public async Task MyReservations_AtTheOldAddress_RedirectsToMineHoldWithItsQuery()
    {
        // Act: an old link that asked to show who else is on a class session (#1145)
        using HttpResponseMessage response = await _client.GetAsync(new Uri($"{PortalRoutes.MyHoldBefore}?vis={Yoga}", UriKind.Relative)).ConfigureAwait(false);

        // Assert: the page moved (#1104), and the query string comes along, so the old link still works
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo($"{PortalRoutes.MyHold}?vis={Yoga}"));
        });
    }

    [Test]
    public async Task MyReservations_Afmeld_CancelsThatReservationAndShowsTheConfirmation()
    {
        // Arrange
        await LogInAsync().ConfigureAwait(false);

        // Act
        (HttpResponseMessage response, string page) = await PostAsync("afmeld", "CancelClassSessionId", Yoga).ConfigureAwait(false);

        // Assert
        using (response)
        {
            Assert.Multiple(() =>
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(_factory.Booking.Cancelled, Is.EqualTo(new[] { Yoga }));
                Assert.That(page, Does.Contain("Din tilmelding er afmeldt."));
            });
        }
    }

    [Test]
    public async Task MyReservations_Afmeld_ForAReservationNoLongerListed_ShowsTheSentence()
    {
        // Arrange: Booking no longer lists it, and answers 404 (the back button, a double click, a second tab)
        await LogInAsync().ConfigureAwait(false);
        _factory.Booking.Reservations = [];
        _factory.Booking.CancelAnswer = ClientResult.Problem<int?>(HttpStatusCode.NotFound, "NoReservation");

        // Act
        (HttpResponseMessage response, string page) = await PostAsync("afmeld", "CancelClassSessionId", Yoga).ConfigureAwait(false);

        // Assert
        using (response)
        {
            Assert.Multiple(() =>
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(page, Does.Contain("Du er ikke tilmeldt det hold."));
            });
        }
    }

    [Test]
    public async Task MyReservations_Afmeld_WhenRejectedWithACode_ShowsTheCodesSentence()
    {
        // Arrange
        await LogInAsync().ConfigureAwait(false);
        _factory.Booking.CancelAnswer = ClientResult.Problem<int?>(HttpStatusCode.ServiceUnavailable, "MembershipUnavailable");

        // Act
        (HttpResponseMessage response, string page) = await PostAsync("afmeld", "CancelClassSessionId", Yoga).ConfigureAwait(false);

        // Assert
        using (response)
        {
            Assert.That(page, Does.Contain(ErrorSentences.ForCode("MembershipUnavailable")));
        }
    }

    [Test]
    public async Task MyReservations_ForladVentelisten_LeavesThatWaitlistAndShowsTheConfirmation()
    {
        // Arrange
        await LogInAsync().ConfigureAwait(false);

        // Act
        (HttpResponseMessage response, string page) = await PostAsync("forlad-venteliste", "LeaveClassSessionId", Spinning).ConfigureAwait(false);

        // Assert
        using (response)
        {
            Assert.Multiple(() =>
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(_factory.Booking.Left, Is.EqualTo(new[] { Spinning }));
                Assert.That(page, Does.Contain("Du står ikke længere på ventelisten."));
            });
        }
    }

    [Test]
    public async Task MyReservations_ForladVentelisten_ForAnEntryNoLongerListed_ShowsTheSentence()
    {
        // Arrange
        await LogInAsync().ConfigureAwait(false);
        _factory.Booking.WaitlistEntries = [];
        _factory.Booking.LeaveAnswer = ClientResult.Problem<int?>(HttpStatusCode.NotFound, "NoWaitlistEntry");

        // Act
        (HttpResponseMessage response, string page) = await PostAsync("forlad-venteliste", "LeaveClassSessionId", Spinning).ConfigureAwait(false);

        // Assert
        using (response)
        {
            Assert.Multiple(() =>
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(page, Does.Contain("Du står ikke på ventelisten til det hold."));
            });
        }
    }

    [Test]
    public async Task MyReservations_Afmeld_WithoutTheAntiforgeryToken_IsRefused()
    {
        // Arrange
        await LogInAsync().ConfigureAwait(false);
        var fields = new Dictionary<string, string>(StringComparer.Ordinal) { ["_handler"] = "afmeld", ["CancelClassSessionId"] = Yoga.ToString() };

        // Act
        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri(PortalRoutes.MyHold, UriKind.Relative), form).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(_factory.Booking.Cancelled, Is.Empty);
        });
    }

    // What the browser sends for one button: the form's hidden fields from the page, its name, and the button's name and value
    private async Task<(HttpResponseMessage Response, string Page)> PostAsync(string formName, string button, Guid classSessionId)
    {
        string page = await _client.GetStringAsync(new Uri(PortalRoutes.MyHold, UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields["_handler"] = formName;
        fields[button] = classSessionId.ToString();
        using var form = new FormUrlEncodedContent(fields);
        HttpResponseMessage response = await _client.PostAsync(new Uri(PortalRoutes.MyHold, UriKind.Relative), form).ConfigureAwait(false);
        string answer = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        return (response, answer);
    }

    private async Task LogInAsync()
    {
        string page = await _client.GetStringAsync(new Uri("/log-ind", UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields[PortalForms.FieldName(page, "log-ind", "email")] = "medlem@fitlife.test";
        fields[PortalForms.FieldName(page, "log-ind", "password")] = "hemmelig-adgangskode";
        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri("/log-ind", UriKind.Relative), form).ConfigureAwait(false);
    }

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
        public Task<CreateAccountAnswer> CreateAccountAsync(CreateAccountRequest request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The reservations page creates no account.");
        }

        public Task<TokenResponse?> LogInAsync(LogInRequest request, CancellationToken cancellationToken)
        {
            return Task.FromResult<TokenResponse?>(new TokenResponse("header.payload.signature", new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero)));
        }

        public Task<IReadOnlyList<AccountResponse>> GetAccountsAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The reservations page lists no accounts.");
        }

        public Task GiveTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The reservations page gives no role.");
        }

        public Task<TakeTraenerAnswer> TakeTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The reservations page takes no role.");
        }
    }

    /// <summary>One reservation (Yoga) and one waitlist entry (Spinning); every cancel and leave is remembered.</summary>
    private sealed class FakeBooking : IBookingClient
    {
        public IReadOnlyList<MyReservationResponse> Reservations { get; set; } = [new MyReservationResponse(Yoga, "Yoga", "Odense", Start)];

        public IReadOnlyList<MyWaitlistEntryResponse> WaitlistEntries { get; set; } = [new MyWaitlistEntryResponse(Spinning, "Spinning", "Vejle", Start, 1)];

        public ClientResult<int?> CancelAnswer { get; set; } = ClientResult.Ok<int?>(null);

        public ClientResult<int?> LeaveAnswer { get; set; } = ClientResult.Ok<int?>(null);

        public List<Guid> Cancelled { get; } = [];

        public List<Guid> Left { get; } = [];

        public Task<ParticipantsResponse> GetParticipantsAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The list isn't opened here.");
        }

        public Task<MyReservationsResponse> GetMyReservationsAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(new MyReservationsResponse(Reservations, WaitlistEntries));
        }

        public Task<ClientResult<int?>> CancelReservationAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            Cancelled.Add(classSessionId);
            return Task.FromResult(CancelAnswer);
        }

        public Task<ClientResult<int?>> LeaveWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            Left.Add(classSessionId);
            return Task.FromResult(LeaveAnswer);
        }

        public Task<IReadOnlyList<ClassSessionResponse>> GetClassSessionsAsync(DateOnly? from, DateOnly? until, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Only /mine-hold is under test.");
        }

        public Task<ClientResult<int?>> ReserveAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Only /mine-hold is under test.");
        }

        public Task<ClientResult<int?>> JoinWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Only /mine-hold is under test.");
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
    }
}
