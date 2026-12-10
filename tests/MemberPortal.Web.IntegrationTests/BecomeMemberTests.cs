using System.Net;
using MemberPortal.Web;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Membership;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>
/// Becoming a member at <c>/bliv-medlem</c> (#209): an account in Identity, a log-in, and joining in Membership, through
/// the real pipeline with fake clients that write down the calls in order.
/// </summary>
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // a new portal and cookie jar per test
public sealed class BecomeMemberTests : IDisposable
{
    private const string Password = "hemmelig-adgangskode";
    private static readonly string[] TheThreeCallsInOrder = ["POST api/identity/accounts", "POST api/identity/tokens", "POST api/membership/members"];
    private static readonly DateTimeOffset ExpiresAt = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly PortalFactory _factory = new();
    private readonly HttpClient _client;

    public BecomeMemberTests()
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
    public async Task BecomeMember_WithANewEmail_CreatesTheAccountJoinsAndRedirectsToTheDashboardLoggedIn()
    {
        // Act
        using HttpResponseMessage response = await BecomeMemberAsync().ConfigureAwait(false);

        // Assert
        Assert.That(_factory.Calls, Is.EqualTo(TheThreeCallsInOrder));
        Assert.That(_factory.Membership.AccessToken, Is.EqualTo(FakeIdentity.AccessToken), "The join didn't get the fresh token.");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(PortalForms.RedirectPath(_client, response), Is.EqualTo(PortalRoutes.Dashboard));
        Assert.That(PortalForms.SetCookie(response, PortalForms.AuthenticationCookie), Is.Not.Null);
        string page = await _client.GetStringAsync(new Uri(PortalRoutes.Dashboard, UriKind.Relative)).ConfigureAwait(false);
        Assert.That(page, Does.Contain("medlem@fitlife.test"));
    }

    [Test]
    public async Task BecomeMember_WithTheStatusPageOnTheFrontPage_ShowsTheMembershipOnTheNextPage()
    {
        // Arrange: in compose the status page owns the front page (DevTools), so a redirect to "/" showed no membership (#1100)
        using var factory = new PortalFactory(devToolsEnabled: true);
        using HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

        // Act
        using HttpResponseMessage response = await BecomeMemberAsync(client).ConfigureAwait(false);
        string page = WebUtility.HtmlDecode(await client.GetStringAsync(new Uri(PortalForms.RedirectPath(client, response) ?? "/", UriKind.Relative)).ConfigureAwait(false));

        // Assert
        Assert.That(page, Does.Contain("Mit overblik"));
        // The span carries the scoped-CSS attribute, so the status is matched after the id
        Assert.That(page, Does.Match("id=\"dashboard-membership-status\"[^>]*>Aktiv<"), "The next page doesn't show the new membership.");
        Assert.That(page, Does.Contain("<a href=\"mit-medlemskab\""), "The next page doesn't show the member's menu.");
        Assert.That(page, Does.Not.Contain("Systemstatus"));
    }

    [Test]
    public async Task BecomeMember_WhenJoiningFails_LeavesThePersonLoggedInWithTheSentence()
    {
        // Arrange
        _factory.Membership.Failure = new MembershipUnavailableException("Membership is not reachable.");

        // Act
        using HttpResponseMessage response = await BecomeMemberAsync().ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(PortalForms.SetCookie(response, PortalForms.AuthenticationCookie), Is.Not.Null);
        // Razor encodes å and ø, so the test reads the page as a browser shows it
        string page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(page, Does.Contain("Din konto er oprettet, men vi kunne ikke melde dig ind. Prøv igen."));
        Assert.That(page, Does.Contain("<a href=\"/log-ind\""), "The page has no next step for the account it just made (#1099).");
        Assert.That(page, Does.Not.Contain("<form"), "The page still asks for the account it just made.");
        Assert.That(page, Does.Not.Contain("id=\"password\""), "The page still asks for the account it just made.");
    }

    [Test]
    public async Task BecomeMember_WhenTheFirstFeeIsNotPaid_StaysOnThePageLoggedInWithTheSentence()
    {
        // Arrange
        _factory.Membership.Answer = JoinMembershipAnswer.PaymentMissing;

        // Act
        using HttpResponseMessage response = await BecomeMemberAsync().ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(PortalForms.SetCookie(response, PortalForms.AuthenticationCookie), Is.Not.Null);
        // Razor encodes å and ø, so the test reads the page as a browser shows it
        string page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(page, Does.Contain("Du er meldt ind, men betalingen mangler. Du kan ikke tilmelde dig, før den er betalt."));
        Assert.That(page, Does.Contain("<a href=\"/mit-medlemskab\""), "The page has no way to pay the missing fee (#1099).");
        Assert.That(page, Does.Not.Contain("<form"));
    }

    [Test]
    public async Task BecomeMember_WhenItFails_NeverWritesThePasswordBackIntoThePage()
    {
        // Arrange
        _factory.Identity.CreateAccountAnswer = CreateAccountAnswer.Rejected;

        // Act
        using HttpResponseMessage response = await BecomeMemberAsync().ConfigureAwait(false);

        // Assert
        // Razor encodes å and ø, so the test reads the page as a browser shows it
        string page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(page, Does.Contain("Skriv en gyldig e-mail og en adgangskode på mindst 8 tegn."));
        Assert.That(page, Does.Not.Contain(Password));
    }

    [Test]
    public async Task BecomeMember_WithoutAName_ShowsTheSentenceAndNeverWritesThePasswordBackIntoThePage()
    {
        // Act
        using HttpResponseMessage response = await BecomeMemberAsync(name: string.Empty).ConfigureAwait(false);

        // Assert
        // Razor encodes å and ø, so the test reads the page as a browser shows it
        string page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(page, Does.Contain("Skriv dit navn."));
        Assert.That(page, Does.Not.Contain(Password));
    }

