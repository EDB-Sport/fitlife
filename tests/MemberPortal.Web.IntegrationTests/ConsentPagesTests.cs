using System.Net;
using FitLife.Authentication;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Training;
using MemberPortal.Web.Components.Pages.Training;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>
/// <c>/mit-samtykke</c> through the real pipeline (#1327): the page needs a log-in, it shows the member's personlige
/// trænere with their Samtykke and the log of reads, and the give and withdraw forms post with the antiforgery token.
/// </summary>
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // a new portal and cookie jar per test
public sealed class ConsentPagesTests : IDisposable
{
    private const string Password = "hemmelig-adgangskode";
    private const string ConsentPage = "/mit-samtykke";
    private static readonly Guid Trainer = new("9c8b7a6d-5e4f-4a3b-8c2d-1e0f9a8b7c6d");
    private static readonly Guid Member = new("11111111-1111-4111-8111-111111111111");
    private static readonly DateTimeOffset ProgramStarted = new(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(1));
    private static readonly DateTimeOffset ReadAt = new(2026, 12, 3, 8, 0, 0, TimeSpan.FromHours(1));

    private readonly PortalFactory _factory = new();
    private readonly HttpClient _client;

    public ConsentPagesTests()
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
    public async Task ConsentPage_WithoutLogIn_RedirectsToLogInd()
    {
        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri(ConsentPage, UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(PortalForms.RedirectPath(_client, response), Is.EqualTo("/log-ind"));
        });
    }

    [Test]
    public async Task ConsentPage_AsAMember_ShowsTheTrainersTheirSamtykkeAndTheReadLog()
    {
        // Arrange
        _factory.Training.MyPrograms = [new TrainingProgramResponse(Member, Trainer, ProgramStarted, [], Active: true)];
        _factory.Training.Reads = [new HealthDataReadResponse(Trainer, ReadAt)];
        await LogInAsync().ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri(ConsentPage, UriKind.Relative)).ConfigureAwait(false);
        string page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(page, Does.Contain(TrainingTexts.ConsentHeading));
            Assert.That(page, Does.Contain("PT-forløb fra <time>01-12-2026</time>"));
            Assert.That(page, Does.Contain(TrainingTexts.GiveConsent));
            Assert.That(page, Does.Contain("Læst af din personlige træner (PT-forløb fra 01-12-2026)"));
            Assert.That(page, Does.Contain("03-12-2026 08:00"));
        });
    }

    [Test]
    public async Task GiveConsent_WithTheFieldsTheBrowserSends_GivesItToThatTrainer()
    {
        // Arrange: the PT-forløb puts the button on the page
        _factory.Training.MyPrograms = [new TrainingProgramResponse(Member, Trainer, ProgramStarted, [], Active: true)];
        await LogInAsync().ConfigureAwait(false);

        // Act
        (HttpResponseMessage response, string page) = await PostAsync(MyConsents.GiveFormName, "GiveTrainerId", Trainer).ConfigureAwait(false);

        // Assert
        using (response)
        {
            Assert.Multiple(() =>
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(_factory.Training.Given, Is.EqualTo(new[] { Trainer }));
                Assert.That(page, Does.Contain(TrainingTexts.ConsentGiven));
            });
        }
    }

    [Test]
    public async Task WithdrawConsent_WithTheFieldsTheBrowserSends_WithdrawsItFromThatTrainer()
    {
        // Arrange
        _factory.Training.MyPrograms = [new TrainingProgramResponse(Member, Trainer, ProgramStarted, [], Active: true)];
        _factory.Training.Consents = [new ConsentResponse(Trainer, ProgramStarted)];
        await LogInAsync().ConfigureAwait(false);

        // Act
        (HttpResponseMessage response, string page) = await PostAsync(MyConsents.WithdrawFormName, "WithdrawTrainerId", Trainer).ConfigureAwait(false);

        // Assert
        using (response)
        {
            Assert.Multiple(() =>
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(_factory.Training.Withdrawn, Is.EqualTo(new[] { Trainer }));
                Assert.That(page, Does.Contain(TrainingTexts.ConsentWithdrawn));
            });
        }
    }

    [Test]
    public async Task GiveConsent_WhenTrainingRefusesWithACode_ShowsThatCodesSentence()
    {
        // Arrange
        _factory.Training.GiveAnswer = ClientResult.Problem<int?>(HttpStatusCode.NotFound, "NotAMember");
        await LogInAsync().ConfigureAwait(false);

        // Act
        (HttpResponseMessage response, string page) = await PostAsync(MyConsents.GiveFormName, "GiveTrainerId", Trainer).ConfigureAwait(false);

        // Assert
        using (response)
        {
            Assert.That(page, Does.Contain(TrainingTexts.ConsentNotAMember));
        }
    }

    [Test]
    public async Task WithdrawConsent_WhenTrainingRefusesWithACode_ShowsThatCodesSentence()
    {
        // Arrange
        _factory.Training.WithdrawAnswer = ClientResult.Problem<int?>(HttpStatusCode.NotFound, "ConsentNotGiven");
        await LogInAsync().ConfigureAwait(false);

        // Act
        (HttpResponseMessage response, string page) = await PostAsync(MyConsents.WithdrawFormName, "WithdrawTrainerId", Trainer).ConfigureAwait(false);

        // Assert
        using (response)
        {
            Assert.That(page, Does.Contain(TrainingTexts.ConsentNotGiven));
        }
    }

    [Test]
    public async Task GiveConsent_WithoutTheAntiforgeryToken_IsRefused()
    {
        // Arrange
        await LogInAsync().ConfigureAwait(false);
        var fields = new Dictionary<string, string>(StringComparer.Ordinal) { ["_handler"] = MyConsents.GiveFormName, ["GiveTrainerId"] = Trainer.ToString() };

        // Act
        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri(ConsentPage, UriKind.Relative), form).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(_factory.Training.Given, Is.Empty);
        });
    }

    // What the browser sends for one button: the form's hidden fields from the page, its name, and the button's name and value
    private async Task<(HttpResponseMessage Response, string Page)> PostAsync(string formName, string button, Guid trainerId)
    {
        string page = await _client.GetStringAsync(new Uri(ConsentPage, UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields["_handler"] = formName;
        fields[button] = trainerId.ToString();
        using var form = new FormUrlEncodedContent(fields);
        HttpResponseMessage response = await _client.PostAsync(new Uri(ConsentPage, UriKind.Relative), form).ConfigureAwait(false);
        string answer = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        return (response, answer);
    }

    private async Task LogInAsync()
    {
        string page = await _client.GetStringAsync(new Uri("/log-ind", UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields[PortalForms.FieldName(page, "log-ind", "email")] = "medlem@fitlife.test";
        fields[PortalForms.FieldName(page, "log-ind", "password")] = Password;
        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri("/log-ind", UriKind.Relative), form).ConfigureAwait(false);
    }

    private sealed class PortalFactory : WebApplicationFactory<Program>
    {
        public FakeTraining Training { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IIdentityClient>(new FakeIdentity());
                services.AddSingleton<ITrainingClient>(Training);
            });
        }
    }

    /// <summary>Identity: a log-in as the member, with an unsigned token whose role the cookie reads (#774).</summary>
    private sealed class FakeIdentity : IIdentityClient
    {
        private static readonly DateTimeOffset ExpiresAt = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public Task<TokenResponse?> LogInAsync(LogInRequest request, CancellationToken cancellationToken)
        {
            var claims = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                [FitLifeJwt.AccountIdClaim] = Guid.NewGuid().ToString(),
                [FitLifeJwt.RoleClaim] = new[] { FitLifeRoles.Medlem },
            };
            string token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor { Claims = claims });
            return Task.FromResult<TokenResponse?>(new TokenResponse(token, ExpiresAt));
        }

        public Task<CreateAccountAnswer> CreateAccountAsync(CreateAccountRequest request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The consent page creates no account.");
        }

        public Task<IReadOnlyList<AccountResponse>> GetAccountsAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The consent page lists no accounts.");
        }

        public Task GiveTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The consent page gives no role.");
        }

        public Task<TakeTraenerAnswer> TakeTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The consent page takes no role.");
        }
    }

    /// <summary>Training: the member's PT-forløb, consents and reads as set, and what the page gave and withdrew.</summary>
    private sealed class FakeTraining : ITrainingClient
    {
        public IReadOnlyList<TrainingProgramResponse> MyPrograms { get; set; } = [];

        public IReadOnlyList<ConsentResponse> Consents { get; set; } = [];

        public IReadOnlyList<HealthDataReadResponse> Reads { get; set; } = [];

        public ClientResult<int?> GiveAnswer { get; set; } = ClientResult.Ok<int?>(null);

        public ClientResult<int?> WithdrawAnswer { get; set; } = ClientResult.Ok<int?>(null);

        public List<Guid> Given { get; } = [];

        public List<Guid> Withdrawn { get; } = [];

        public Task<IReadOnlyList<TrainingProgramResponse>> GetMyTrainingProgramsAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(MyPrograms);
        }

        public Task<IReadOnlyList<ConsentResponse>> GetMyConsentsAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(Consents);
        }

        public Task<IReadOnlyList<HealthDataReadResponse>> GetMyHealthDataReadsAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(Reads);
        }

        public Task<ClientResult<int?>> GiveConsentAsync(Guid trainerId, CancellationToken cancellationToken)
        {
            Given.Add(trainerId);
            return Task.FromResult(GiveAnswer);
        }

        public Task<ClientResult<int?>> WithdrawConsentAsync(Guid trainerId, CancellationToken cancellationToken)
        {
            Withdrawn.Add(trainerId);
            return Task.FromResult(WithdrawAnswer);
        }

        public Task<IReadOnlyList<AvailableTimeResponse>> GetMyAvailableTimesAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The consent page reads no ledige tider.");
        }

        public Task<ClientResult<int?>> AddAvailableTimeAsync(AddAvailableTimeRequest request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The consent page adds no ledig tid.");
        }

        public Task<ClientResult<int?>> RemoveAvailableTimeAsync(Guid id, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The consent page removes no ledig tid.");
        }

        public Task<IReadOnlyList<TrainingProgramResponse>> GetTrainersTrainingProgramsAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The consent page reads the member's own PT-forløb.");
        }

        public Task<ClientResult<int?>> StartTrainingProgramAsync(Guid memberId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The consent page starts no PT-forløb.");
        }

        public Task<ClientResult<int?>> AddTrainingSessionAsync(Guid memberId, DateTimeOffset start, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The consent page adds no træningspas.");
        }

        public Task<ClientResult<int?>> RecordTrainingDataAsync(Guid memberId, Guid sessionId, TrainingData data, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The consent page writes no træningsdata.");
        }

        public Task<ClientResult<int?>> RecordHealthDataAsync(Guid memberId, Guid sessionId, HealthData data, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The consent page writes no helbredsdata.");
        }

        public Task<byte[]> GetMyTrainingDataExportAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The consent page exports no træningsdata.");
        }
    }
}
