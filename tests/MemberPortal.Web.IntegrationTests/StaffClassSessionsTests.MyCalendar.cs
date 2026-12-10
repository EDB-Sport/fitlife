using System.Net;
using FitLife.Authentication;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Training;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary><c>/personale/kalender</c> has the same policy as the other staff pages, and its two forms post through the real pipeline (#1110).</summary>
public partial class StaffClassSessionsTests
{
    private const string MyCalendar = "/personale/kalender";

    [Test]
    public async Task MyAvailableTimes_AsAMember_RedirectsToIngenAdgang()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Medlem).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri(MyCalendar, UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(PortalForms.RedirectPath(_client, response), Is.EqualTo(PortalRoutes.AccessDenied));
            Assert.That(_factory.Training.Calls, Is.Zero);
        });
    }

    [Test]
    public async Task MyAvailableTimes_LaegITiden_WithTheFieldsTheBrowserSends_AddsTheTime()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Traener).ConfigureAwait(false);

        // Act: the inputs' names as the page renders them, which is what a browser posts
        string answer = await PostMyCalendarAsync(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["_handler"] = "laeg-ledig-tid",
            ["Fields.CenterId"] = First.CenterId.ToString(),
            ["Fields.Day"] = "2026-12-04",
            ["Fields.From"] = "09:00",
            ["Fields.Minutes"] = "45",
        }).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(
                _factory.Training.Added,
                Is.EqualTo(new[] { new AddAvailableTimeRequest(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.FromHours(1)), 45, First.CenterId) }));
            Assert.That(answer, Does.Contain("Tiden er lagt i kalenderen."));
        });
    }

    [Test]
    public async Task MyAvailableTimes_Fjern_RemovesThatTime()
    {
        // Arrange
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Traener).ConfigureAwait(false);
        var id = new Guid("33333333-3333-4333-8333-333333333333");

        // Act
        string answer = await PostMyCalendarAsync(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["_handler"] = "fjern-ledig-tid",
            ["RemoveId"] = id.ToString(),
        }).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_factory.Training.Removed, Is.EqualTo(new[] { id }));
            Assert.That(answer, Does.Contain("Tiden er fjernet."));
        });
    }

    // The page's hidden fields, among them the antiforgery token, and the given ones
    private async Task<string> PostMyCalendarAsync(Dictionary<string, string> given)
    {
        string page = await _client.GetStringAsync(new Uri(MyCalendar, UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        foreach ((string name, string value) in given)
        {
            fields[name] = value;
        }

        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri(MyCalendar, UriKind.Relative), form).ConfigureAwait(false);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }

    /// <summary>Training: an empty calendar, and what the page added and removed.</summary>
    private sealed class FakeTraining : ITrainingClient
    {
        public int Calls { get; private set; }

        public List<AddAvailableTimeRequest> Added { get; } = [];

        public List<Guid> Removed { get; } = [];

        public Task<IReadOnlyList<AvailableTimeResponse>> GetMyAvailableTimesAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<IReadOnlyList<AvailableTimeResponse>>([]);
        }

        public Task<ClientResult<int?>> AddAvailableTimeAsync(AddAvailableTimeRequest request, CancellationToken cancellationToken)
        {
            Added.Add(request);
            return Task.FromResult(ClientResult.Ok<int?>(null));
        }

        public Task<ClientResult<int?>> RemoveAvailableTimeAsync(Guid id, CancellationToken cancellationToken)
        {
            Removed.Add(id);
            return Task.FromResult(ClientResult.Ok<int?>(null));
        }

        public Task<IReadOnlyList<TrainingProgramResponse>> GetTrainersTrainingProgramsAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The calendar reads no PT-forløb (#1331).");
        }

        public Task<IReadOnlyList<TrainingProgramResponse>> GetMyTrainingProgramsAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The calendar reads no PT-forløb (#1331).");
        }

        public Task<ClientResult<int?>> StartTrainingProgramAsync(Guid memberId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The calendar starts no PT-forløb (#1331).");
        }

        public Task<ClientResult<int?>> AddTrainingSessionAsync(Guid memberId, DateTimeOffset start, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The calendar adds no træningspas (#1331).");
        }

        public Task<IReadOnlyList<ConsentResponse>> GetMyConsentsAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The calendar reads no Samtykke (#1327).");
        }

        public Task<IReadOnlyList<HealthDataReadResponse>> GetMyHealthDataReadsAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The calendar reads no log of helbredsdata reads (#1327).");
        }

        public Task<ClientResult<int?>> GiveConsentAsync(Guid trainerId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The calendar gives no Samtykke (#1327).");
        }

        public Task<ClientResult<int?>> WithdrawConsentAsync(Guid trainerId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The calendar withdraws no Samtykke (#1327).");
        }

        public Task<ClientResult<int?>> RecordTrainingDataAsync(Guid memberId, Guid sessionId, TrainingData data, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The calendar writes no træningsdata (#1113).");
        }

        public Task<ClientResult<int?>> RecordHealthDataAsync(Guid memberId, Guid sessionId, HealthData data, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The calendar writes no helbredsdata (#1113).");
        }

        public Task<byte[]> GetMyTrainingDataExportAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The calendar exports no træningsdata (#1114).");
        }
    }
}
