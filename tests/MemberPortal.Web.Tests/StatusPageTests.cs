using AngleSharp.Dom;
using Bunit;
using FitLife.Authentication;
using MemberPortal.Web.Authentication;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Pages;
using MemberPortal.Web.DevTools;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The status page: one row per service, with its version, up or down, and the response time (#714, #716),
/// RabbitMQ's queues with their message and consumer counts (#715), the feature progress from the generated
/// file (#723), the log-in as a demo account (#718), and the Booking flow buttons (#719; what they do: StatusPageBookingFlowTests).
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class StatusPageTests : BunitContext
{
    private static readonly string[] UpAndDownRows = ["Booking | 0.1.0 | oppe | 12 ms", "Membership | 1.2.3 | nede | 1530 ms"];
    private static readonly string[] NoAnswerRows = ["Identity | – | nede | –"];
    private static readonly string[] Columns = ["Service", "Version", "Status", "Svartid"];
    private static readonly string[] QueueRowsWithCounts = ["booking.reservation-made | 3 | 1", "notification.reservation-made | 0 | 2"];
    private static readonly string[] MilestoneLines = ["M1: 2 åbne, 3 lukkede", "M2: 0 åbne, 1 lukkede"];
    private static readonly string[] FlowButtons = ["List hold", "Reserve", "Join waitlist", "Cancel"];
    private static readonly string[] MembershipFlowButtons = ["Bliv medlem", "Betal nu", "Pause", "Afslut pause", "Opsig"];
    private static readonly string[] DemoButtons = ["Log ind som demo-Medlem", "Log ind som demo-Træner", "Log ind som demo-Admin"];

    // The commands as deploy/compose/README.md and tests/postman/README.md show them
    private static readonly string[] HowToRunCommands =
    [
        "cd deploy/compose && cp .env.example .env && docker compose up -d --wait",
        "npx newman run tests/postman/mocks/account-registration.mock-tests.postman_collection.json \\ " +
            "-e tests/postman/environments/local.postman_environment.json",
        "cd deploy/compose && docker compose run --rm newman",
    ];

    // The two links that are not on the gateway: the ports a stack with PORT_OFFSET=100 has (#585), so the
    // test proves the page reads them from configuration and doesn't hard-code them
    private static readonly string[] HowToRunLinks =
    [
        "Grafana | /grafana/",
        "RabbitMQ management | http://localhost:15772",
        "Scalar for Booking | /api/booking/scalar/v1",
        "Scalar for Identity | /api/identity/scalar/v1",
        "Scalar for Membership | /api/membership/scalar/v1",
        "Scalar for Notification | /api/notification/scalar/v1",
        "Vault | http://localhost:8300",
    ];
    private const string AccountId = "3f2504e0-4f89-11d3-9a0c-0305e82c3301";

    private readonly FakeServiceStatusReader _reader = new();
    private readonly FakeQueueStatusReader _queueReader = new();
    private readonly FakeCookie _cookie = new();
    private FakeIdentityClient _identity = new(token: null);
    private readonly string _featuresPath = Path.Combine(Path.GetTempPath(), $"fitlife-features-{Guid.NewGuid():N}.json");
    private readonly string _reportPath = Path.Combine(Path.GetTempPath(), $"fitlife-newman-{Guid.NewGuid():N}.html");

    public StatusPageTests()
    {
        Services.AddSingleton<IServiceStatusReader>(_reader);
        Services.AddSingleton<IQueueStatusReader>(_queueReader);
        // The real reader and registration: the tests write (or don't write) the file the script generates
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [FeatureStatusReader.FeatureStatusPathConfigurationKey] = _featuresPath,
                // The smoke collection's report (#724): the tests write (or don't write) the file Newman writes
                [NewmanReport.PathConfigurationKey] = _reportPath,
                // The status page's two host links (#717): a stack with PORT_OFFSET=100 is on these ports (#585)
                ["DevTools:Links:RabbitMqManagementUrl"] = "http://localhost:15772",
                ["DevTools:Links:VaultUrl"] = "http://localhost:8300",
                ["DevTools:DemoMedlemPassword"] = "the-medlem-setting",
                ["DevTools:DemoTraenerPassword"] = "the-traener-setting",
                ["DevTools:DemoAdminPassword"] = "the-admin-setting",
            })
            .Build());
        Services.AddFeatureStatusReader();
        // Resolved at the first render, so a test can set its own answer from Identity first
        Services.AddSingleton<IIdentityClient>(_ => _identity);
        Services.AddSingleton<IBookingClient>(new FakeBookingClient());
        Services.AddSingleton<IMembershipClient>(new FakeMembershipClient());
        Services.AddSingleton(TimeProvider.System);
    }

    [TearDown]
    public void RemoveTheFeatureStatusFile()
    {
        File.Delete(_featuresPath);
        File.Delete(_reportPath);
    }

    [Test]
    public void StatusPage_ShowsEachServiceWithItsVersionUpOrDownAndResponseTime()
    {
        // Arrange
        _reader.Statuses =
        [
            new ServiceStatus("Booking", IsUp: true, TimeSpan.FromMilliseconds(12.4), Version: "0.1.0"),
            new ServiceStatus("Membership", IsUp: false, TimeSpan.FromMilliseconds(1530), Version: "1.2.3"),
        ];

        // Act
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert
        Assert.That(Rows(cut), Is.EqualTo(UpAndDownRows));
    }

    [Test]
    public void StatusPage_AServiceThatDoesNotAnswer_ShowsNedeWithoutAVersion()
    {
        // Arrange
        _reader.Statuses = [new ServiceStatus("Identity", IsUp: false, ResponseTime: null)];

        // Act
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert
        Assert.That(Rows(cut), Is.EqualTo(NoAnswerRows));
    }

    [Test]
    public void StatusPage_NamesItsColumns()
    {
        // Act
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert
        Assert.That(cut.FindAll("#services thead th").Select(header => header.TextContent), Is.EqualTo(Columns));
    }

    [Test]
    public void StatusPage_ShowsEachQueueWithMessagesAndConsumers()
    {
        // Arrange
        _queueReader.Queues =
        [
            new QueueStatus("booking.reservation-made", Messages: 3, Consumers: 1),
            new QueueStatus("notification.reservation-made", Messages: 0, Consumers: 2),
        ];

        // Act
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert
        Assert.That(QueueRows(cut), Is.EqualTo(QueueRowsWithCounts));
    }

    [Test]
    public void StatusPage_WhenRabbitMqIsUnreachable_ShowsIkkeTilgaengelig()
    {
        // Arrange
        _queueReader.Queues = null;

        // Act
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert
        Assert.That(cut.Find("#rabbitmq-queues").TextContent, Does.Contain("ikke tilgængelig"));
        Assert.That(cut.FindAll("#rabbitmq-queues tbody tr"), Is.Empty);
    }

    [Test]
    public void StatusPage_WithoutTheFile_SaysNotGenerated()
    {
        // Act: the reader's setting names a file that was never generated
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert
        Assert.That(cut.Find(".feature-status-empty").TextContent.Trim(), Is.EqualTo("ikke genereret"));
    }

    [Test]
    public void StatusPage_WithAFile_ShowsOneLinePerMilestone()
    {
        // Arrange
        File.WriteAllText(_featuresPath, """
            {
              "milestones": [
                {"title": "M1", "open": 2, "closed": 3, "issues": [{"number": 723, "title": "Feature status"}]},
                {"title": "M2", "open": 0, "closed": 1, "issues": []}
              ]
            }
            """);

        // Act
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert: the reader reads the file asynchronously, so wait for the list first. An Assert.That inside
        // WaitForAssertion fails the test on its first miss: NUnit keeps that failure, also when a retry passes
        cut.WaitForElement(".feature-status");
        Assert.That(
            cut.FindAll(".feature-status li").Select(line => line.TextContent.Trim()),
            Is.EqualTo(MilestoneLines));
    }

    [Test]
    public void StatusPage_WithIssuesWithoutAMilestone_ShowsThemLikeAMilestone()
    {
        // Arrange: the script's last entry for the open issues without a milestone (#821)
        File.WriteAllText(_featuresPath, """
            {
              "milestones": [
                {"title": "Uden milestone", "open": 2, "closed": 0, "issues": [{"number": 13, "title": "Loose"}]}
              ]
            }
            """);

        // Act
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert
        cut.WaitForElement(".feature-status");
        Assert.That(
            cut.Find(".feature-status li").TextContent.Trim(),
            Is.EqualTo("Uden milestone: 2 åbne, 0 lukkede"));
    }

    [Test]
    public void StatusPage_HasOneDemoLogInButtonPerRole()
    {
        // Act
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert
        Assert.That(cut.FindAll("#demo-log-ind button[type=submit]").Select(button => button.TextContent.Trim()), Is.EqualTo(DemoButtons));
    }

    [Test]
    public void StatusPage_HasTheBookingFlowButtons()
    {
        // Act
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert
        Assert.That(cut.FindAll("#booking-flow button[type=submit]").Select(button => button.TextContent.Trim()), Is.EqualTo(FlowButtons));
    }

    [Test]
    public void StatusPage_HasTheMembershipFlowButtons()
    {
        // Act
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert
        Assert.That(cut.FindAll("#membership-flow button[type=submit]").Select(button => button.TextContent.Trim()), Is.EqualTo(MembershipFlowButtons));
    }

    [Test]
    public void StatusPage_ShowsTheHowToRunBoxAndTheLinks()
    {
        // Act
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert: the commands as the READMEs show them, and the links a teammate needs
        IElement box = cut.Find("#how-to-run");
        Assert.That(box.QuerySelectorAll("pre code").Select(code => SingleLine(code.TextContent)), Is.EqualTo(HowToRunCommands));
        Assert.That(box.QuerySelectorAll("a").Select(LinkAndAddress), Is.EqualTo(HowToRunLinks));
    }

    [Test]
    public void StatusPage_WithAReport_LinksIt()
    {
        // Arrange: `docker compose run --rm newman` has written the smoke collection's report (#724)
        File.WriteAllText(_reportPath, "<html></html>");

        // Act
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert
        IElement smoke = cut.Find("#how-to-run #smoke-run");
        Assert.That(SingleLine(smoke.QuerySelector("pre code")!.TextContent), Is.EqualTo("cd deploy/compose && docker compose run --rm newman"));
        Assert.That(smoke.QuerySelectorAll("a").Select(LinkAndAddress), Is.EqualTo(new[] { "Rapport fra smoke-samlingen | /status/newman-rapport" }));
    }

    [Test]
    public void StatusPage_WithoutAReport_ShowsOnlyTheCommand()
    {
        // Act: no report file, as before the first run
        IRenderedComponent<StatusPage> cut = Render<StatusPage>();

        // Assert
        IElement smoke = cut.Find("#how-to-run #smoke-run");
        Assert.That(SingleLine(smoke.QuerySelector("pre code")!.TextContent), Is.EqualTo("cd deploy/compose && docker compose run --rm newman"));
        Assert.That(smoke.QuerySelectorAll("a"), Is.Empty);
    }

    [Test]
    public void StatusPage_LoginAsDemoMember_ShowsTheRolesFromTheToken()
    {
        // Arrange & Act
        IRenderedComponent<StatusPage> next = LogInAsDemoAndOpenTheNextPage(FitLifeRoles.Medlem, Token(FitLifeRoles.Medlem));

        // Assert
        Assert.That(_identity.Request, Is.EqualTo(new LogInRequest("medlem@fitlife.example", "the-medlem-setting")));
        Assert.That(next.Find("#demo-log-ind .token-roles").TextContent, Is.EqualTo("Medlem"));
        Assert.That(next.Find("#demo-log-ind .token-account-id").TextContent, Is.EqualTo(AccountId));
    }

    [Test]
    public void StatusPage_LoginAsDemoTraener_ShowsTheRolesFromTheToken()
    {
        // Arrange & Act
        IRenderedComponent<StatusPage> next = LogInAsDemoAndOpenTheNextPage(FitLifeRoles.Traener, Token(FitLifeRoles.Traener));

        // Assert
        Assert.That(_identity.Request, Is.EqualTo(new LogInRequest("traener@fitlife.example", "the-traener-setting")));
        Assert.That(next.Find("#demo-log-ind .token-roles").TextContent, Is.EqualTo("Træner"));
        Assert.That(next.Find("#demo-log-ind .token-account-id").TextContent, Is.EqualTo(AccountId));
    }

    [Test]
    public void StatusPage_LoginAsDemoAdmin_ShowsTheRolesFromTheToken()
    {
        // Arrange & Act: two roles in the token, so the page can only show them by reading the token
        IRenderedComponent<StatusPage> next = LogInAsDemoAndOpenTheNextPage(FitLifeRoles.Admin, Token(FitLifeRoles.Admin, FitLifeRoles.Traener));

        // Assert
        Assert.That(_identity.Request, Is.EqualTo(new LogInRequest("admin@fitlife.example", "the-admin-setting")));
        Assert.That(next.Find("#demo-log-ind .token-roles").TextContent, Is.EqualTo("Admin, Træner"));
        Assert.That(next.Find("#demo-log-ind .token-account-id").TextContent, Is.EqualTo(AccountId));
    }

    [Test]
    public void StatusPage_DemoLogIn_SignsInWithTheCookieAndGoesToTheFrontPage()
    {
        // Arrange
        string token = Token(FitLifeRoles.Medlem);

        // Act
        LogInAsDemoAndOpenTheNextPage(FitLifeRoles.Medlem, token);

        // Assert
        Assert.That(_cookie.Ticket?.AuthenticationScheme, Is.EqualTo(CookieAuthenticationDefaults.AuthenticationScheme));
        Assert.That(_cookie.Ticket?.Principal.IsInRole(FitLifeRoles.Medlem), Is.True);
        Assert.That(_cookie.Ticket?.Properties.GetTokenValue(PortalAuthentication.AccessTokenName), Is.EqualTo(token));
        Assert.That(new Uri(Services.GetRequiredService<NavigationManager>().Uri).AbsolutePath, Is.EqualTo(PortalRoutes.FrontPage));
    }

    [Test]
    public void StatusPage_DemoLogIn_NeverWritesTheTokenToThePage()
    {
        // Arrange
        string token = Token(FitLifeRoles.Admin);

        // Act
        IRenderedComponent<StatusPage> next = LogInAsDemoAndOpenTheNextPage(FitLifeRoles.Admin, token);

        // Assert
        Assert.That(next.Markup, Does.Contain(AccountId));
        Assert.That(next.Markup, Does.Not.Contain(token));
    }

    [Test]
    public void StatusPage_LoginAsDemoMember_WhenIdentitySaysNo_ShowsTheSentence()
    {
        // Arrange: Identity answers 401
        _identity = new FakeIdentityClient(token: null);
        IRenderedComponent<StatusPage> cut = RenderRequest();

        // Act
        LogInAs(cut, FitLifeRoles.Medlem);

        // Assert
        Assert.That(cut.Find("#demo-log-ind [role=alert]").TextContent, Is.EqualTo(ErrorSentences.Generic));
        Assert.That(_cookie.Ticket, Is.Null);
    }

    [Test]
    public void StatusPage_LoginAsDemoMember_WhenIdentityIsUnavailable_ShowsTheSentence()
    {
        // Arrange
        _identity = new FakeIdentityClient(new IdentityUnavailableException("Identity can't be reached."));
        IRenderedComponent<StatusPage> cut = RenderRequest();

        // Act
        LogInAs(cut, FitLifeRoles.Medlem);

        // Assert
        Assert.That(cut.Find("#demo-log-ind [role=alert]").TextContent, Is.EqualTo(ErrorSentences.Generic));
        Assert.That(_cookie.Ticket, Is.Null);
    }

    // A log-in is two requests: the form post signs in with the cookie and redirects, and the next request shows the token
    private IRenderedComponent<StatusPage> LogInAsDemoAndOpenTheNextPage(string button, string token)
    {
        _identity = new FakeIdentityClient(new TokenResponse(token, new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero)));
        LogInAs(RenderRequest(), button);
        return RenderRequest();
    }

    private IRenderedComponent<StatusPage> RenderRequest()
    {
        HttpContext request = _cookie.Request();
        return Render<StatusPage>(parameters => parameters.AddCascadingValue(request));
    }

    private static void LogInAs(IRenderedComponent<StatusPage> cut, string role)
    {
        cut.Find($"#demo-log-ind form[data-role='{role}']").Submit();
    }

    // An unsigned token: the portal reads the claims of the token Identity just gave it, and never checks the signature
    private static string Token(params string[] roles)
    {
        var claims = new Dictionary<string, object>(StringComparer.Ordinal) { [FitLifeJwt.AccountIdClaim] = AccountId, [FitLifeJwt.RoleClaim] = roles };
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor { Claims = claims });
    }

    private static string[] Rows(IRenderedComponent<StatusPage> cut)
    {
        return [.. cut.FindAll("tbody tr").Select(Row)];
    }

    private static string[] QueueRows(IRenderedComponent<StatusPage> cut)
    {
        return [.. cut.FindAll("#rabbitmq-queues tbody tr").Select(Row)];
    }

    private static string Row(IElement row)
    {
        return string.Join(" | ", row.Children.Select(cell => cell.TextContent.Trim()));
    }

    // A command in a <pre> block, with its line break and indentation collapsed to single spaces
    private static string SingleLine(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static string LinkAndAddress(IElement link)
    {
        return $"{link.TextContent.Trim()} | {link.GetAttribute("href")}";
    }
}
