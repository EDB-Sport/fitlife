using System.Net;
using System.Security.Claims;
using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using FitLife.Authentication;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Training;
using MemberPortal.Web.Components.Pages.Staff;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary><c>/personale/kalender</c>: a Træner puts ledige tider into their calendar and removes one nobody has picked (#1110).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class MyAvailableTimesTests : BunitContext
{
    private static readonly Guid Louise = new("77777777-7777-4777-8777-777777777777");
    private static readonly Guid Aarhus = new("bbbbbbbb-1111-4111-8111-111111111111");
    private static readonly AvailableTimeResponse Free = new(new Guid("22222222-2222-4222-8222-222222222222"), At(9, 0), 30, Aarhus, IsPicked: false);
    private static readonly AvailableTimeResponse Picked = new(new Guid("33333333-3333-4333-8333-333333333333"), At(10, 0), 45, Aarhus, IsPicked: true);
    private static readonly ClassSessionResponse Spinning = new(
        new Guid("11111111-1111-4111-8111-111111111111"), Aarhus, "FitLife Aarhus", Guid.NewGuid(), "Spinning", "Louise", At(17, 30), 60, 20, 20, IsCancelled: false);

    private readonly FakeTrainingClient _training = new();
    private readonly FakeBookingClient _booking = new() { ClassSessions = [Spinning] };

    public MyAvailableTimesTests()
    {
        Services.AddSingleton<ITrainingClient>(_training);
        Services.AddSingleton<IBookingClient>(_booking);
        BunitAuthorizationContext authorization = AddAuthorization();
        authorization.SetAuthorized("louise@fitlife.test").SetRoles(FitLifeRoles.Traener).SetPolicies(FitLifePolicies.TraenerOrAdmin);
        authorization.SetClaims(new Claim(FitLifeJwt.AccountIdClaim, Louise.ToString()));
    }

    [Test]
    public void WithTimes_ShowsOneSectionPerDayAndEachTimeWithItsLengthCentreAndState()
    {
        // Arrange
        _training.Answer = [Free, Picked, Free with { Id = Guid.NewGuid(), StartTime = At(9, 0).AddDays(1) }];

        // Act
        IRenderedComponent<MyAvailableTimes> cut = Render<MyAvailableTimes>();
        IElement first = cut.FindAll(".available-time")[0];

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("h1").TextContent, Is.EqualTo("Min kalender"));
            Assert.That(cut.FindAll("section.day h2").Select(day => day.TextContent), Is.EqualTo<string[]>(["03-12-2026", "04-12-2026"]));
            Assert.That(first.QuerySelector("time")?.TextContent, Is.EqualTo("09:00"));
            Assert.That(first.TextContent, Does.Contain("30 min").And.Contain("FitLife Aarhus"));
            Assert.That(first.QuerySelector(".chip")?.TextContent, Is.EqualTo("Ledig"));
        });
    }

    [Test]
    public void AFreeTime_HasAButtonThatRemovesIt()
    {
        // Arrange
        _training.Answer = [Free];

        // Act
        IElement button = Render<MyAvailableTimes>().Find(".available-time button");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(AccessibleName.VisibleOf(button), Is.EqualTo("Fjern"));
            Assert.That(AccessibleName.Of(button), Is.EqualTo("Fjern Ledig tid 03-12-2026 09:00"));
            Assert.That(button.GetAttribute("form"), Is.EqualTo(MyAvailableTimes.RemoveFormName));
            Assert.That(button.GetAttribute("value"), Is.EqualTo(Free.Id.ToString()));
        });
    }

    [Test]
    public void APickedTime_SaysSoAndHasNoButton()
    {
        // Arrange
        _training.Answer = [Picked];

        // Act
        IElement row = Render<MyAvailableTimes>().Find(".available-time");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(row.QuerySelector(".chip")?.TextContent, Is.EqualTo("Valgt"));
            Assert.That(row.QuerySelector("button"), Is.Null);
        });
    }

    [Test]
    public void WithoutAnyTime_SaysSoAndStillHasTheForm()
    {
        // Act
        IRenderedComponent<MyAvailableTimes> cut = Render<MyAvailableTimes>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Markup, Does.Contain("Du har ingen ledige tider endnu."));
            Assert.That(cut.FindAll("form.add-time"), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void WhenTrainingIsUnavailable_ShowsTheSentenceAndNoEmptyText()
    {
        // Arrange
        _training.Failure = new TrainingUnavailableException("down");

        // Act
        IRenderedComponent<MyAvailableTimes> cut = Render<MyAvailableTimes>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo("Vi kan ikke hente din kalender lige nu. Prøv igen om lidt."));
            Assert.That(cut.Markup, Does.Not.Contain("Du har ingen ledige tider endnu."));
        });
    }

    [Test]
    public void TheForm_HasTheCentresAndHalfAnHourAsTheStartingLength()
    {
        // Act
        IRenderedComponent<MyAvailableTimes> cut = Render<MyAvailableTimes>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("#at-center option").Select(option => option.TextContent), Is.EqualTo<string[]>(["Vælg center", "FitLife Aarhus"]));
            Assert.That(cut.Find("#at-length").GetAttribute("value"), Is.EqualTo("30"));
            Assert.That(cut.Find("form.add-time button").TextContent.Trim(), Is.EqualTo("Læg i kalenderen"));
        });
    }

    [Test]
    public void WhenTheCentresCantBeRead_SaysSo()
    {
        // Arrange
        _booking.Failure = new BookingUnavailableException("down");

        // Act
        IRenderedComponent<MyAvailableTimes> cut = Render<MyAvailableTimes>();

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo(StaffTexts.CentersUnavailable));
    }

    [Test]
    public void Add_SendsTheTimeAndShowsTheConfirmation()
    {
        // Arrange
        IRenderedComponent<MyAvailableTimes> cut = Render<MyAvailableTimes>();
        FillIn(cut, "09:00", "45");

        // Act
        cut.Find("form.add-time").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_training.Added, Is.EqualTo(new[] { new AddAvailableTimeRequest(At(9, 0), 45, Aarhus) }));
            Assert.That(cut.Find("[role=status]").TextContent, Is.EqualTo("Tiden er lagt i kalenderen."));
        });
    }

    [Test]
    public void Add_ShowsTheNewTimeInTheList()
    {
        // Arrange
        IRenderedComponent<MyAvailableTimes> cut = Render<MyAvailableTimes>();
        FillIn(cut, "09:00", "30");
        _training.Answer = [Free];

        // Act
        cut.Find("form.add-time").Submit();

        // Assert
        Assert.That(cut.FindAll(".available-time"), Has.Count.EqualTo(1));
    }

    [TestCase("StartNotInTheFuture", "Tiden skal ligge efter nu.")]
    [TestCase("DurationOverLimit", "Længden skal være fra 1 til 240 minutter.")]
    [TestCase("OverlapsAnotherTime", "Du har allerede en tid, der overlapper. Vælg et andet tidspunkt.")]
    [TestCase("ConcurrentChange", "Kalenderen blev ændret samtidig. Prøv igen.")]
    [TestCase("SomethingNew", "Det lykkedes ikke. Prøv igen om lidt.")]
    public void Add_WhenTrainingRefuses_ShowsThatCodesSentence(string code, string sentence)
    {
        // Arrange
        _training.AddAnswer = ClientResult.Problem<int?>(HttpStatusCode.Conflict, code);
        IRenderedComponent<MyAvailableTimes> cut = Render<MyAvailableTimes>();
        FillIn(cut, "09:00", "30");

        // Act
        cut.Find("form.add-time").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo(sentence));
            Assert.That(cut.FindAll("[role=status]"), Is.Empty);
        });
    }

    [Test]
    public void Add_WhenTrainingIsUnavailable_ShowsTheGenericSentence()
    {
        // Arrange
        _training.PostFailure = new TrainingUnavailableException("down");
        IRenderedComponent<MyAvailableTimes> cut = Render<MyAvailableTimes>();
        FillIn(cut, "09:00", "30");

        // Act
        cut.Find("form.add-time").Submit();

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo("Det lykkedes ikke. Prøv igen om lidt."));
    }

    [Test]
    public void Add_WithAnEmptyForm_AsksForEachFieldAndAsksTrainingNothing()
    {
        // Arrange
        IRenderedComponent<MyAvailableTimes> cut = Render<MyAvailableTimes>();

        // Act
        cut.Find("form.add-time").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_training.Added, Is.Empty);
            Assert.That(
                cut.FindAll(".validation-message").Select(message => message.TextContent),
                Is.EqualTo<string[]>(["Vælg et center.", "Vælg en dag.", "Vælg et tidspunkt."]));
        });
    }

    [TestCase("0")]
    [TestCase("241")]
    public void Add_WithALengthOutsideTheLimits_AsksTrainingNothing(string minutes)
    {
        // Arrange
        IRenderedComponent<MyAvailableTimes> cut = Render<MyAvailableTimes>();
        FillIn(cut, "09:00", minutes);

        // Act
        cut.Find("form.add-time").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_training.Added, Is.Empty);
            Assert.That(cut.Find(".validation-message").TextContent, Is.EqualTo("Længden skal være fra 1 til 240 minutter."));
        });
    }

    private static DateTimeOffset At(int hour, int minute)
    {
        return new DateTimeOffset(2026, 12, 3, hour, minute, 0, TimeSpan.FromHours(1));
    }

    private static void FillIn(IRenderedComponent<MyAvailableTimes> cut, string from, string minutes)
    {
        cut.Find("#at-center").Change(Aarhus.ToString());
        cut.Find("#at-day").Change("2026-12-03");
        cut.Find("#at-from").Change(from);
        cut.Find("#at-length").Change(minutes);
    }
}
