using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FitLife.Authentication;
using TrainingService.Domain;

namespace TrainingService.IntegrationTests;

/// <summary>
/// <c>GET /training-programs</c> says of each of the Træner's PT-forløb whether it is active or former (#1115), so the
/// portal shows the trainer's members in two lists. Only the token's own PT-forløb are listed.
/// </summary>
public sealed class TrainingProgramActiveEndpointTests
{
    private readonly TrainingServiceFactory _factory = new();

    [OneTimeTearDown]
    public async Task Stop()
    {
        await _factory.DisposeAsync().ConfigureAwait(false);
    }

    [Test]
    public async Task List_AsATraener_SaysWhichOfTheirOwnAreActive()
    {
        // Arrange: one PT-forløb started now, one whose only træningspas was long ago, and another trainer's
        var trainerId = Guid.NewGuid();
        var newMember = Guid.NewGuid();
        var formerMember = Guid.NewGuid();
        DateTimeOffset longAgo = DateTimeOffset.UtcNow.AddDays(-120);
        using HttpClient trainer = ClientWith(trainerId);
        using HttpResponseMessage started = await trainer.PostAsJsonAsync(ProgramsUri, new { memberId = newMember }).ConfigureAwait(false);
        await _factory.Programs.SaveAsync(
            TrainingProgram.Restore(formerMember, trainerId, longAgo, [new TrainingSession(Guid.NewGuid(), longAgo.AddDays(7))], version: 1),
            CancellationToken.None).ConfigureAwait(false);
        await _factory.Programs.SaveAsync(TrainingProgram.Start(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow), CancellationToken.None).ConfigureAwait(false);

        // Act
        using HttpResponseMessage listed = await trainer.GetAsync(ProgramsUri).ConfigureAwait(false);

        // Assert
        using JsonDocument body = JsonDocument.Parse(await listed.Content.ReadAsStringAsync().ConfigureAwait(false));
        var active = body.RootElement.EnumerateArray()
            .ToDictionary(program => program.GetProperty("memberId").GetGuid(), program => program.GetProperty("active").GetBoolean());
        Assert.That(active, Is.EquivalentTo(new Dictionary<Guid, bool> { [newMember] = true, [formerMember] = false }));
    }

    private static Uri ProgramsUri => new("/training-programs", UriKind.Relative);

    private HttpClient ClientWith(Guid accountId)
    {
        HttpClient client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.For(accountId, FitLifeRoles.Traener));
        return client;
    }
}
