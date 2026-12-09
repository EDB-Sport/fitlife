using NotificationService.Clients;
using NotificationService.Models;
using NotificationService.Repositories;

namespace NotificationService.Application;

/// <summary>
/// Handles <see cref="CreateTrainerNotificationCommand"/> (#1118): checks the text, asks Training who the trainer's members
/// are with the trainer's own token, and stores one Notifikation per member that says who sent it. One member must be the
/// trainer's, active or former; no member means all the trainer's active members.
/// </summary>
public sealed partial class CreateTrainerNotificationHandler
{
    private readonly ITrainingClient _training;
    private readonly INotificationRepository _notifications;
    private readonly TimeProvider _time;
    private readonly ILogger<CreateTrainerNotificationHandler>? _logger;

    /// <summary>Creates the handler.</summary>
    /// <param name="training">Who the trainer's members are.</param>
    /// <param name="notifications">Where the notifications are stored.</param>
    /// <param name="time">Now.</param>
    /// <param name="logger">Logs each sent notification, as the event-based ones are logged; none in the unit tests.</param>
    public CreateTrainerNotificationHandler(
        ITrainingClient training, INotificationRepository notifications, TimeProvider time, ILogger<CreateTrainerNotificationHandler>? logger = null)
    {
        _training = training;
        _notifications = notifications;
        _time = time;
        _logger = logger;
    }

    /// <summary>Sends the trainer's Notifikation.</summary>
    /// <param name="command">The trainer, their token, the member or none for all, and the text.</param>
    /// <param name="cancellationToken">Stops the calls.</param>
    /// <returns>The notifications sent, or why none were.</returns>
    public async Task<TrainerNotificationResult> Handle(CreateTrainerNotificationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (string.IsNullOrWhiteSpace(command.Text))
        {
            return TrainerNotificationResult.Refused(TrainerNotificationOutcome.TextMissing);
        }

        if (command.Text.Length > Notification.TrainerTextMaxLength)
        {
            return TrainerNotificationResult.Refused(TrainerNotificationOutcome.TextTooLong);
        }

        TrainersMembers members = await _training.ListTrainersMembersAsync(command.BearerToken, cancellationToken).ConfigureAwait(false);
        if (members.IsUnavailable)
        {
            return TrainerNotificationResult.Refused(TrainerNotificationOutcome.TrainingUnavailable);
        }

        Guid[] recipients = Recipients(command.MemberId, members);
        if (recipients.Length == 0)
        {
            return TrainerNotificationResult.Refused(command.MemberId is null ? TrainerNotificationOutcome.NoActiveMembers : TrainerNotificationOutcome.NotYourMember);
        }

        IReadOnlyList<Notification> sent = await StoreAsync(command.TrainerAccountId, recipients, command.Text, cancellationToken).ConfigureAwait(false);
        return new TrainerNotificationResult(TrainerNotificationOutcome.Sent, sent);
    }

    // The one member, when they are the trainer's, active or former; with no member, each active member
    private static Guid[] Recipients(Guid? memberId, TrainersMembers members)
    {
        if (memberId is Guid member)
        {
            return [.. members.Members.Where(candidate => candidate.MemberId == member).Select(candidate => candidate.MemberId).Distinct()];
        }

        return [.. members.Members.Where(candidate => candidate.Active).Select(candidate => candidate.MemberId).Distinct()];
    }

    // One notification per member, under one id for the send
    private async Task<IReadOnlyList<Notification>> StoreAsync(Guid trainerAccountId, Guid[] recipients, string text, CancellationToken cancellationToken)
    {
        var sendingId = Guid.NewGuid();
        DateTimeOffset now = _time.GetUtcNow();
        var sent = new List<Notification>();
        foreach (Guid recipient in recipients)
        {
            var notification = Notification.FromTrainer(sendingId, trainerAccountId, recipient, text, now);
            await _notifications.TryAddAsync(notification, cancellationToken).ConfigureAwait(false);
            sent.Add(notification);
            if (_logger is not null)
            {
                LogSent(_logger, notification.MemberId, trainerAccountId);
            }
        }

        return sent;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "TrainerNotificationSent: to member {MemberId} from trainer {TrainerAccountId}")]
    private static partial void LogSent(ILogger logger, string memberId, Guid trainerAccountId);
}
