using Bunit;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Pages.Membership;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// <c>/mit-medlemskab</c> with Betaling mangler shows the Betalingsfrist that Membership answers, and that the member's
/// bookings and waitlist places are freed when it passes (#1023). The page only compares the day with today.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class MyMembershipPaymentDeadlineTests : BunitContext
{
    private static readonly DateOnly Deadline = new(2026, 12, 8);

    private readonly FakeMembershipClient _membership = new();

    public MyMembershipPaymentDeadlineTests()
    {
        Services.AddSingleton<IMembershipClient>(_membership);
        Services.AddSingleton<INameVisibilityClient>(new FakeNameVisibilityClient());
    }

    [Test]
    public void MyMembership_TheDayBeforeThePaymentDeadline_ShowsTheDeadlineInAnAlert()
    {
        // Arrange
        Today(Deadline.AddDays(-1));
        _membership.MyMembership = PaymentMissing(Deadline);

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert: a sentence with a role, not colour alone
        Assert.That(
            cut.Find(".payment-deadline [role=alert]").TextContent.Trim(),
            Is.EqualTo("Betalingen mangler. Betal inden 08-12-2026, ellers bliver dine bookinger og pladser på venteliste frigivet."));
    }

    [Test]
    public void MyMembership_OnThePaymentDeadline_SaysTheBookingsAreFreed()
    {
        // Arrange: Membership frees them from the deadline's day on (PaymentDeadlinePassed)
        Today(Deadline);
        _membership.MyMembership = PaymentMissing(Deadline);

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(
            cut.Find(".payment-deadline [role=alert]").TextContent.Trim(),
            Is.EqualTo("Betalingsfristen 08-12-2026 er overskredet. Dine bookinger og pladser på venteliste er frigivet."));
    }

    [Test]
    public void MyMembership_WithoutAPaymentDeadline_ShowsNoDeadline()
    {
        // Arrange
        Today(Deadline);
        _membership.MyMembership = new MyMembershipResponse(Guid.NewGuid(), "Standard", "Active", IsActive: true, new DateOnly(2026, 11, 3));

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(cut.FindAll(".payment-deadline"), Is.Empty);
        Assert.That(cut.FindAll("[role=alert]"), Is.Empty);
    }

    private static MyMembershipResponse PaymentMissing(DateOnly deadline)
    {
        return new MyMembershipResponse(Guid.NewGuid(), "Standard", "PaymentMissing", IsActive: false, new DateOnly(2026, 11, 3), OwesFee: true, PaymentDeadline: deadline);
    }

    private void Today(DateOnly day)
    {
        Services.AddSingleton<TimeProvider>(new FixedClock(new DateTimeOffset(day, new TimeOnly(10, 0), TimeSpan.Zero)));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return now;
        }
    }
}
