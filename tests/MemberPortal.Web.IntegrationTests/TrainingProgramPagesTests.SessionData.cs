using FitLife.Authentication;
using MemberPortal.Web.Clients.Training;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>
/// The two forms on each træningspas of <c>/personale/pt-forloeb</c> (#1113) through the real pipeline: each posts with the
/// antiforgery token and the field names the browser sends, and reaches Training for that træningspas.
/// </summary>
public sealed partial class TrainingProgramPagesTests
{
    private static readonly Guid AnnasSession = new("0b6f5f7e-2f0c-4b8e-9a51-6d2f4c1e7a90");

    [Test]
    public async Task StaffPage_Traeningsdata_WithTheFieldsTheBrowserSends_WritesThemOnTheTrainingSession()
    {
        // Arrange
        string form = $"traeningsdata-{AnnasSession}";
        _factory.Training.Programs = [AnnasProgramWithASession()];
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Traener).ConfigureAwait(false);

        // Act
        string answer = await PostStaffPageAsync(form, page => new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [PortalForms.FieldName(page, form, $"{form}-ovelse-1")] = "Squat",
            [PortalForms.FieldName(page, form, $"{form}-saet-1")] = "3",
            [PortalForms.FieldName(page, form, $"{form}-gentagelser-1")] = "8",
            [PortalForms.FieldName(page, form, $"{form}-belastning-1")] = "62.5",
        }).ConfigureAwait(false);

        // Assert
        (Guid memberId, Guid sessionId, TrainingData data) = _factory.Training.RecordedTrainingData.Single();
        Assert.Multiple(() =>
        {
            Assert.That((memberId, sessionId), Is.EqualTo((AnnaMember, AnnasSession)));
            Assert.That(data.Exercises, Is.EqualTo(new[] { new Exercise("Squat", 3, 8, 62.5m) }));
            Assert.That(answer, Does.Contain("Træningsdataene er gemt."));
        });
    }

    [Test]
    public async Task StaffPage_Helbredsdata_WithTheFieldsTheBrowserSends_WritesThemOnTheTrainingSession()
    {
        // Arrange
        string form = $"helbredsdata-{AnnasSession}";
        _factory.Training.Programs = [AnnasProgramWithASession()];
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Traener).ConfigureAwait(false);

        // Act
        string answer = await PostStaffPageAsync(form, page => new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [PortalForms.FieldName(page, form, $"{form}-puls")] = "142",
            [PortalForms.FieldName(page, form, $"{form}-vaegt")] = "81.5",
        }).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_factory.Training.RecordedHealthData, Is.EqualTo(new[] { (AnnaMember, AnnasSession, new HealthData(142, 81.5m)) }));
            Assert.That(answer, Does.Contain("Helbredsdataene er gemt."));
        });
    }

    private static TrainingProgramResponse AnnasProgramWithASession()
    {
        return new TrainingProgramResponse(
            AnnaMember,
            Guid.NewGuid(),
            new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero),
            [new TrainingSessionResponse(AnnasSession, new DateTimeOffset(2026, 12, 10, 17, 0, 0, TimeSpan.Zero))],
            Active: true);
    }
}
