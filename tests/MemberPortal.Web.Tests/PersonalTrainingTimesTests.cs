using System.Net;
using AngleSharp.Dom;
using Bunit;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Components.Pages.Booking;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// A member finds and books personal training at <c>/personlig-traening</c> (#1144): pick a day, pick a time, press Book.
/// Every choice is a link or a GET form, so the address holds what is chosen.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class PersonalTrainingTimesTests : BunitContext
{
    private static readonly Guid Aarhus = new("aaaaaaaa-1111-4111-8111-111111111111");
    private static readonly Guid Odense = new("aaaaaaaa-2222-4222-8222-222222222222");
    private static readonly ClassSessionResponse LouiseThursday = Time("11111111-1111-4111-8111-111111111111", At(3, 9, 0), "Louise", Aarhus, "FitLife Aarhus");
    private static readonly ClassSessionResponse LouiseLater = Time("11111111-2222-4222-8222-222222222222", At(3, 9, 30), "Louise", Aarhus, "FitLife Aarhus");
    private static readonly ClassSessionResponse AmirThursday = Time("11111111-3333-4333-8333-333333333333", At(3, 10, 0), "Amir", Odense, "FitLife Odense");
    private static readonly ClassSessionResponse AmirFriday = Time("11111111-4444-4444-8444-444444444444", At(4, 8, 0), "Amir", Odense, "FitLife Odense");

    private readonly FakeBookingClient _booking = new();

    public PersonalTrainingTimesTests()
    {
        Services.AddSingleton<IBookingClient>(_booking);
        _booking.ClassSessions = [LouiseThursday, LouiseLater, AmirThursday, AmirFriday];
    }

    [Test]
    public void WithFreeTimes_ShowsTheDaysAndTheFirstDaysTimes()
    {
        // Act
        IRenderedComponent<PersonalTrainingTimes> cut = RenderAt(string.Empty);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("h1").TextContent, Is.EqualTo("Personlig træning"));
            Assert.That(Texts(cut, ".days a"), Is.EqualTo<string[]>(["tor 3", "fre 4"]));
            Assert.That(cut.Find(".days a[aria-current]").TextContent, Does.Contain("tor"));
            Assert.That(cut.Find("h2.day").TextContent, Is.EqualTo("03-12-2026"));
            Assert.That(Texts(cut, "h3"), Is.EqualTo<string[]>(["Louise, FitLife Aarhus", "Amir, FitLife Odense"]));
            Assert.That(Texts(cut, ".times a"), Is.EqualTo<string[]>(["09:00", "09:30", "10:00"]));
        });
    }

    [Test]
    public void WithADay_ShowsThatDaysTimes()
    {
        // Act
        IRenderedComponent<PersonalTrainingTimes> cut = RenderAt("?dag=2026-12-04");

        // Assert
        Assert.That(Texts(cut, ".times a"), Is.EqualTo<string[]>(["08:00"]));
    }

    [TestCase("?dag=2026-12-24")]
    [TestCase("?dag=ikke-en-dato")]
    public void WithADayWithoutTimes_ShowsTheFirstDay(string query)
    {
        // Act
        IRenderedComponent<PersonalTrainingTimes> cut = RenderAt(query);

        // Assert
        Assert.That(cut.Find("h2.day").TextContent, Is.EqualTo("03-12-2026"));
    }

    [Test]
    public void ATrainerAndACentre_CanBothBeChosen()
    {
        // Act
        IRenderedComponent<PersonalTrainingTimes> cut = RenderAt($"?traener=Amir&center={Odense}");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(Texts(cut, "#traener option"), Is.EqualTo<string[]>(["Alle trænere", "Amir", "Louise"]));
            Assert.That(Texts(cut, "#center option"), Is.EqualTo<string[]>(["Alle centre", "FitLife Aarhus", "FitLife Odense"]));
            Assert.That(Texts(cut, ".times a"), Is.EqualTo<string[]>(["10:00"]));
            Assert.That(cut.Find(".days a").GetAttribute("href"), Does.Contain("traener=Amir").And.Contain($"center={Odense}"));
        });
    }

    [Test]
    public void ATrainerAndACentreWithoutATimeInCommon_SaysSo()
    {
        // Act
        IRenderedComponent<PersonalTrainingTimes> cut = RenderAt($"?traener=Amir&center={Aarhus}");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Markup, Does.Contain("Der er ingen ledige tider, der passer. Vælg en anden træner eller et andet center."));
            Assert.That(cut.FindAll("#traener"), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void TakenAndCancelledTimesAndOrdinaryClasses_AreNotShown()
    {
        // Arrange
        _booking.ClassSessions =
        [
            LouiseThursday with { FreeSeats = 0 },
            LouiseLater with { FreeSeats = 0, IsCancelled = true },
            AmirThursday with { ClassTypeName = "Spinning", IsPersonalTraining = false },
        ];

        // Act
        IRenderedComponent<PersonalTrainingTimes> cut = RenderAt(string.Empty);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Markup, Does.Contain("Der er ingen ledige tider lige nu."));
            Assert.That(cut.FindAll(".times a"), Is.Empty);
        });
    }

    [Test]
    public void WhenBookingIsUnavailable_ShowsTheSentence()
    {
        // Arrange
        _booking.Failure = new BookingUnavailableException("down");

        // Act
        IRenderedComponent<PersonalTrainingTimes> cut = RenderAt(string.Empty);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo("Vi kan ikke hente tiderne lige nu. Prøv igen om lidt."));
            Assert.That(cut.Markup, Does.Not.Contain("Der er ingen ledige tider"));
        });
    }

    [Test]
    public void WithoutATime_AsksForOne()
    {
        // Arrange
        LogIn();

        // Act
        IRenderedComponent<PersonalTrainingTimes> cut = RenderAt(string.Empty);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find(".chosen").TextContent, Does.Contain("Vælg en tid for at tilmelde dig."));
            Assert.That(cut.FindAll(".chosen button"), Is.Empty);
        });
    }

    [Test]
    public void ATime_LinksToItsChoiceOnTheSameDay()
    {
        // Act
        IElement time = RenderAt(string.Empty).FindAll(".times a")[0];

        // Assert
        Assert.That(time.GetAttribute("href"), Is.EqualTo($"/personlig-traening?dag=2026-12-03&tid={LouiseThursday.Id}#valgt"));
    }

    [Test]
    public void WithATime_ShowsWhatIsChosenAndTheTilmeldButton()
    {
        // Arrange
        LogIn();

        // Act
        IRenderedComponent<PersonalTrainingTimes> cut = RenderAt($"?tid={AmirFriday.Id}");

        // Assert: the chosen time's day is the one shown
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("h2.day").TextContent, Is.EqualTo("04-12-2026"));
            Assert.That(cut.Find(".times a[aria-current]").TextContent, Is.EqualTo("08:00"));
            Assert.That(cut.Find(".chosen").TextContent, Does.Contain("08:00").And.Contain("04-12-2026").And.Contain("30 minutter").And.Contain("Amir").And.Contain("FitLife Odense"));
            Assert.That(cut.Find(".chosen button").TextContent.Trim(), Is.EqualTo("Tilmeld"));
            Assert.That(cut.Find(".chosen button").GetAttribute("form"), Is.EqualTo(cut.Find("form.book").Id));
        });
    }

    [Test]
    public void WithATime_WhenNotLoggedIn_LinksToLogInInstead()
    {
        // Act
        IRenderedComponent<PersonalTrainingTimes> cut = RenderAt($"?tid={AmirFriday.Id}");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find(".chosen a[href='/log-ind']").TextContent, Is.EqualTo("Log ind for at tilmelde dig"));
            Assert.That(cut.FindAll(".chosen button"), Is.Empty);
        });
    }

    [Test]
    public void WithATimeThatIsGone_SaysSo()
    {
        // Act
        IRenderedComponent<PersonalTrainingTimes> cut = RenderAt($"?tid={Guid.NewGuid()}");

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo("Tiden er ikke længere ledig. Vælg en anden."));
    }

    [Test]
    public void Tilmeld_ReservesTheTimeAndLinksToMineHold()
    {
        // Arrange
        LogIn();
        IRenderedComponent<PersonalTrainingTimes> cut = RenderAt($"?tid={LouiseThursday.Id}");
        _booking.ClassSessions = [LouiseThursday with { FreeSeats = 0 }, LouiseLater];

        // Act
        cut.Find("form.book").Submit();

        // Assert: the times are read again, and the taken one is no error
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Reserved, Is.EqualTo<Guid[]>([LouiseThursday.Id]));
            Assert.That(cut.Find("[role=status]").TextContent, Does.Contain("Du er tilmeldt personlig træning."));
            Assert.That(cut.FindAll("[role=status] a[href='/mine-hold']"), Has.Count.EqualTo(1));
            Assert.That(Texts(cut, ".times a"), Is.EqualTo<string[]>(["09:30"]));
            Assert.That(cut.FindAll("[role=alert]"), Is.Empty);
        });
    }

    [TestCase("ClassSessionFull", "Tiden er ikke længere ledig. Vælg en anden.")]
    [TestCase("ClassSessionCancelled", "Tiden er ikke længere ledig. Vælg en anden.")]
    [TestCase("ClassSessionNotFound", "Tiden er ikke længere ledig. Vælg en anden.")]
    [TestCase("ClassSessionStarted", "Tiden er ikke længere ledig. Vælg en anden.")]
    [TestCase("TooFarAhead", "Tiden kan først tilmeldes 4 uger før.")]
    [TestCase("MemberAlreadyHasReservation", "Du er allerede tilmeldt tiden.")]
    [TestCase("MembershipNotActive", "Dit medlemskab er ikke aktivt.")]
    public void Book_WhenBookingRejects_ShowsTheSentence(string code, string sentence)
    {
        // Arrange
        LogIn();
        _booking.ReserveAnswer = ClientResult.Problem<int?>(HttpStatusCode.Conflict, code);
        IRenderedComponent<PersonalTrainingTimes> cut = RenderAt($"?tid={LouiseThursday.Id}");

        // Act
        cut.Find("form.book").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo(sentence));
            Assert.That(cut.FindAll(".times a"), Is.Not.Empty);
        });
    }

    [Test]
    public void Book_WhenBookingIsUnavailable_ShowsTheGenericSentence()
    {
        // Arrange
        LogIn();
        _booking.PostFailure = new BookingUnavailableException("down");
        IRenderedComponent<PersonalTrainingTimes> cut = RenderAt($"?tid={LouiseThursday.Id}");

        // Act
        cut.Find("form.book").Submit();

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo("Det lykkedes ikke. Prøv igen om lidt."));
    }

    [Test]
    public void Book_WithoutATime_AsksBookingNothing()
    {
        // Arrange: the form is on the page without a button, so a posted form always has its handler
        LogIn();
        IRenderedComponent<PersonalTrainingTimes> cut = RenderAt(string.Empty);

        // Act
        cut.Find("form.book").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Reserved, Is.Empty);
            Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo("Tiden er ikke længere ledig. Vælg en anden."));
        });
    }

    private void LogIn()
    {
        AddAuthorization().SetAuthorized("medlem@fitlife.test");
    }

    private IRenderedComponent<PersonalTrainingTimes> RenderAt(string query)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/personlig-traening" + query);
        return Render<PersonalTrainingTimes>();
    }

    private static DateTimeOffset At(int day, int hour, int minute)
    {
        return new DateTimeOffset(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(1));
    }

    private static ClassSessionResponse Time(string id, DateTimeOffset start, string instructor, Guid centerId, string center)
    {
        return new ClassSessionResponse(
            new Guid(id), centerId, center, PersonalTraining.ClassTypeId, "Personlig træning", instructor, start, 30, 1, 1, IsCancelled: false, IsPersonalTraining: true);
    }

    // The elements' texts, with the whitespace between their parts as one space
    private static string[] Texts(IRenderedComponent<PersonalTrainingTimes> cut, string selector)
    {
        return [.. cut.FindAll(selector).Select(element => string.Join(' ', element.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))];
    }
}
