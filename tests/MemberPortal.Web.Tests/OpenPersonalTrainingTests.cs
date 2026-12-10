using System.Net;
using System.Security.Claims;
using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using FitLife.Authentication;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Pages.Staff;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>On <c>/personale/mine-tider</c> a Træner opens times for personal training, and removes one nobody has booked (#1144).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class OpenPersonalTrainingTests : BunitContext
{
    private static readonly Guid Louise = new("77777777-7777-4777-8777-777777777777");
    private static readonly Guid Anna = new("aaaaaaaa-1111-4111-8111-111111111111");
    private static readonly Guid Aarhus = new("bbbbbbbb-1111-4111-8111-111111111111");
    private static readonly ClassSessionResponse Spinning = new(
        new Guid("11111111-1111-4111-8111-111111111111"), Aarhus, "FitLife Aarhus", Guid.NewGuid(), "Spinning", "Louise", At(17, 30), 60, 20, 20, IsCancelled: false,
        Louise.ToString());

    private static readonly ClassSessionResponse Free = new(
        new Guid("22222222-2222-4222-8222-222222222222"), Aarhus, "FitLife Aarhus", PersonalTraining.ClassTypeId, "Personlig træning", "Louise", At(9, 0), 30, 1, 1,
        IsCancelled: false, Louise.ToString(), IsPersonalTraining: true);

    private static readonly ClassSessionResponse Booked = Free with { Id = new Guid("33333333-3333-4333-8333-333333333333"), StartTime = At(9, 30), FreeSeats = 0 };

    private readonly FakeBookingClient _booking = new() { ClassSessions = [Spinning] };
    private readonly FakeMyClassSessionsClient _mine = new();
    private readonly FakeMembershipClient _membership = new();

    public OpenPersonalTrainingTests()
    {
        Services.AddSingleton<IBookingClient>(_booking);
        Services.AddSingleton<IMyClassSessionsClient>(_mine);
        Services.AddSingleton<IMembershipClient>(_membership);
        _membership.Names[Anna] = "Anna Holm";
        _mine.Answer = [new MyClassSessionResponse(Spinning, new ParticipantsResponse([], []))];
        BunitAuthorizationContext authorization = AddAuthorization();
        authorization.SetAuthorized("louise@fitlife.test").SetRoles(FitLifeRoles.Traener).SetPolicies(FitLifePolicies.TraenerOrAdmin);
        authorization.SetClaims(new Claim(FitLifeJwt.AccountIdClaim, Louise.ToString()));
    }

    [Test]
    public void TheForm_HasTheCentresAndTheTraenersOwnName()
    {
        // Act
        IRenderedComponent<MyClassSessions> cut = Render<MyClassSessions>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("#pt-center option").Select(option => option.TextContent), Is.EqualTo<string[]>(["Vælg center", "FitLife Aarhus"]));
            Assert.That(cut.Find("#pt-instructor").GetAttribute("value"), Is.EqualTo("Louise"));
            Assert.That(cut.Find("form.open-times button").TextContent.Trim(), Is.EqualTo("Åbn tider"));
        });
    }

    [Test]
    public void Open_SchedulesOneTimePerHalfHour()
    {
        // Arrange
        IRenderedComponent<MyClassSessions> cut = Render<MyClassSessions>();
        FillIn(cut, "09:00", "10:30");

        // Act
        cut.Find("form.open-times").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Scheduled, Is.EqualTo<ScheduleClassSessionRequest[]>([Request(At(9, 0)), Request(At(9, 30)), Request(At(10, 0))]));
            Assert.That(cut.Find("[role=status]").TextContent, Is.EqualTo("3 tider er åbnet."));
        });
    }

    [Test]
    public async Task Open_WhenBookingAnswersLater_ShowsTheNewTimes()
    {
        // Arrange: over HTTP the answer comes on another thread, outside the renderer's
        var answered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _booking.ScheduleDelay = answered.Task;
        IRenderedComponent<MyClassSessions> cut = Render<MyClassSessions>();
        FillIn(cut, "09:00", "09:30");
        Task submitted = cut.Find("form.open-times").SubmitAsync();
        _mine.Answer = [new MyClassSessionResponse(Free, new ParticipantsResponse([], []))];

        // Act
        answered.SetResult();
        await submitted.ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[role=status]").TextContent, Is.EqualTo("1 tid er åbnet."));
            Assert.That(cut.FindAll(".my-personal-training"), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void Open_WithAnOddEnd_LeavesOutTheTimeThatDoesNotFit()
    {
        // Arrange
        IRenderedComponent<MyClassSessions> cut = Render<MyClassSessions>();
        FillIn(cut, "09:00", "09:45");

        // Act
        cut.Find("form.open-times").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Scheduled, Has.Count.EqualTo(1));
            Assert.That(cut.Find("[role=status]").TextContent, Is.EqualTo("1 tid er åbnet."));
        });
    }

    [Test]
    public void Open_SkipsATimeTheTraenerIsBusyAndSaysHowMany()
    {
        // Arrange
        _booking.ScheduleAnswers.Enqueue(ClientResult.Ok<int?>(null));
        _booking.ScheduleAnswers.Enqueue(ClientResult.Problem<int?>(HttpStatusCode.Conflict, "InstructorBusy"));
        _booking.ScheduleAnswers.Enqueue(ClientResult.Ok<int?>(null));
        IRenderedComponent<MyClassSessions> cut = Render<MyClassSessions>();
        FillIn(cut, "09:00", "10:30");

        // Act
        cut.Find("form.open-times").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Scheduled, Has.Count.EqualTo(3));
            Assert.That(cut.Find("[role=status]").TextContent, Is.EqualTo("2 tider er åbnet. 1 blev sprunget over, fordi du allerede har noget på det tidspunkt."));
        });
    }

    [Test]
    public void Open_WhenBookingRejects_StopsAndShowsTheSentenceAndWhatWasOpened()
    {
        // Arrange
        _booking.ScheduleAnswers.Enqueue(ClientResult.Ok<int?>(null));
        _booking.ScheduleAnswers.Enqueue(ClientResult.Problem<int?>(HttpStatusCode.BadRequest, string.Empty));
        IRenderedComponent<MyClassSessions> cut = Render<MyClassSessions>();
        FillIn(cut, "09:00", "10:30");

        // Act
        cut.Find("form.open-times").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Scheduled, Has.Count.EqualTo(2));
            Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo("Tiderne kunne ikke åbnes. De skal ligge efter nu."));
            Assert.That(cut.Find("[role=status]").TextContent, Is.EqualTo("1 tid er åbnet."));
        });
    }

    [Test]
    public void Open_WhenBookingIsUnavailable_ShowsTheGenericSentence()
    {
        // Arrange
        _booking.PostFailure = new BookingUnavailableException("down");
        IRenderedComponent<MyClassSessions> cut = Render<MyClassSessions>();
        FillIn(cut, "09:00", "10:30");

        // Act
        cut.Find("form.open-times").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo("Det lykkedes ikke. Prøv igen om lidt."));
            Assert.That(cut.FindAll("[role=status]"), Is.Empty);
        });
    }

    [TestCase("09:00", "09:15")]
    [TestCase("10:00", "09:00")]
    public void Open_WithLessThanHalfAnHour_AsksBookingNothing(string from, string until)
    {
        // Arrange
        IRenderedComponent<MyClassSessions> cut = Render<MyClassSessions>();
        FillIn(cut, from, until);

        // Act
        cut.Find("form.open-times").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Scheduled, Is.Empty);
            Assert.That(cut.Find(".validation-message").TextContent, Is.EqualTo("Vælg et tidsrum på mindst 30 minutter."));
        });
    }

    [Test]
    public void Open_WithAnEmptyForm_AsksForEachField()
    {
        // Arrange
        IRenderedComponent<MyClassSessions> cut = Render<MyClassSessions>();

        // Act
        cut.Find("form.open-times").Submit();

        // Assert: the name is already filled in
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Scheduled, Is.Empty);
            Assert.That(
                cut.FindAll(".validation-message").Select(message => message.TextContent),
                Is.EqualTo<string[]>(["Vælg et center.", "Vælg en dag.", "Vælg et tidspunkt.", "Vælg et tidspunkt."]));
        });
    }

    [Test]
    public void AFreeTime_SaysSoAndCanBeRemoved()
    {
        // Arrange
        _mine.Answer = [new MyClassSessionResponse(Free, new ParticipantsResponse([], []))];

        // Act
        IElement row = Render<MyClassSessions>().Find(".my-personal-training");
        IElement button = row.QuerySelectorAll("button").Single();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(row.QuerySelector("time")?.TextContent, Is.EqualTo("09:00"));
            Assert.That(row.QuerySelector(".chip")?.TextContent, Is.EqualTo("Ledig"));
            Assert.That(AccessibleName.VisibleOf(button), Is.EqualTo("Fjern"));
            Assert.That(AccessibleName.Of(button), Is.EqualTo("Fjern Personlig træning 03-12-2026 09:00"));
            Assert.That(button.GetAttribute("value"), Is.EqualTo(Free.Id.ToString()));
        });
    }

    [Test]
    public void ABookedTime_ShowsWhoBookedAndHasNoButton()
    {
        // Arrange
        _mine.Answer = [new MyClassSessionResponse(Booked, new ParticipantsResponse([new ParticipantReservationResponse(Anna)], []))];

        // Act
        IElement row = Render<MyClassSessions>().Find(".my-personal-training");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(row.TextContent, Does.Contain("Anna Holm"));
            Assert.That(row.QuerySelector(".chip")?.TextContent, Is.EqualTo("Tilmeldt"));
            Assert.That(row.QuerySelector("button"), Is.Null);
        });
    }

    private static DateTimeOffset At(int hour, int minute)
    {
        return new DateTimeOffset(2026, 12, 3, hour, minute, 0, TimeSpan.FromHours(1));
    }

    private static ScheduleClassSessionRequest Request(DateTimeOffset start)
    {
        return new ScheduleClassSessionRequest(Aarhus, PersonalTraining.ClassTypeId, "Louise", start, 30, 1, Louise.ToString());
    }

    private static void FillIn(IRenderedComponent<MyClassSessions> cut, string from, string until)
    {
        cut.Find("#pt-center").Change(Aarhus.ToString());
        cut.Find("#pt-day").Change("2026-12-03");
        cut.Find("#pt-from").Change(from);
        cut.Find("#pt-until").Change(until);
    }
}