    [Test]
    public async Task BecomeMember_WithAnEmailThatIsTaken_NeverWritesThePasswordBackIntoThePage()
    {
        // Arrange
        _factory.Identity.CreateAccountAnswer = CreateAccountAnswer.EmailAlreadyTaken;

        // Act
        using HttpResponseMessage response = await BecomeMemberAsync().ConfigureAwait(false);

        // Assert
        string page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(page, Does.Contain(ErrorSentences.EmailAlreadyTaken));
        Assert.That(page, Does.Not.Contain(Password));
    }

    private Task<HttpResponseMessage> BecomeMemberAsync(string name = "Mette Medlem")
    {
        return BecomeMemberAsync(_client, name);
    }

    private static async Task<HttpResponseMessage> BecomeMemberAsync(HttpClient client, string name = "Mette Medlem")
    {
        string page = await client.GetStringAsync(new Uri("/bliv-medlem", UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields[PortalForms.FieldName(page, "bliv-medlem", "name")] = name;
        fields[PortalForms.FieldName(page, "bliv-medlem", "email")] = "medlem@fitlife.test";
        fields[PortalForms.FieldName(page, "bliv-medlem", "password")] = Password;
        using var form = new FormUrlEncodedContent(fields);
        return await client.PostAsync(new Uri("/bliv-medlem", UriKind.Relative), form).ConfigureAwait(false);
    }

    private sealed class FakeIdentity(List<string> calls) : IIdentityClient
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

        public const string AccessToken = "header.payload.signature-for-the-test";

        public CreateAccountAnswer CreateAccountAnswer { get; set; } = CreateAccountAnswer.Created;

        public Task<CreateAccountAnswer> CreateAccountAsync(CreateAccountRequest request, CancellationToken cancellationToken)
        {
            calls.Add("POST api/identity/accounts");
            return Task.FromResult(CreateAccountAnswer);
        }

        public Task<TokenResponse?> LogInAsync(LogInRequest request, CancellationToken cancellationToken)
        {
            calls.Add("POST api/identity/tokens");
            return Task.FromResult<TokenResponse?>(new TokenResponse(AccessToken, ExpiresAt));
        }
    }

    private sealed class FakeMembership(List<string> calls) : IMembershipClient
    {
        public Task<Guid?> GetMemberIdAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This test looks up no member.");
        }

        public Exception? Failure { get; set; }

        public JoinMembershipAnswer Answer { get; set; } = JoinMembershipAnswer.Joined;

        public string? AccessToken { get; private set; }

        // Set by a join that succeeded, as Membership would
        private MyMembershipResponse? Membership { get; set; }

        public Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This page shows no names.");
        }

        public Task<JoinMembershipAnswer> JoinAsync(string? accessToken, string? name, CancellationToken cancellationToken)
        {
            calls.Add("POST api/membership/members");
            AccessToken = accessToken;
            if (Failure is not null)
            {
                return Task.FromException<JoinMembershipAnswer>(Failure);
            }

            if (Answer == JoinMembershipAnswer.Joined)
            {
                Membership = new MyMembershipResponse(Guid.NewGuid(), "Standard", "Active", IsActive: true, new DateOnly(2026, 12, 2));
            }

            return Task.FromResult(Answer);
        }

        public Task<MyMembershipResponse?> GetMyMembershipAsync(CancellationToken cancellationToken)
        {
            calls.Add("GET api/membership/members/me");
            return Task.FromResult(Membership);
        }

        public Task<ClientResult<MyMembershipResponse>> PayAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Becoming a member pays nothing.");
        }

        public Task<ClientResult<MyMembershipResponse>> PauseAsync(PauseRequest request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Becoming a member pauses nothing.");
        }

        public Task<ClientResult<MyMembershipResponse>> EndPauseAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Becoming a member ends no pause.");
        }

        public Task<ClientResult<DateOnly>> CancelAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Becoming a member cancels nothing.");
        }

        public Task<ClientResult<MyMembershipResponse>> WithdrawCancellationAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Becoming a member takes no cancellation back.");
        }
    }

    /// <summary>A member without reservations: the dashboard after joining.</summary>
    private sealed class FakeBooking : IBookingClient
    {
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
            throw new NotSupportedException("Becoming a member cancels nothing.");
        }

        public Task<ClientResult<int?>> LeaveWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Becoming a member leaves no waitlist.");
        }

        public Task<IReadOnlyList<ClassSessionResponse>> GetClassSessionsAsync(DateOnly? from, DateOnly? until, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Becoming a member lists no class sessions.");
        }

        public Task<ClientResult<int?>> ReserveAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Becoming a member reserves nothing.");
        }

        public Task<ClientResult<int?>> JoinWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Becoming a member joins no waitlist.");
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

    private sealed class PortalFactory : WebApplicationFactory<Program>
    {
        private readonly bool _devToolsEnabled;

        // DevTools on puts the status page on the front page, as in compose
        public PortalFactory(bool devToolsEnabled = false)
        {
            _devToolsEnabled = devToolsEnabled;
            Identity = new FakeIdentity(Calls);
            Membership = new FakeMembership(Calls);
        }

        public List<string> Calls { get; } = [];

        public FakeIdentity Identity { get; }

        public FakeMembership Membership { get; }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("DevTools:Enabled", _devToolsEnabled.ToString());
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IIdentityClient>(Identity);
                services.AddSingleton<IMembershipClient>(Membership);
                services.AddSingleton<IBookingClient>(new FakeBooking());
            });
        }
    }
}
