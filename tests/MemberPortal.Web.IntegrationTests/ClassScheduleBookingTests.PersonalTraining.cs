using System.Net;
using MemberPortal.Web.Clients.Booking;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>"Tilmeld" on <c>/personlig-traening</c> posts to the address that holds the chosen time (#1144, #1104).</summary>
public sealed partial class ClassScheduleBookingTests
{
    private static readonly ClassSessionResponse Training = Session(new Guid("33333333-3333-4333-8333-333333333333"), freeSeats: 1) with { IsPersonalTraining = true };

    [Test]
    public async Task PersonalTrainingTimes_Book_ReservesTheChosenTime()
    {
        // Arrange
        _factory.Booking.Sessions = [Training];
        using HttpResponseMessage logIn = await LogInAsync().ConfigureAwait(false);

        // Act
        string answer = await PostBookAsync().ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_factory.Booking.Reserved, Is.EqualTo(new[] { Training.Id }));
            Assert.That(answer, Does.Contain("Du er tilmeldt personlig træning."));
        });
    }

    [Test]
    public async Task PersonalTrainingTimes_Book_WhenTheTimeIsTakenByThen_ShowsTheSentence()
    {
        // Arrange: the page shows "Tilmeld", then another member takes the time before the POST arrives
        _factory.Booking.Sessions = [Training];
        using HttpResponseMessage logIn = await LogInAsync().ConfigureAwait(false);

        // Act
        string answer = await PostBookAsync(() => _factory.Booking.Sessions = [Training with { FreeSeats = 0 }]).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_factory.Booking.Asked, Is.EqualTo(new[] { Training.Id }));
            Assert.That(answer, Does.Contain("Tiden er ikke længere ledig. Vælg en anden."));
        });
    }

    // What the browser sends for "Tilmeld": the form's name and the antiforgery token, to the page's own address
    private async Task<string> PostBookAsync(Action? beforeThePost = null)
    {
        var address = new Uri($"/personlig-traening?tid={Training.Id}", UriKind.Relative);
        Dictionary<string, string> fields = PortalForms.HiddenFields(await _client.GetStringAsync(address).ConfigureAwait(false));
        fields["_handler"] = "book-tid";
        beforeThePost?.Invoke();
        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(address, form).ConfigureAwait(false);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }
}
