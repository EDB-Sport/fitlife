using System.Globalization;
using FitLife.Messaging.Events;

namespace NotificationService.Models;

/// <summary>
/// Notifikation: one message to one member about something that happened. In the PoC it is only logged
/// (CONTEXT-MAP section 4), and stored so the same event never gives two notifications.
/// </summary>
/// <param name="Id">The event it is about, e.g. <c>reservation-made:&lt;reservation id&gt;</c>: one notification per event.</param>
/// <param name="MemberId">The member it is for.</param>
/// <param name="Kind">The event it is about, by name, e.g. <c>ReservationMade</c>.</param>
/// <param name="Text">What the member is told.</param>
/// <param name="OccurredAt">When it was sent.</param>
/// <param name="SentBy">The account id of the personlig træner who wrote it (#1118); null for one about an event.</param>
public sealed record Notification(string Id, string MemberId, string Kind, string Text, DateTimeOffset OccurredAt, string? SentBy = null)
{
    /// <summary>The kind of a Notifikation a personlig træner writes to their member (#1118).</summary>
    public const string TrainerNotificationKind = "TrainerNotification";

    /// <summary>The most characters a trainer's text may have (#1118).</summary>
    public const int TrainerTextMaxLength = 500;

    /// <summary>A Notifikation a personlig træner wrote to one of their members (#1118).</summary>
    /// <param name="sendingId">One id per send, shared by every member it went to: one notification per member and send.</param>
    /// <param name="trainerAccountId">The trainer who wrote it.</param>
    /// <param name="memberId">The member it is for.</param>
    /// <param name="text">The trainer's text, as written.</param>
    /// <param name="occurredAt">When it is sent.</param>
    /// <returns>The notification to the member, which says who sent it.</returns>
    public static Notification FromTrainer(Guid sendingId, Guid trainerAccountId, Guid memberId, string text, DateTimeOffset occurredAt)
    {
        return new Notification($"trainer-notification:{sendingId}:{memberId}", memberId.ToString(), TrainerNotificationKind, text, occurredAt, trainerAccountId.ToString());
    }

    /// <summary>Whether it is about one of Booking's events: all that a Træner reads of a member's Notifikationslog (#1278).</summary>
    /// <returns>True for a reservation, a cancelled reservation, and a cancelled or changed class session.</returns>
    public bool IsFromBooking()
    {
        return Kind is nameof(ReservationMade) or nameof(ReservationCancelled) or nameof(ClassSessionCancelled) or nameof(ClassSessionChanged);
    }

    /// <summary>
    /// The confirmation of a reservation. A Ventelisteplads gets its own text, so the member knows they got a seat without
    /// booking now and can give it on (#1298, decided in #1066); the kind is the same.
    /// </summary>
    /// <param name="reservationMade">The event from Booking.</param>
    /// <param name="occurredAt">When it is sent.</param>
    /// <returns>The notification to the member who got the seat.</returns>
    public static Notification For(ReservationMade reservationMade, DateTimeOffset occurredAt)
    {
        ArgumentNullException.ThrowIfNull(reservationMade);
        string start = StartText(reservationMade.StartTime);
        return new Notification(
            $"{ReservationMade.RoutingKey}:{reservationMade.ReservationId}",
            reservationMade.MemberId,
            nameof(ReservationMade),
            reservationMade.IsFromWaitlist
                ? $"Du har fået en plads fra ventelisten på holdet den {start}. Kan du ikke komme, så afmeld dig, så pladsen går videre."
                : $"Din booking på holdet den {start} er bekræftet.",
            occurredAt);
    }

    /// <summary>The confirmation of a cancelled reservation; the same text for a late one, which is statistics only (Sen afmelding).</summary>
    /// <param name="reservationCancelled">The event from Booking.</param>
    /// <param name="occurredAt">When it is sent.</param>
    /// <returns>The notification to the member whose reservation is cancelled.</returns>
    public static Notification For(ReservationCancelled reservationCancelled, DateTimeOffset occurredAt)
    {
        ArgumentNullException.ThrowIfNull(reservationCancelled);
        return new Notification(
            $"{ReservationCancelled.RoutingKey}:{reservationCancelled.ReservationId}",
            reservationCancelled.MemberId,
            nameof(ReservationCancelled),
            $"Din booking på holdet den {StartText(reservationCancelled.StartTime)} er afmeldt.",
            occurredAt);
    }

