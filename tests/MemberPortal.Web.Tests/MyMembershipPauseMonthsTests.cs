using Bunit;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Pages.Membership;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>The pause form on <c>/mit-medlemskab</c> asks for whole months: the first month and how many (#1108).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class MyMembershipPauseMonthsTests : BunitContext
{
    private readonly FakeMembershipClient _membership = new();

    public MyMembershipPauseMonthsTests()
    {
        Services.AddSingleton<IMembershipClient>(_membership);
        Services.AddSingleton<INameVisibilityClient>(new FakeNameVisibilityClient());
        Services.AddSingleton<TimeProvider>(new FixedClock(new DateTimeOffset(2026, 11, 24, 10, 0, 0, TimeSpan.Zero)));
        _membership.MyMembership = Active;
    }

    private static MyMembershipResponse Active { get; } = new(Guid.NewGuid(), "Standard", "Active", IsActive: true, new DateOnly(2026, 11, 3));

    [Test]
    public void PauseForm_OffersTheMonthsFromNextMonth()
    {
        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert: the current month (November) can't be paused
        var options = cut.FindAll("#pause-from-month option[value]").Where(option => !string.IsNullOrEmpty(option.GetAttribute("value"))).ToList();
        Assert.That(options[0].GetAttribute("value"), Is.EqualTo("2026-12-01"));
        Assert.That(options[0].TextContent.Trim(), Is.EqualTo("december 2026"));
        Assert.That(options[1].TextContent.Trim(), Is.EqualTo("januar 2027"));
        Assert.That(options.Select(option => option.GetAttribute("value")), Has.None.EqualTo("2026-11-01"));
    }

    [Test]
    public void PauseForm_ForThreeMonths_SendsFromTheFirstDayToTheLastDayOfTheThirdMonth()
    {
        // Arrange
        _membership.PauseAnswer = ClientResult.Ok(Active with { PausedFrom = new DateOnly(2026, 12, 1), PausedTo = new DateOnly(2027, 2, 28) });
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();
        cut.Find("#pause-from-month").Change("2026-12-01");
        cut.Find("#pause-months").Change("3");

        // Act
        cut.Find("form.pause").Submit();

        // Assert
        Assert.That(_membership.PauseRequest, Is.EqualTo(new PauseRequest(new DateOnly(2026, 12, 1), new DateOnly(2027, 2, 28))));
    }

    [Test]
    public void PauseForm_ForNoMonths_ShowsTheMessageAndDoesNotAskMembership()
    {
        // Arrange
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();
        cut.Find("#pause-from-month").Change("2026-12-01");
        cut.Find("#pause-months").Change("0");

        // Act
        cut.Find("form.pause").Submit();

        // Assert
        Assert.That(_membership.PauseRequest, Is.Null);
        Assert.That(cut.Find(".validation-message").TextContent.Trim(), Is.EqualTo("Pausen skal vare mindst én måned."));
    }

    [TestCase("4")]
    [TestCase("13")]
    [TestCase("99999")]
    public void PauseForm_ForMoreThanThreeMonths_ShowsTheMessageAndDoesNotAskMembership(string months)
    {
        // Arrange: a number so large that its last day would be past the year 9999 must not reach the date arithmetic
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();
        cut.Find("#pause-from-month").Change("2026-12-01");
        cut.Find("#pause-months").Change(months);

        // Act
        cut.Find("form.pause").Submit();

        // Assert
        Assert.That(_membership.PauseRequest, Is.Null);
        Assert.That(cut.Find(".validation-message").TextContent.Trim(), Is.EqualTo("Pausen kan højst vare 3 måneder."));
    }

    [Test]
    public void PauseForm_OffersAtMostThreeMonthsInTheNumberOfMonthsField()
    {
        // Act: the field itself is limited to the longest pause Membership keeps (#1275)
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("#pause-months").GetAttribute("min"), Is.EqualTo("1"));
            Assert.That(cut.Find("#pause-months").GetAttribute("max"), Is.EqualTo("3"));
        });
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return now;
        }
    }
}
