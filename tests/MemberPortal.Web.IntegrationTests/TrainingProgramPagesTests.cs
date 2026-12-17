using System.Net;
using FitLife.Authentication;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Clients.Notification;
using MemberPortal.Web.Clients.Training;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>
/// <c>/personale/pt-forloeb</c> and <c>/mine-pt-forloeb</c> through the real pipeline (#1331): the staff page is staff only, its
/// two forms post with the antiforgery token, and a member reads their own PT-forløb.
/// </summary>
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // a new portal and cookie jar per test
public sealed partial class TrainingProgramPagesTests : IDisposable
{
    private const string Password = "hemmelig-adgangskode";
    private const string StaffPage = "/personale/pt-forloeb";
    private static readonly Guid AnnaAccount = new("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");
    private static readonly Guid AnnaMember = new("11111111-1111-4111-8111-111111111111");

    private readonly PortalFactory _factory = new();
    private readonly HttpClient _client;

    public TrainingProgramPagesTests()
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
    public async Task StaffPage_AsAMember_RedirectsToIngenAdgang()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Medlem).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri(StaffPage, UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(PortalForms.RedirectPath(_client, response), Is.EqualTo(PortalRoutes.AccessDenied));
            Assert.That(_factory.Training.Calls, Is.Zero);
        });
    }

    [Test]
    public async Task StaffPage_StartPtForloeb_WithTheFieldTheBrowserSends_StartsItWithTheMember()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Traener).ConfigureAwait(false);

        // Act
        string answer = await PostStaffPageAsync("start-pt-forloeb", page => new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [PortalForms.FieldName(page, "start-pt-forloeb", "program-member")] = AnnaAccount.ToString(),
        }).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_factory.Training.Started, Is.EqualTo(new[] { AnnaMember }));
            Assert.That(answer, Does.Contain("PT-forløbet er startet."));
        });
    }

    [Test]
    public async Task StaffPage_TilfoejTraeningspas_WithTheFieldsTheBrowserSends_AddsItAtTheEnteredTime()
    {
        // Arrange: a PT-forløb with Anna, so the form is on the page
        _factory.Training.Programs = [new TrainingProgramResponse(AnnaMember, Guid.NewGuid(), new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(1)), [], Active: true)];
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Traener).ConfigureAwait(false);

        // Act
        string answer = await PostStaffPageAsync("tilfoej-traeningspas", page => new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [PortalForms.FieldName(page, "tilfoej-traeningspas", "session-program")] = AnnaMember.ToString(),
            [PortalForms.FieldName(page, "tilfoej-traeningspas", "session-day")] = "2026-12-12",
            [PortalForms.FieldName(page, "tilfoej-traeningspas", "session-from")] = "18:00",
        }).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_factory.Training.AddedSessions, Is.EqualTo(new[] { (AnnaMember, new DateTimeOffset(2026, 12, 12, 18, 0, 0, TimeSpan.FromHours(1))) }));
            Assert.That(answer, Does.Contain("Træningspasset er tilføjet."));
        });
    }

    [Test]
    public async Task MemberPage_AsAMember_ShowsTheirPtForloeb()
    {
        // Arrange
        _factory.Training.MyPrograms = [new TrainingProgramResponse(AnnaMember, Guid.NewGuid(), new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(1)), [], Active: true)];
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Medlem).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri("/mine-pt-forloeb", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        string page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(page, Does.Contain("PT-forløb fra 01-12-2026"));
        });
    }

    // The page's hidden fields, among them the antiforgery token, the form's name, and the fields given for the page
    private async Task<string> PostStaffPageAsync(string formName, Func<string, Dictionary<string, string>> given)
    {
        string page = await _client.GetStringAsync(new Uri(StaffPage, UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields["_handler"] = formName;
        foreach ((string name, string value) in given(page))
        {
            fields[name] = value;
        }

        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri(StaffPage, UriKind.Relative), form).ConfigureAwait(false);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }

    private async Task<HttpResponseMessage> LogInAsync(string role)
    {
        _factory.Identity.Role = role;
        string page = await _client.GetStringAsync(new Uri("/log-ind", UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields[PortalForms.FieldName(page, "log-ind", "email")] = "medlem@fitlife.test";
        fields[PortalForms.FieldName(page, "log-ind", "password")] = Password;
        using var form = new FormUrlEncodedContent(fields);
        return await _client.PostAsync(new Uri("/log-ind", UriKind.Relative), form).ConfigureAwait(false);
    }

    private sealed class FakeIdentity : IIdentityClient
    {
        public string Role { get; set; } = FitLifeRoles.Medlem;

        public Task<IReadOnlyList<AccountResponse>> GetAccountsAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyList<AccountResponse>>([new AccountResponse(AnnaAccount, "anna@fitlife.test", [FitLifeRoles.Medlem])]);
        }

        public Task GiveTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This test gives no role.");
        }

        public Task<TakeTraenerAnswer> TakeTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This test takes no role.");
        }

        private static readonly DateTimeOffset ExpiresAt = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public Task<CreateAccountAnswer> CreateAccountAsync(CreateAccountRequest request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The staff page creates no account.");
        }

        public Task<TokenResponse?> LogInAsync(LogInRequest request, CancellationToken cancellationToken)
        {
            // An unsigned token with the role, as the cookie reads it (#774)
            var claims = new Dictionary<string, object>(StringComparer.Ordinal) { [FitLifeJwt.AccountIdClaim] = Guid.NewGuid().ToString(), [FitLifeJwt.RoleClaim] = new[] { Role } };
            string token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor { Claims = claims });
            return Task.FromResult<TokenResponse?>(new TokenResponse(token, ExpiresAt));
        }
    }

    /// <summary>Membership: maps Anna's account to her member id, as <c>GET members/by-account/{accountId}</c> does for staff, and names her.</summary>
    private sealed class FakeMembership : IMembershipClient
    {
        public Guid? AccountId { get; private set; }

        public Task<Guid?> GetMemberIdAsync(Guid accountId, CancellationToken cancellationToken)
        {
            AccountId = accountId;
            return Task.FromResult<Guid?>(accountId == AnnaAccount ? AnnaMember : null);
        }

        public Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string> { [AnnaMember] = "Anna Hansen" });
        }

        public Task<JoinMembershipAnswer> JoinAsync(string? accessToken, string? name, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The PT-forløb page only looks up member ids and names.");
        }

        public Task<MyMembershipResponse?> GetMyMembershipAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The PT-forløb page only looks up member ids and names.");
        }

        public Task<ClientResult<MyMembershipResponse>> PayAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The PT-forløb page only looks up member ids and names.");
        }

        public Task<ClientResult<MyMembershipResponse>> PauseAsync(PauseRequest request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The PT-forløb page only looks up member ids and names.");
        }

        public Task<ClientResult<MyMembershipResponse>> EndPauseAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The PT-forløb page only looks up member ids and names.");
        }

        public Task<ClientResult<DateOnly>> CancelAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The PT-forløb page only looks up member ids and names.");
        }

        public Task<ClientResult<MyMembershipResponse>> WithdrawCancellationAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The PT-forløb page only looks up member ids and names.");
        }
    }

    /// <summary>Training: the PT-forløb as set, and what the pages started and added.</summary>
    private sealed class FakeTraining : ITrainingClient
    {
        public int Calls { get; private set; }

        public IReadOnlyList<TrainingProgramResponse> Programs { get; set; } = [];

        public IReadOnlyList<TrainingProgramResponse> MyPrograms { get; set; } = [];

        public List<Guid> Started { get; } = [];

        public List<(Guid MemberId, DateTimeOffset Start)> AddedSessions { get; } = [];

        public List<(Guid MemberId, Guid SessionId, TrainingData Data)> RecordedTrainingData { get; } = [];

        public List<(Guid MemberId, Guid SessionId, HealthData Data)> RecordedHealthData { get; } = [];

        public byte[] Export { get; set; } = [];

        public Exception? ExportFailure { get; set; }

        public Task<byte[]> GetMyTrainingDataExportAsync(CancellationToken cancellationToken)
        {
            Calls++;
            if (ExportFailure is not null)
            {
                return Task.FromException<byte[]>(ExportFailure);
            }

            return Task.FromResult(Export);
        }

        public Task<IReadOnlyList<TrainingProgramResponse>> GetTrainersTrainingProgramsAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Programs);
        }

        public Task<IReadOnlyList<TrainingProgramResponse>> GetMyTrainingProgramsAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(MyPrograms);
        }

        public Task<ClientResult<int?>> StartTrainingProgramAsync(Guid memberId, CancellationToken cancellationToken)
        {
            Started.Add(memberId);
            return Task.FromResult(ClientResult.Ok<int?>(null));
        }

        public Task<ClientResult<int?>> AddTrainingSessionAsync(Guid memberId, DateTimeOffset start, CancellationToken cancellationToken)
        {
            AddedSessions.Add((memberId, start));
            return Task.FromResult(ClientResult.Ok<int?>(null));
        }

        public Task<IReadOnlyList<ConsentResponse>> GetMyConsentsAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("These pages read no Samtykke.");
        }

        public Task<IReadOnlyList<HealthDataReadResponse>> GetMyHealthDataReadsAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("These pages read no log of helbredsdata reads.");
        }

        public Task<ClientResult<int?>> GiveConsentAsync(Guid trainerId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("These pages give no Samtykke.");
        }

        public Task<ClientResult<int?>> WithdrawConsentAsync(Guid trainerId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("These pages withdraw no Samtykke.");
        }

        public Task<ClientResult<int?>> RecordTrainingDataAsync(Guid memberId, Guid sessionId, TrainingData data, CancellationToken cancellationToken)
        {
            RecordedTrainingData.Add((memberId, sessionId, data));
            return Task.FromResult(ClientResult.Ok<int?>(null));
        }

        public Task<ClientResult<int?>> RecordHealthDataAsync(Guid memberId, Guid sessionId, HealthData data, CancellationToken cancellationToken)
        {
            RecordedHealthData.Add((memberId, sessionId, data));
            return Task.FromResult(ClientResult.Ok<int?>(null));
        }

        public Task<IReadOnlyList<AvailableTimeResponse>> GetMyAvailableTimesAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("These pages read no ledige tider.");
        }

        public Task<ClientResult<int?>> AddAvailableTimeAsync(AddAvailableTimeRequest request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("These pages add no ledig tid.");
        }

        public Task<ClientResult<int?>> RemoveAvailableTimeAsync(Guid id, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("These pages remove no ledig tid.");
        }
    }

    private sealed class PortalFactory : WebApplicationFactory<Program>
    {
        public FakeIdentity Identity { get; } = new();

        public FakeMembership Membership { get; } = new();

        public FakeTraining Training { get; } = new();

        public FakeNotification Notifications { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IIdentityClient>(Identity);
                services.AddSingleton<IMembershipClient>(Membership);
                services.AddSingleton<ITrainingClient>(Training);
                services.AddSingleton<INotificationClient>(Notifications);
            });
        }
    }
}