    /// <summary>The notice of a cancelled class session, to everyone who was reserved or waitlisted.</summary>
    /// <param name="classSessionCancelled">The event from Booking.</param>
    /// <param name="occurredAt">When they are sent.</param>
    /// <returns>One notification per member the event lists; none when it lists none.</returns>
    public static IEnumerable<Notification> For(ClassSessionCancelled classSessionCancelled, DateTimeOffset occurredAt)
    {
        ArgumentNullException.ThrowIfNull(classSessionCancelled);
        string text = $"Dit hold den {StartText(classSessionCancelled.StartTime)} er aflyst. Din booking eller ventelisteplads er fjernet.";
        return classSessionCancelled.MemberIds.Select(memberId => new Notification(
            $"{ClassSessionCancelled.RoutingKey}:{classSessionCancelled.ClassSessionId}:{memberId}",
            memberId,
            nameof(ClassSessionCancelled),
            text,
            occurredAt));
    }

    /// <summary>The notice of a class session's new start, to everyone reserved or waitlisted on it. They keep their reservation or waitlist entry (#1025).</summary>
    /// <param name="classSessionChanged">The event from Booking.</param>
    /// <param name="occurredAt">When they are sent.</param>
    /// <returns>One notification per member the event lists; none when it lists none.</returns>
    public static IEnumerable<Notification> For(ClassSessionChanged classSessionChanged, DateTimeOffset occurredAt)
    {
        ArgumentNullException.ThrowIfNull(classSessionChanged);
        // The schema's key is the class session and the new start; as UTC, so one instant gives one id
        string change = $"{ClassSessionChanged.RoutingKey}:{classSessionChanged.ClassSessionId}:{classSessionChanged.StartTime.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)}";
        string moved = $"Dit hold er flyttet til den {StartText(classSessionChanged.StartTime)}.";
        string reservedText = $"{moved} Din booking gælder stadig, og du kan frit afmelde den.";
        string waitlistedText = $"{moved} Du står stadig på ventelisten.";
        return classSessionChanged.MemberIds.Select(memberId => (MemberId: memberId, Text: reservedText))
            .Concat((classSessionChanged.WaitlistedMemberIds ?? []).Select(memberId => (MemberId: memberId, Text: waitlistedText)))
            .Select(member => new Notification(
                $"{change}:{member.MemberId}",
                member.MemberId,
                nameof(ClassSessionChanged),
                member.Text,
                occurredAt));
    }

    /// <summary>The notice of a paused membership, with the period of the pause.</summary>
    /// <param name="membershipPaused">The event from Membership.</param>
    /// <param name="occurredAt">When it is sent.</param>
    /// <returns>The notification to the member whose membership is paused.</returns>
    public static Notification For(MembershipPaused membershipPaused, DateTimeOffset occurredAt)
    {
        ArgumentNullException.ThrowIfNull(membershipPaused);
        // The schema's key is the member and both days: a pause still to come can be replaced by one with the same first day (#1035)
        return new Notification(
            $"{MembershipPaused.RoutingKey}:{membershipPaused.MemberId}:{membershipPaused.From.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}:{membershipPaused.To.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}",
            membershipPaused.MemberId,
            nameof(MembershipPaused),
            $"Dit medlemskab er sat på pause fra {DayText(membershipPaused.From)} til {DayText(membershipPaused.To)}.",
            occurredAt);
    }

    /// <summary>The notice of a cancelled membership, with the last training day.</summary>
    /// <param name="membershipCancelled">The event from Membership.</param>
    /// <param name="occurredAt">When it is sent.</param>
    /// <returns>The notification to the member whose membership is cancelled.</returns>
    public static Notification For(MembershipCancelled membershipCancelled, DateTimeOffset occurredAt)
    {
        ArgumentNullException.ThrowIfNull(membershipCancelled);
        // The schema's key is the member and when the member cancelled: a member who joins again (#1041, #1059), or takes it back and cancels again in the same month (#1289), gets a new notification, while a redelivery of the same event carries the same moment; as UTC, so one instant gives one id
        return new Notification(
            $"{MembershipCancelled.RoutingKey}:{membershipCancelled.MemberId}:{membershipCancelled.CancelledAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)}",
            membershipCancelled.MemberId,
            nameof(MembershipCancelled),
            $"Dit medlemskab er opsagt. Din sidste træningsdag er {DayText(membershipCancelled.LastTrainingDay)}.",
            occurredAt);
    }

