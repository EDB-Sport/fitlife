using System.Text.Json;
using McpServer.Booking;
using McpServer.Tools;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Protocol;
using Moq;

namespace McpServer.Tests.Tools;

/// <summary>
/// The member tool list_my_reservations (#704): it passes the caller's own token to Booking and Booking's answer back. Who the member
/// is, and whether the account is one, is Booking's to say (PA3, #369).
/// </summary>
public sealed class MyReservationsToolsTests
{
    private static readonly string Authorization = MemberToolKit.Authorization;

    private static readonly MyReservations FromBooking = new(
        [new MyReservation(Guid.Parse("6f1f6d0e-0b0e-4a6e-9a43-3c6a0d6f0011"), "Spinning", "Aarhus", new DateTimeOffset(2026, 12, 1, 17, 0, 0, TimeSpan.FromHours(1)))],
        [new MyWaitlistEntry(Guid.Parse("6f1f6d0e-0b0e-4a6e-9a43-3c6a0d6f0012"), "Yoga", "Aarhus", new DateTimeOffset(2026, 12, 2, 18, 0, 0, TimeSpan.FromHours(1)), Position: 2)]);

    [Test]
    public async Task ListMyReservations_CallsBookingOnceWithTheCallersToken()
    {
        // Arrange
        var booking = new Mock<IBookingClient>();
        booking.Setup(client => client.GetMyReservationsAsync(Authorization, It.IsAny<CancellationToken>())).ReturnsAsync(BookingAnswer.Ok(FromBooking));
        MyReservationsTools tools = Tools(booking.Object, Authorization);

        // Act
        await tools.ListMyReservations(CancellationToken.None).ConfigureAwait(false);

        // Assert
        booking.Verify(client => client.GetMyReservationsAsync(Authorization, It.IsAny<CancellationToken>()), Times.Once);
        booking.VerifyNoOtherCalls();
    }

    [Test]
    public async Task ListMyReservations_WhenBookingAnswers_ReturnsTheReservationsAndWaitlistEntries()
    {
        // Arrange
        var booking = new Mock<IBookingClient>();
        booking.Setup(client => client.GetMyReservationsAsync(Authorization, It.IsAny<CancellationToken>())).ReturnsAsync(BookingAnswer.Ok(FromBooking));
        MyReservationsTools tools = Tools(booking.Object, Authorization);

        // Act
        CallToolResult result = await tools.ListMyReservations(CancellationToken.None).ConfigureAwait(false);

        // Assert
        MyReservations? answer = JsonSerializer.Deserialize<MyReservations>(Text(result), JsonSerializerOptions.Web);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsError, Is.Not.True);
            Assert.That(answer?.Reservations, Is.EqualTo(FromBooking.Reservations));
            Assert.That(answer?.WaitlistEntries, Is.EqualTo(FromBooking.WaitlistEntries));
        });
    }

    [Test]
    public async Task ListMyReservations_WhenBookingAnswers403_SaysTheAccountIsNotAMember()
    {
        // Arrange: Booking says no with 403 (#369). A staff-only account's token stops before Booking, with MissingScope (#977)
        CallToolResult result = await CallWith(BookingAnswer.Rejected<MyReservations>(403, "MembershipNotActive")).ConfigureAwait(false);

        // Act
        using var error = JsonDocument.Parse(Text(result));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsError, Is.True);
            Assert.That(error.RootElement.GetProperty("code").GetString(), Is.EqualTo("MembershipNotActive"));
            Assert.That(error.RootElement.GetProperty("message").GetString(), Is.EqualTo(MemberToolErrors.NotAMember));
        });
    }

    [Test]
    public async Task ListMyReservations_WhenBookingAnswers401_SaysToLogIn()
    {
        // Arrange
        CallToolResult result = await CallWith(BookingAnswer.Rejected<MyReservations>(401, string.Empty)).ConfigureAwait(false);

        // Act
        using var error = JsonDocument.Parse(Text(result));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsError, Is.True);
            Assert.That(error.RootElement.GetProperty("message").GetString(), Is.EqualTo(MemberToolErrors.LogIn));
        });
    }

    [Test]
    public async Task ListMyReservations_WhenBookingCantBeReached_SaysSoWithoutTheException()
    {
        // Arrange
        var booking = new Mock<IBookingClient>();
        booking.Setup(client => client.GetMyReservationsAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new BookingUnavailableException("Booking answered 503 at Some.Stack.Frame"));
        MyReservationsTools tools = Tools(booking.Object, Authorization);

        // Act
        CallToolResult result = await tools.ListMyReservations(CancellationToken.None).ConfigureAwait(false);

        // Assert
        using var error = JsonDocument.Parse(Text(result));
        Assert.Multiple(() =>
        {
            Assert.That(result.IsError, Is.True);
            Assert.That(error.RootElement.GetProperty("message").GetString(), Is.EqualTo(MemberToolErrors.BookingUnavailable));
            Assert.That(Text(result), Does.Not.Contain("Some.Stack.Frame"));
        });
    }

    private static async Task<CallToolResult> CallWith(BookingAnswer<MyReservations> answer)
    {
        var booking = new Mock<IBookingClient>();
        booking.Setup(client => client.GetMyReservationsAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(answer);
        return await Tools(booking.Object, Authorization).ListMyReservations(CancellationToken.None).ConfigureAwait(false);
    }

    private static MyReservationsTools Tools(IBookingClient booking, string authorization)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = authorization;
        var accessor = new HttpContextAccessor { HttpContext = context };
        return new MyReservationsTools(booking, accessor, NullLogger<MyReservationsTools>.Instance);
    }

    private static string Text(CallToolResult result)
    {
        return result.Content.OfType<TextContentBlock>().Single().Text;
    }
}
