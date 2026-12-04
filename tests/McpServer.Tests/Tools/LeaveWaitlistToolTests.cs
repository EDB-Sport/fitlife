using System.Text.Json;
using McpServer.Booking;
using McpServer.Tools;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Protocol;
using Moq;
using static McpServer.Tests.Tools.MemberToolKit;

namespace McpServer.Tests.Tools;

/// <summary>leave_waitlist (#705): behind the confirmation gate, one call to Booking with the caller's own token.</summary>
public sealed class LeaveWaitlistToolTests
{
    [Test]
    public async Task LeaveWaitlist_WithoutConfirm_SaysWhatItWouldDoAndCallsNothing()
    {
        // Arrange
        var booking = new Mock<IBookingClient>();

        // Act
        CallToolResult result = await Tool(booking.Object).LeaveWaitlist(ClassSessionId, confirm: false, CancellationToken.None).ConfigureAwait(false);

        // Assert
        using JsonDocument wouldDo = Parse(result);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsError, Is.Not.True);
            Assert.That(wouldDo.RootElement.GetProperty("tool").GetString(), Is.EqualTo("leave_waitlist"));
            Assert.That(wouldDo.RootElement.GetProperty("classSessionId").GetGuid(), Is.EqualTo(ClassSessionId));
            Assert.That(wouldDo.RootElement.GetProperty("confirmed").GetBoolean(), Is.False);
        });
        // It reads the class session to name it (#1293), and sends nothing that changes it
        booking.Verify(client => client.GetClassSessionAsync(ClassSessionId, It.IsAny<CancellationToken>()), Times.Once);
        booking.VerifyNoOtherCalls();
    }

    [Test]
    public async Task LeaveWaitlist_WithConfirm_CallsBookingOnce()
    {
        // Arrange
        var booking = new Mock<IBookingClient>();
        booking.Setup(client => client.LeaveWaitlistAsync(ClassSessionId, Authorization, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BookingAnswer.Ok(new Done(ClassSessionId)));

        // Act
        CallToolResult result = await Tool(booking.Object).LeaveWaitlist(ClassSessionId, confirm: true, CancellationToken.None).ConfigureAwait(false);

        // Assert
        booking.Verify(client => client.LeaveWaitlistAsync(ClassSessionId, Authorization, It.IsAny<CancellationToken>()), Times.Once);
        booking.VerifyNoOtherCalls();
        using JsonDocument answer = Parse(result);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsError, Is.Not.True);
            Assert.That(answer.RootElement.GetProperty("classSessionId").GetGuid(), Is.EqualTo(ClassSessionId));
            Assert.That(answer.RootElement.GetProperty("done").GetBoolean(), Is.True);
        });
    }

    [Test]
    public async Task LeaveWaitlist_WhenBookingRejects_ReturnsTheCodeAndASentence()
    {
        // Act
        CallToolResult result = await CallWith(BookingAnswer.Rejected<Done>(409, "MembershipUnavailable")).ConfigureAwait(false);

        // Assert
        using JsonDocument error = Parse(result);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsError, Is.True);
            Assert.That(error.RootElement.GetProperty("code").GetString(), Is.EqualTo("MembershipUnavailable"));
            Assert.That(error.RootElement.GetProperty("message").GetString(), Is.EqualTo(MemberToolErrors.Rejected));
        });
    }

    [Test]
    public async Task LeaveWaitlist_WhenBookingAnswers403_SaysTheAccountIsNotAMember()
    {
        // Act: Booking says no with 403 (#369). A staff-only account's token stops before Booking, with MissingScope (#977)
        CallToolResult result = await CallWith(BookingAnswer.Rejected<Done>(403, string.Empty)).ConfigureAwait(false);

        // Assert
        using JsonDocument error = Parse(result);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsError, Is.True);
            Assert.That(error.RootElement.GetProperty("message").GetString(), Is.EqualTo(MemberToolErrors.NotAMember));
        });
    }

    [Test]
    public async Task LeaveWaitlist_WhenBookingCantBeReached_SaysSoWithoutTheException()
    {
        // Arrange
        var booking = new Mock<IBookingClient>();
        booking.Setup(client => client.LeaveWaitlistAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new BookingUnavailableException("Booking answered 503 at Some.Stack.Frame"));

        // Act
        CallToolResult result = await Tool(booking.Object).LeaveWaitlist(ClassSessionId, confirm: true, CancellationToken.None).ConfigureAwait(false);

        // Assert
        using JsonDocument error = Parse(result);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsError, Is.True);
            Assert.That(error.RootElement.GetProperty("message").GetString(), Is.EqualTo(MemberToolErrors.BookingUnavailable));
            Assert.That(Text(result), Does.Not.Contain("Some.Stack.Frame"));
        });
    }

    private static async Task<CallToolResult> CallWith(BookingAnswer<Done> answer)
    {
        var booking = new Mock<IBookingClient>();
        booking.Setup(client => client.LeaveWaitlistAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(answer);
        return await Tool(booking.Object).LeaveWaitlist(ClassSessionId, confirm: true, CancellationToken.None).ConfigureAwait(false);
    }

    private static LeaveWaitlistTool Tool(IBookingClient booking)
    {
        return new LeaveWaitlistTool(booking, Request(), NullLogger<LeaveWaitlistTool>.Instance);
    }
}
