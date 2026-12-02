using System.Runtime.CompilerServices;
using FitLife.Contracts.Testing;
using FitLife.Messaging.Events;
using ReservationMade = FitLife.Messaging.Events.ReservationMade;

namespace FitLife.Flows.IntegrationTests;

/// <summary>
/// Membership → Booking (#1081): a member whose payment deadline has passed in Membership loses the upcoming seats in Booking,
/// and the first on the waitlist gets the seat, over the real RabbitMQ. The message Membership publishes is checked against
/// its schema in <c>contracts/events/</c>. The 7 days are a fake clock's.
/// </summary>
public sealed class PaymentDeadlinePassedFlowTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    [Test]
    public async Task PaymentDeadlinePassed_FromMembership_FreesTheMembersSeatsInBooking()
    {
        // Arrange: a member whose first fee was declined has Betaling mangler in Membership, and a seat in Booking with two
        // members waiting for it
        using var memberships = new MembershipHost { AcceptsCharges = false };
        await memberships.CreateDatabaseUserAsync().ConfigureAwait(false);
        using HttpClient member = MemberSteps.MemberOf(memberships);
        Guid memberId = await MemberSteps.JoinAsync(member).ConfigureAwait(false);
        using var bookings = new BookingHost();
        await bookings.StartConsumingMembershipEventsAsync(Timeout).ConfigureAwait(false);
        var first = Guid.NewGuid();
        DateOnly day = DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime).AddDays(2);
        Guid classSessionId = await MemberSteps.StoreReservedAsync(bookings, memberId, day, waiting: [first, Guid.NewGuid()]).ConfigureAwait(false);
        EventSpy published = await EventSpy.ListenAsync(PaymentDeadlinePassed.RoutingKey).ConfigureAwait(false);
        await using ConfiguredAsyncDisposable disposesPublished = published.ConfigureAwait(false);
        EventSpy seatGiven = await EventSpy.ListenAsync(ReservationMade.RoutingKey).ConfigureAwait(false);
        await using ConfiguredAsyncDisposable disposesSeatGiven = seatGiven.ConfigureAwait(false);

        // Act: Membership's deadline run, 8 days on: past the 7 days, whichever day of the clock the join fell on
        await memberships.AnnouncePaymentDeadlinesAsync(TimeProvider.System.GetUtcNow().AddDays(8)).ConfigureAwait(false);

        // Assert: Booking publishes ReservationMade once the seat is saved with the first on the waitlist
        string message = await published.FirstAsync(Timeout).ConfigureAwait(false);
        Assert.That(EventSchemas.Validate(PaymentDeadlinePassed.RoutingKey, message), Is.Empty);
        await seatGiven.FirstAsync(Timeout).ConfigureAwait(false);
        Assert.That(await MemberSteps.ReservedMemberIdsAsync(bookings, classSessionId).ConfigureAwait(false), Is.EqualTo([first]));
    }
}
