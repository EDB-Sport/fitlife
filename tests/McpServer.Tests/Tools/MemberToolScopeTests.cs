using System.Text.Json;
using McpServer.Booking;
using McpServer.Tools;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Protocol;
using Moq;
using static McpServer.Tests.Tools.MemberToolKit;

namespace McpServer.Tests.Tools;

/// <summary>
/// A scope per tool (#977): a member tool whose caller's token lacks the tool's scope answers a tool error that names the scope, and
/// Booking is never called.
/// </summary>
public sealed class MemberToolScopeTests
{
    [TestCase("reserve_seat")]
    [TestCase("cancel_reservation")]
    [TestCase("join_waitlist")]
    [TestCase("leave_waitlist")]
    public async Task WriteTool_WithOnlyTheReadScope_NamesTheWriteScopeAndNeverCallsBooking(string toolName)
    {
        // Arrange
        var booking = new Mock<IBookingClient>();

        // Act
        CallToolResult result = await CallWriteTool(toolName, booking.Object, BearerWith(ReadScope), confirm: true).ConfigureAwait(false);

        // Assert
        AssertMissingScope(result, WriteScope);
        booking.VerifyNoOtherCalls();
    }

    [Test]
    public async Task ReserveSeat_WithoutTheWriteScopeAndWithoutConfirm_NamesTheScopeInsteadOfWhatItWouldDo()
    {
        // Arrange
        var booking = new Mock<IBookingClient>();

        // Act
        CallToolResult result = await CallWriteTool("reserve_seat", booking.Object, BearerWith(ReadScope), confirm: false).ConfigureAwait(false);

        // Assert
        AssertMissingScope(result, WriteScope);
        booking.VerifyNoOtherCalls();
    }

    [Test]
    public async Task ListMyReservations_WithOnlyTheWriteScope_NamesTheReadScopeAndNeverCallsBooking()
    {
        // Arrange
        var booking = new Mock<IBookingClient>();

        // Act
        CallToolResult result = await ListWith(booking.Object, BearerWith(WriteScope)).ConfigureAwait(false);

        // Assert
        AssertMissingScope(result, ReadScope);
        booking.VerifyNoOtherCalls();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("reservations:write-all")]
    [TestCase("Reservations:Write")]
    public async Task WriteTool_WithoutExactlyTheScope_IsRejected(string? scope)
    {
        // Arrange
        var booking = new Mock<IBookingClient>();

        // Act
        CallToolResult result = await CallWriteTool("reserve_seat", booking.Object, BearerWith(scope), confirm: true).ConfigureAwait(false);

        // Assert
        AssertMissingScope(result, WriteScope);
        booking.VerifyNoOtherCalls();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("Basic dXNlcjpwYXNz")]
    [TestCase("Bearer not-a-token")]
    public async Task MemberTool_WithoutAReadableToken_SaysToLogInAndNeverCallsBooking(string? authorization)
    {
        // Arrange
        var booking = new Mock<IBookingClient>();

        // Act
        CallToolResult result = await ListWith(booking.Object, authorization).ConfigureAwait(false);

        // Assert
        using JsonDocument error = Parse(result);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsError, Is.True);
            Assert.That(error.RootElement.GetProperty("message").GetString(), Is.EqualTo(MemberToolErrors.LogIn));
        });
        booking.VerifyNoOtherCalls();
    }

    private static void AssertMissingScope(CallToolResult result, string scope)
    {
        using JsonDocument error = Parse(result);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsError, Is.True);
            Assert.That(error.RootElement.GetProperty("code").GetString(), Is.EqualTo("MissingScope"));
            Assert.That(error.RootElement.GetProperty("message").GetString(), Does.Contain(scope));
        });
    }

    private static Task<CallToolResult> ListWith(IBookingClient booking, string? authorization)
    {
        return new MyReservationsTools(booking, Request(authorization), NullLogger<MyReservationsTools>.Instance).ListMyReservations(CancellationToken.None);
    }

    private static Task<CallToolResult> CallWriteTool(string toolName, IBookingClient booking, string authorization, bool confirm)
    {
        IHttpContextAccessor request = Request(authorization);
        switch (toolName)
        {
            case "reserve_seat":
                return new ReserveSeatTool(booking, request, NullLogger<ReserveSeatTool>.Instance)
                    .ReserveSeat(ClassSessionId, confirm, CancellationToken.None);
            case "cancel_reservation":
                return new CancelReservationTool(booking, request, NullLogger<CancelReservationTool>.Instance)
                    .CancelReservation(ClassSessionId, confirm, CancellationToken.None);
            case "join_waitlist":
                return new JoinWaitlistTool(booking, request, NullLogger<JoinWaitlistTool>.Instance)
                    .JoinWaitlist(ClassSessionId, confirm, CancellationToken.None);
            case "leave_waitlist":
                return new LeaveWaitlistTool(booking, request, NullLogger<LeaveWaitlistTool>.Instance)
                    .LeaveWaitlist(ClassSessionId, confirm, CancellationToken.None);
            default:
                throw new ArgumentOutOfRangeException(nameof(toolName), toolName, "Not a write tool.");
        }
    }
}
