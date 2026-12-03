using System.Net;
using System.Security.Claims;
using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using FitLife.Authentication;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Components.Pages.Staff;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>On <c>/personale/hold</c> a Træner can change only the class sessions they lead, and those without an account (#1143).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class OwnClassSessionsTests : BunitContext
{
    private static readonly Guid Louise = new("77777777-7777-4777-8777-777777777777");
    private static readonly Guid Mikkel = new("88888888-8888-4888-8888-888888888888");
    private static readonly ClassSessionResponse Own = new(
        new Guid("11111111-1111-4111-8111-111111111111"), new Guid("aaaaaaaa-1111-4111-8111-111111111111"), "FitLife Aarhus",
        new Guid("bbbbbbbb-2222-4222-8222-222222222222"), "Spinning", "Louise", new DateTimeOffset(2026, 12, 3, 17, 30, 0, TimeSpan.Zero), 60, 20, 12,
        IsCancelled: false, Louise.ToString());

    private readonly FakeBookingClient _booking = new();
    private readonly FakeIdentityClient _identity = new((TokenResponse?)null);
    private readonly BunitAuthorizationContext _authorization;

    public OwnClassSessionsTests()
    {
        Services.AddSingleton<IBookingClient>(_booking);
        Services.AddSingleton<IIdentityClient>(_identity);
        Services.AddSingleton(TimeProvider.System);
        _identity.Accounts.Add(new AccountResponse(Louise, "louise@fitlife.test", [FitLifeRoles.Traener]));
        _identity.Accounts.Add(new AccountResponse(Guid.NewGuid(), "medlem@fitlife.test", [FitLifeRoles.Medlem]));
        _authorization = AddAuthorization();
        LogIn(FitLifeRoles.Traener);
    }

    [Test]
    public void ATraener_HasTheButtonsOnTheirOwnClassSession()
    {
        // Arrange
        _booking.ClassSessions = [Own];

        // Act and Assert
        Assert.That(Buttons(), Is.EqualTo<string[]>(["Flyt", "Ret pladser", "Aflys"]));
    }

    [Test]
    public void PersonalTraining_HasNoRetPladser()
    {
        // Arrange: it always has one seat (#1144)
        _booking.ClassSessions = [Own with { IsPersonalTraining = true }];

        // Act and Assert
        Assert.That(Buttons(), Is.EqualTo<string[]>(["Flyt", "Aflys"]));
    }

    [Test]
    public void ATraener_HasNoButtonsOnAnothersClassSession()
    {
        // Arrange
        _booking.ClassSessions = [Own with { InstructorAccountId = Mikkel.ToString() }];

        // Act and Assert
        Assert.That(Buttons(), Is.Empty);
    }

    [Test]
    public void ATraener_HasTheButtonsOnAClassSessionWithoutAnAccount()
    {
        // Arrange
        _booking.ClassSessions = [Own with { InstructorAccountId = null }];

        // Act and Assert
        Assert.That(Buttons(), Has.Count.EqualTo(3));
    }

    [Test]
    public void AnAdmin_HasTheButtonsOnEveryClassSession()
    {
        // Arrange
        LogIn(FitLifeRoles.Admin);
        _booking.ClassSessions = [Own with { InstructorAccountId = Mikkel.ToString() }];

        // Act and Assert
        Assert.That(Buttons(), Has.Count.EqualTo(3));
    }

    [Test]
    public void AnAdmin_ChoosesTheAccountThatLeadsTheClassSession()
    {
        // Arrange
        LogIn(FitLifeRoles.Admin);
        _booking.ClassSessions = [Own];
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();
        string[] choices = [.. cut.FindAll("#instructor-account option").Select(option => option.TextContent)];
        FillIn(cut);
        cut.Find("#instructor-account").Change(Louise.ToString());

        // Act
        cut.Find("form.schedule").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(choices, Is.EqualTo<string[]>(["Ingen konto", "louise@fitlife.test"]));
            Assert.That(_booking.Scheduled.Single().InstructorAccountId, Is.EqualTo(Louise.ToString()));
        });
    }

    [Test]
    public void AnAdmin_WhenIdentityIsUnavailable_CanStillSchedule()
    {
        // Arrange
        LogIn(FitLifeRoles.Admin);
        _identity.AccountsFailure = new IdentityUnavailableException("down");
        _booking.ClassSessions = [Own];
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();
        FillIn(cut);

        // Act
        cut.Find("form.schedule").Submit();

        // Assert
        Assert.That(_booking.Scheduled.Single().InstructorAccountId, Is.Null);
        Assert.That(cut.FindAll("#instructor-account option"), Has.Count.EqualTo(1));
    }

    [Test]
    public void ATraener_ChoosesNoAccount()
    {
        // Arrange
        _booking.ClassSessions = [Own];

        // Act
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();

        // Assert: Booking writes the Træner's own account
        Assert.That(cut.FindAll("#instructor-account"), Is.Empty);
    }

    [TestCase("InstructorBusy", "Instruktøren har et andet hold på det tidspunkt.")]
    [TestCase("PersonalTrainingShape", "Personlig træning varer 30 minutter og har 1 plads.")]
    [TestCase("", StaffTexts.ScheduleRejected)]
    public void Schedule_WhenBookingRejects_ShowsTheCodesSentence(string code, string sentence)
    {
        // Arrange
        _booking.ClassSessions = [Own];
        _booking.StaffAnswer = ClientResult.Problem<int?>(HttpStatusCode.Conflict, code);
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();
        FillIn(cut);

        // Act
        cut.Find("form.schedule").Submit();

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo(sentence));
    }

    [TestCase("InstructorBusy", "Instruktøren har et andet hold på det tidspunkt.")]
    [TestCase("NotYourClassSession", "Holdet er en anden træners. Du kan kun ændre dine egne hold.")]
    public void ForCode_HasTheSentence(string code, string sentence)
    {
        // Act and Assert
        Assert.That(StaffTexts.ForCode(code), Is.EqualTo(sentence));
    }

    private void LogIn(string role)
    {
        _authorization.SetAuthorized("personale@fitlife.test").SetRoles(role).SetClaims(new Claim(FitLifeJwt.AccountIdClaim, Louise.ToString()));
    }

    private List<string> Buttons()
    {
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();
        return [.. cut.FindAll("tr.class-session button").Select(AccessibleName.VisibleOf)];
    }

    private static void FillIn(IRenderedComponent<StaffClassSessions> cut)
    {
        cut.Find("#center").Change(Own.CenterId.ToString());
        cut.Find("#class-type").Change(Own.ClassTypeId.ToString());
        cut.Find("#instructor").Change("Louise");
        cut.Find("#starts-at").Change("2026-12-10T18:00");
    }
}
