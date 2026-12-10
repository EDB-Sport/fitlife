using System.Text.Json;
using McpServer.Booking;
using McpServer.Tools;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Protocol;
using Moq;
using static McpServer.Tests.Tools.MemberToolKit;

namespace McpServer.Tests.Tools;

/// <summary>reserve_seat (#705): behind the confirmation gate, one call to Booking with the caller's own token.</summary>
public sealed class ReserveSeatToolTests
{
    private static readonly Guid MemberId = Guid.Parse("5d0a8a4e-1c2b-4d3e-9f80-0a1b2c3d4e5f");

    [Test]
    public async Task ReserveSeat_WithoutConfirm_SaysWhatItWouldDoAndCallsNothing()
    {
        // Arrange
        var booking = new Mock<IBookingClient>();

        // Act
        CallToolResult result = await Tool(booking.Object).ReserveSeat(ClassSessionId, confirm: false, CancellationToken.None).ConfigureAwait(false);

        // Assert
        using JsonDocument wouldDo = Parse(result);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsError, Is.Not.True);
            Assert.That(wouldDo.RootElement.GetProperty("tool").GetString(), Is.EqualTo("reserve_seat"));
            Assert.That(wouldDo.RootElement.GetProperty("classSessionId").GetGuid(), Is.EqualTo(ClassSessionId));
            Assert.That(wouldDo.RootElement.GetProperty("confirmed").GetBoolean(), Is.False);
        });
        // It reads the class session to name it (#1293), and sends nothing that changes it
        booking.Verify(client => client.GetClassSessionAsync(ClassSessionId, It.IsAny<CancellationToken>()), Times.Once);
        booking.VerifyNoOtherCalls();
    }

    [Test]
    public async Task ReserveSeat_WithConfirm_CallsBookingOnce()
    {
        // Arrange
        var booking = new Mock<IBookingClient>();
        booking.Setup(client => client.ReserveSeatAsync(ClassSessionId, Authorization, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BookingAnswer.Ok(new Reservation(ClassSessionId, MemberId)));

        // Act
        CallToolResult result = await Tool(booking.Object).ReserveSeat(ClassSessionId, confirm: true, CancellationToken.None).ConfigureAwait(false);

        // Assert
        booking.Verify(client => client.ReserveSeatAsync(ClassSessionId, Authorization, It.IsAny<CancellationToken>()), Times.Once);
        booking.VerifyNoOtherCalls();
        using JsonDocument reservation = Parse(result);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsError, Is.Not.True);
            Assert.That(reservation.RootElement.GetProperty("classSessionId").GetGuid(), Is.EqualTo(ClassSessionId));
            Assert.That(reservation.RootElement.GetProperty("memberId").GetGuid(), Is.EqualTo(MemberId));
        });
    }

    [Test]
    public async Task ReserveSeat_WhenBookingRejects_ReturnsTheCodeAndASentence()
    {
        // Act
        CallToolResult result = await CallWith(BookingAnswer.Rejected<Reservation>(409, "ClassSessionFull")).ConfigureAwait(false);

        // Assert
        using JsonDocument error = Parse(result);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsError, Is.True);
            Assert.That(error.RootElement.GetProperty("code").GetString(), Is.EqualTo("ClassSessionFull"));
            Assert.That(error.RootElement.GetProperty("message").GetString(), Is.EqualTo(MemberToolErrors.Rejected));
        });
    }

    [Test]
    public async Task ReserveSeat_WhenBookingAnswers403_SaysTheAccountIsNotAMember()
    {
        // Act: Booking says no with 403 (#369). A staff-only account's token stops before Booking, with MissingScope (#977)
        CallToolResult result = await CallWith(BookingAnswer.Rejected<Reservation>(403, string.Empty)).ConfigureAwait(false);

        // Assert
        using JsonDocument error = Parse(result);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsError, Is.True);
            Assert.That(error.RootElement.GetProperty("message").GetString(), Is.EqualTo(MemberToolErrors.NotAMember));
        });
    }

    [Test]
    public async Task ReserveSeat_WhenBookingCantBeReached_SaysSoWithoutTheException()
    {
        // Arrange
        var booking = new Mock<IBookingClient>();
        booking.Setup(client => client.ReserveSeatAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new BookingUnavailableException("Booking answered 503 at Some.Stack.Frame"));

        // Act
        CallToolResult result = await Tool(booking.Object).ReserveSeat(ClassSessionId, confirm: true, CancellationToken.None).ConfigureAwait(false);

        // Assert
        using JsonDocument error = Parse(result);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsError, Is.True);
            Assert.That(error.RootElement.GetProperty("message").GetString(), Is.EqualTo(MemberToolErrors.BookingUnavailable));
            Assert.That(Text(result), Does.Not.Contain("Some.Stack.Frame"));
        });
    }

    private static async Task<CallToolResult> CallWith(BookingAnswer<Reservation> answer)
    {
        var booking = new Mock<IBookingClient>();
        booking.Setup(client => client.ReserveSeatAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(answer);
        return await Tool(booking.Object).ReserveSeat(ClassSessionId, confirm: true, CancellationToken.None).ConfigureAwait(false);
    }

    private static ReserveSeatTool Tool(IBookingClient booking)
    {
        return new ReserveSeatTool(booking, Request(), NullLogger<ReserveSeatTool>.Instance);
    }
}
