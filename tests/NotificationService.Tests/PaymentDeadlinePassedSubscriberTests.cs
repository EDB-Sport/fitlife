using System.Text;
using FitLife.Contracts.Testing;
using FitLife.Correlation;
using FitLife.Messaging;
using FitLife.Messaging.Events;
using Microsoft.Extensions.Logging.Abstractions;
using NotificationService.Models;
using NotificationService.Subscribers;

namespace NotificationService.Tests;

/// <summary>Notification tells a member that the Betalingsfrist overskredet and their seats are freed (#1022).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // a fresh repository and logger for every test
public sealed class PaymentDeadlinePassedSubscriberTests
{
    private const string Text = "Betalingen af dit medlemskab mangler stadig. Dine kommende bookinger og ventelistepladser er fjernet.";

    private static readonly PaymentDeadlinePassed Passed = new("member-1", new DateOnly(2026, 12, 1), new DateTimeOffset(2026, 12, 8, 1, 30, 0, TimeSpan.FromHours(1)));

    private static readonly string[] CorrelatedLine = [$"Notification to member member-1: {Text} (correlation ID corr-1)"];

    private readonly InMemoryNotificationRepository _repository = new();
    private readonly CapturingLogger<PaymentDeadlinePassedSubscriber> _logger = new();

    [Test]
    public async Task HandleAsync_TheContractExample_StoresANotification()
    {
        // Arrange: a message valid against contracts/events/payment-deadline-passed.schema.json
        PaymentDeadlinePassed example = EventJson.Deserialize<PaymentDeadlinePassed>(Encoding.UTF8.GetBytes(EventSchemas.Example("payment-deadline-passed")));

        // Act
        await Subscriber().HandleAsync(example, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_repository.Stored.Select(notification => notification.MemberId), Is.EqualTo(new[] { example.MemberId }));
    }

    [Test]
    public async Task HandleAsync_PaymentDeadlinePassed_StoresTheText()
    {
        // Act
        await Subscriber().HandleAsync(Passed, CancellationToken.None).ConfigureAwait(false);

        // Assert: the payment is still missing, and Booking has freed the member's seats (#864)
        Assert.That(_repository.Stored.Single().Text, Is.EqualTo(Text));
    }

    [Test]
    public async Task HandleAsync_PaymentDeadlinePassed_StoresTheIdTheMemberTheKindAndTheTime()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 12, 8, 9, 15, 0, TimeSpan.Zero);

        // Act
        await new PaymentDeadlinePassedSubscriber(_repository, new FixedTime(now), _logger).HandleAsync(Passed, CancellationToken.None).ConfigureAwait(false);

        // Assert: the schema's key is the member and the day the payment went missing
        Notification stored = _repository.Stored.Single();
        Assert.That((stored.Id, stored.MemberId, stored.Kind, stored.OccurredAt), Is.EqualTo(("payment-deadline-passed:member-1:2026-12-01", "member-1", "PaymentDeadlinePassed", now)));
    }

    [Test]
    public async Task HandleAsync_SameEventTwice_StoresOneNotification()
    {
        // Arrange
        PaymentDeadlinePassedSubscriber subscriber = Subscriber();
        await subscriber.HandleAsync(Passed, CancellationToken.None).ConfigureAwait(false);

        // Act: a redelivery, even one found at another moment, is the same missing payment
        await subscriber.HandleAsync(Passed with { PassedAt = Passed.PassedAt.AddMinutes(5) }, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That((_repository.Stored.Count, _logger.NotificationLines.Count()), Is.EqualTo((1, 1)));
    }

    [Test]
    public async Task HandleAsync_ALaterMissingPayment_StoresANewNotification()
    {
        // Arrange
        PaymentDeadlinePassedSubscriber subscriber = Subscriber();
        await subscriber.HandleAsync(Passed, CancellationToken.None).ConfigureAwait(false);

        // Act
        await subscriber.HandleAsync(Passed with { PaymentMissingSince = Passed.PaymentMissingSince.AddMonths(1) }, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_repository.Stored, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task HandleAsync_InsideACorrelationId_LogsOneLineWithTheMemberTheTextAndTheId()
    {
        // Act
        using (CorrelationContext.Begin(NullLogger.Instance, "corr-1"))
        {
            await Subscriber().HandleAsync(Passed, CancellationToken.None).ConfigureAwait(false);
        }

        // Assert
        Assert.That(_logger.NotificationLines, Is.EqualTo(CorrelatedLine));
    }

    private PaymentDeadlinePassedSubscriber Subscriber()
    {
        return new PaymentDeadlinePassedSubscriber(_repository, TimeProvider.System, _logger);
    }
}