    /// <summary>The notice of an Opsigelse trukket tilbage: the membership continues, with no last training day (#1291).</summary>
    /// <param name="withdrawn">The event from Membership.</param>
    /// <param name="occurredAt">When it is sent.</param>
    /// <returns>The notification to the member who took the cancellation back.</returns>
    public static Notification For(MembershipCancellationWithdrawn withdrawn, DateTimeOffset occurredAt)
    {
        ArgumentNullException.ThrowIfNull(withdrawn);
        // The schema's key is the member and when the cancellation was taken back: taking back again after a new cancellation,
        // with the same last training day, is a new notification, while a redelivery carries the same moment; as UTC, so one
        // instant gives one id
        return new Notification(
            $"{MembershipCancellationWithdrawn.RoutingKey}:{withdrawn.MemberId}:{withdrawn.WithdrawnAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)}",
            withdrawn.MemberId,
            nameof(MembershipCancellationWithdrawn),
            "Din opsigelse er trukket tilbage. Dit medlemskab fortsætter.",
            occurredAt);
    }

    /// <summary>The notice of a failed charge of the membership fee. No deadline or consequence: the 7-day rule is not in the PoC.</summary>
    /// <param name="paymentFailed">The event from Membership.</param>
    /// <param name="occurredAt">When it is sent.</param>
    /// <returns>The notification to the member whose fee was not paid.</returns>
    public static Notification For(PaymentFailed paymentFailed, DateTimeOffset occurredAt)
    {
        ArgumentNullException.ThrowIfNull(paymentFailed);
        // The schema's key is the member and the moment of the failure; as UTC, so one instant gives one id
        return new Notification(
            $"{PaymentFailed.RoutingKey}:{paymentFailed.MemberId}:{paymentFailed.FailedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)}",
            paymentFailed.MemberId,
            nameof(PaymentFailed),
            "Betalingen af dit medlemskab blev ikke gennemført.",
            occurredAt);
    }

    /// <summary>The notice of a Betalingsfrist overskredet: the fee is still missing, and Booking has freed the member's seats (#1022).</summary>
    /// <param name="paymentDeadlinePassed">The event from Membership.</param>
    /// <param name="occurredAt">When it is sent.</param>
    /// <returns>The notification to the member whose fee is still missing.</returns>
    public static Notification For(PaymentDeadlinePassed paymentDeadlinePassed, DateTimeOffset occurredAt)
    {
        ArgumentNullException.ThrowIfNull(paymentDeadlinePassed);
        // The schema's key is the member and the day the payment went missing: one notification per missing payment
        return new Notification(
            $"{PaymentDeadlinePassed.RoutingKey}:{paymentDeadlinePassed.MemberId}:{paymentDeadlinePassed.PaymentMissingSince.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}",
            paymentDeadlinePassed.MemberId,
            nameof(PaymentDeadlinePassed),
            "Betalingen af dit medlemskab mangler stadig. Dine kommende bookinger og ventelistepladser er fjernet.",
            occurredAt);
    }

    // A date without a time, as dd.MM.yyyy
    private static string DayText(DateOnly day)
    {
        return day.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
    }

    // Danish time, whatever offset the event carries (#1065). Europe/Copenhagen is the IANA id, which .NET 10
    // accepts on Windows and Linux; the runtime image installs tzdata for it (Dockerfile).
    private static readonly TimeZoneInfo DanishTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen");

    // The one place an event's time becomes Danish local time (#1065)
    private static DateTimeOffset InDanish(DateTimeOffset time)
    {
        return TimeZoneInfo.ConvertTime(time, DanishTimeZone);
    }

    // A start time as dd.MM.yyyy 'kl.' HH:mm in Danish local time (#1065)
    private static string StartText(DateTimeOffset startTime)
    {
        return InDanish(startTime).ToString("dd.MM.yyyy 'kl.' HH:mm", CultureInfo.InvariantCulture);
    }
}
