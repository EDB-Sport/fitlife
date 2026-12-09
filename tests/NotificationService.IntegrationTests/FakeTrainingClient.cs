using NotificationService.Clients;

namespace NotificationService.IntegrationTests;

/// <summary>
/// Training in front of the service's endpoints (#1118): the members of the personlig træner behind a token, by the token
/// Training gets. A token in <see cref="UnavailableFor"/> gets no usable answer; every other trainer has no members.
/// </summary>
internal sealed class FakeTrainingClient : ITrainingClient
{
    /// <summary>Gets each trainer's members, by the trainer's token.</summary>
    public Dictionary<string, TrainersMember[]> MembersByToken { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the tokens Training gives no usable answer for.</summary>
    public HashSet<string> UnavailableFor { get; } = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public Task<TrainersMembers> ListTrainersMembersAsync(string bearerToken, CancellationToken cancellationToken)
    {
        if (UnavailableFor.Contains(bearerToken))
        {
            return Task.FromResult(TrainersMembers.Unavailable);
        }

        return Task.FromResult(TrainersMembers.Of(MembersByToken.GetValueOrDefault(bearerToken) ?? []));
    }
}
