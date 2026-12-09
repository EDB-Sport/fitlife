using NotificationService.Application;
using NotificationService.Clients;
using NotificationService.Models;

namespace NotificationService.Tests.Application;

/// <summary>
/// A personlig træner sends their own Notifikation to one of their members, or to all their active members (#1118).
/// Training says who the trainer's members are, through the trainer's own token; the text is required and short.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class CreateTrainerNotificationHandlerTests
{
    private const string BearerToken = "the-trainers-own-token";
    private static readonly Guid TrainerAccountId = Guid.Parse("5b1e2c3d-4f5a-4b6c-8d7e-9f0a1b2c3d4e");
    private static readonly Guid Anna = Guid.Parse("7d0f6c1a-2b3c-4d5e-8f90-a1b2c3d4e5f6");
    private static readonly Guid Bo = Guid.Parse("8e1a7d2b-3c4d-4e5f-9a01-b2c3d4e5f6a7");
    private static readonly Guid FormerCarl = Guid.Parse("9f2b8e3c-4d5e-4f6a-8b12-c3d4e5f6a7b8");
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    private readonly InMemoryNotificationRepository _notifications = new();
    private readonly RecordingTrainingClient _training = new(TrainersMembers.Of(
        new TrainersMember(Anna, Active: true), new TrainersMember(Bo, Active: true), new TrainersMember(FormerCarl, Active: false)));

    [Test]
    public async Task Handle_ToOneOfTheTrainersMembers_StoresOneNotificationThatSaysWhoSentIt()
    {
        // Act
        TrainerNotificationResult result = await Send(Anna, "Husk at drikke vand før træningen.").ConfigureAwait(false);

        // Assert
        IReadOnlyList<Notification> annas = await _notifications.ListForMemberAsync(Anna.ToString(), CancellationToken.None).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(result.Outcome, Is.EqualTo(TrainerNotificationOutcome.Sent));
            Assert.That(annas, Has.Count.EqualTo(1));
            Assert.That(annas[0].Kind, Is.EqualTo(Notification.TrainerNotificationKind));
            Assert.That(annas[0].Text, Is.EqualTo("Husk at drikke vand før træningen."));
            Assert.That(annas[0].SentBy, Is.EqualTo(TrainerAccountId.ToString()));
            Assert.That(annas[0].OccurredAt, Is.EqualTo(Now));
        });
    }

    [Test]
    public async Task Handle_ToAFormerMember_IsSentToo()
    {
        // Act: a member whose PT-forløb is no longer active is still the trainer's member (#1115)
        TrainerNotificationResult result = await Send(FormerCarl, "Velkommen tilbage, når du er klar.").ConfigureAwait(false);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(TrainerNotificationOutcome.Sent));
    }

    [Test]
    public async Task Handle_WithoutAMember_SendsOneToEachActiveMemberAndNoneToTheFormer()
    {
        // Act: no member chosen means all the trainer's active members
        TrainerNotificationResult result = await Send(memberId: null, "Centret holder lukket fredag.").ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.Outcome, Is.EqualTo(TrainerNotificationOutcome.Sent));
            Assert.That(result.Sent.Select(notification => notification.MemberId), Is.EquivalentTo(new[] { Anna.ToString(), Bo.ToString() }));
            Assert.That(result.Sent.Select(notification => notification.Id).Distinct(StringComparer.Ordinal).Count(), Is.EqualTo(2));
        });
        Assert.That(await _notifications.ListForMemberAsync(FormerCarl.ToString(), CancellationToken.None).ConfigureAwait(false), Is.Empty);
    }

    [Test]
    public async Task Handle_ToSomeoneWhoIsNotTheTrainersMember_IsRefusedAndStoresNothing()
    {
        // Arrange: a member with no PT-forløb with this trainer
        var someoneElse = Guid.NewGuid();

        // Act
        TrainerNotificationResult result = await Send(someoneElse, "Hej.").ConfigureAwait(false);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(TrainerNotificationOutcome.NotYourMember));
        Assert.That(await _notifications.ListForMemberAsync(someoneElse.ToString(), CancellationToken.None).ConfigureAwait(false), Is.Empty);
    }

    [Test]
    public async Task Handle_ToAllWithNoActiveMembers_IsRefused()
    {
        // Arrange
        var handler = new CreateTrainerNotificationHandler(
            new RecordingTrainingClient(TrainersMembers.Of(new TrainersMember(FormerCarl, Active: false))), _notifications, new FixedTime(Now));

        // Act
        TrainerNotificationResult result = await handler.Handle(Command(memberId: null, "Hej."), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(TrainerNotificationOutcome.NoActiveMembers));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public async Task Handle_WithoutAText_IsRefusedWithoutAskingTraining(string? text)
    {
        // Act
        TrainerNotificationResult result = await Send(Anna, text).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.Outcome, Is.EqualTo(TrainerNotificationOutcome.TextMissing));
            Assert.That(_training.AskedBearerToken, Is.Null);
        });
    }

    [Test]
    public async Task Handle_WithATextLongerThanTheLimit_IsRefused()
    {
        // Act
        TrainerNotificationResult result = await Send(Anna, new string('a', Notification.TrainerTextMaxLength + 1)).ConfigureAwait(false);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(TrainerNotificationOutcome.TextTooLong));
    }

    [Test]
    public async Task Handle_WithATextOfExactlyTheLimit_IsSent()
    {
        // Act
        TrainerNotificationResult result = await Send(Anna, new string('a', Notification.TrainerTextMaxLength)).ConfigureAwait(false);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(TrainerNotificationOutcome.Sent));
    }

    [Test]
    public async Task Handle_AsksTrainingWithTheTrainersOwnToken()
    {
        // Act
        await Send(Anna, "Hej.").ConfigureAwait(false);

        // Assert
        Assert.That(_training.AskedBearerToken, Is.EqualTo(BearerToken));
    }

    [Test]
    public async Task Handle_WhenTrainingIsUnavailable_IsRefusedAndStoresNothing()
    {
        // Arrange
        var handler = new CreateTrainerNotificationHandler(new RecordingTrainingClient(TrainersMembers.Unavailable), _notifications, new FixedTime(Now));

        // Act
        TrainerNotificationResult result = await handler.Handle(Command(Anna, "Hej."), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(TrainerNotificationOutcome.TrainingUnavailable));
        Assert.That(await _notifications.ListForMemberAsync(Anna.ToString(), CancellationToken.None).ConfigureAwait(false), Is.Empty);
    }

    private Task<TrainerNotificationResult> Send(Guid? memberId, string? text)
    {
        var handler = new CreateTrainerNotificationHandler(_training, _notifications, new FixedTime(Now));
        return handler.Handle(Command(memberId, text), CancellationToken.None);
    }

    private static CreateTrainerNotificationCommand Command(Guid? memberId, string? text)
    {
        return new CreateTrainerNotificationCommand(TrainerAccountId, BearerToken, memberId, text);
    }

    /// <summary>Training's answer for the trainer's PT-forløb, and the token it was asked with.</summary>
    private sealed class RecordingTrainingClient(TrainersMembers answer) : ITrainingClient
    {
        public string? AskedBearerToken { get; private set; }

        public Task<TrainersMembers> ListTrainersMembersAsync(string bearerToken, CancellationToken cancellationToken)
        {
            AskedBearerToken = bearerToken;
            return Task.FromResult(answer);
        }
    }
}
