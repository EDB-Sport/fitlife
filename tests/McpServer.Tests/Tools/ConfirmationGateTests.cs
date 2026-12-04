using System.Text.Json;
using McpServer.Booking;
using McpServer.Tools;
using ModelContextProtocol.Protocol;
using Moq;

namespace McpServer.Tests.Tools;

/// <summary>
/// The confirmation gate every changing member tool goes through (#704): without <c>confirm: true</c> it says what the tool would do
/// and sends nothing to Booking; with it, it runs the call. The test needs no real tool: the action is a counter. What it would do
/// names the class session as the member knows it, class type, centre and Danish start time (#1293), read from Booking.
/// </summary>
public sealed class ConfirmationGateTests
{
    private static readonly Guid ClassSessionId = Guid.Parse("6f1f6d0e-0b0e-4a6e-9a43-3c6a0d6f0011");

    [Test]
    public async Task ConfirmGate_WithoutConfirm_ReturnsWhatItWouldDoAndCallsNothing()
    {
        // Arrange
        int calls = 0;
        Mock<IBookingClient> booking = BookingWith(Spinning(new DateTimeOffset(2026, 12, 3, 17, 0, 0, TimeSpan.Zero)));

        // Act
        CallToolResult result = await ConfirmationGate.RunAsync("reserve_seat", ClassSessionId, confirm: false, Find(booking.Object), () =>
        {
            calls++;
            return Task.FromResult(new CallToolResult());
        }).ConfigureAwait(false);

        // Assert
        using var answer = JsonDocument.Parse(Text(result));
        Assert.Multiple(() =>
        {
            Assert.That(calls, Is.Zero);
            Assert.That(result.IsError, Is.Not.True);
            Assert.That(answer.RootElement.GetProperty("tool").GetString(), Is.EqualTo("reserve_seat"));
            Assert.That(answer.RootElement.GetProperty("classSessionId").GetGuid(), Is.EqualTo(ClassSessionId));
            Assert.That(answer.RootElement.GetProperty("confirmed").GetBoolean(), Is.False);
        });
    }

    [Test]
    public async Task ConfirmGate_WithoutConfirm_NamesTheClassTypeTheCentreAndTheDanishStartTime()
    {
        // Arrange: 17:00 UTC in December is 18:00 in Denmark (CET)
        Mock<IBookingClient> booking = BookingWith(Spinning(new DateTimeOffset(2026, 12, 3, 17, 0, 0, TimeSpan.Zero)));

        // Act
        CallToolResult result = await WouldDo(booking.Object).ConfigureAwait(false);

        // Assert: the assistant asks the member, e.g. "Spinning, Aarhus C, 03.12.2026 kl. 18:00?"
        using var answer = JsonDocument.Parse(Text(result));
        Assert.Multiple(() =>
        {
            Assert.That(answer.RootElement.GetProperty("classTypeName").GetString(), Is.EqualTo("Spinning"));
            Assert.That(answer.RootElement.GetProperty("centerName").GetString(), Is.EqualTo("Aarhus C"));
            Assert.That(answer.RootElement.GetProperty("startTime").GetString(), Is.EqualTo("03.12.2026 kl. 18:00"));
            Assert.That(answer.RootElement.GetProperty("message").GetString(), Does.Contain("Spinning, Aarhus C, 03.12.2026 kl. 18:00"));
        });
    }

    [Test]
    public async Task ConfirmGate_WithoutConfirm_InSummer_GivesTheStartInDanishSummerTime()
    {
        // Arrange: 16:00 UTC in July is 18:00 in Denmark (CEST)
        Mock<IBookingClient> booking = BookingWith(Spinning(new DateTimeOffset(2026, 7, 1, 16, 0, 0, TimeSpan.Zero)));

        // Act
        CallToolResult result = await WouldDo(booking.Object).ConfigureAwait(false);

        // Assert
        using var answer = JsonDocument.Parse(Text(result));
        Assert.That(answer.RootElement.GetProperty("startTime").GetString(), Is.EqualTo("01.07.2026 kl. 18:00"));
    }

    [Test]
    public async Task ConfirmGate_WithoutConfirm_ForAClassSessionBookingDoesNotKnow_AnswersWithTheIdOnly()
    {
        // Arrange: Booking's rules are the real guard; with confirm it will say ClassSessionNotFound
        Mock<IBookingClient> booking = BookingWith(classSession: null);

        // Act
        CallToolResult result = await WouldDo(booking.Object).ConfigureAwait(false);

        // Assert
        using var answer = JsonDocument.Parse(Text(result));
        Assert.Multiple(() =>
        {
            Assert.That(result.IsError, Is.Not.True);
            Assert.That(answer.RootElement.GetProperty("classSessionId").GetGuid(), Is.EqualTo(ClassSessionId));
            Assert.That(answer.RootElement.GetProperty("classTypeName").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(answer.RootElement.GetProperty("startTime").ValueKind, Is.EqualTo(JsonValueKind.Null));
        });
    }

    [Test]
    public async Task ConfirmGate_WithoutConfirm_WhenBookingIsUnavailable_AnswersWithTheIdOnly()
    {
        // Arrange
        var booking = new Mock<IBookingClient>();
        booking.Setup(client => client.GetClassSessionAsync(ClassSessionId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new BookingUnavailableException("Booking can't be reached, or answered an error."));

        // Act
        CallToolResult result = await WouldDo(booking.Object).ConfigureAwait(false);

        // Assert
        using var answer = JsonDocument.Parse(Text(result));
        Assert.Multiple(() =>
        {
            Assert.That(result.IsError, Is.Not.True);
            Assert.That(answer.RootElement.GetProperty("centerName").ValueKind, Is.EqualTo(JsonValueKind.Null));
        });
    }

    [Test]
    public async Task ConfirmGate_WithConfirm_RunsTheActionWithoutReadingTheClassSession()
    {
        // Arrange
        int calls = 0;
        var fromTheAction = new CallToolResult { Content = [new TextContentBlock { Text = "done" }] };
        var booking = new Mock<IBookingClient>();

        // Act
        CallToolResult result = await ConfirmationGate.RunAsync("reserve_seat", ClassSessionId, confirm: true, Find(booking.Object), () =>
        {
            calls++;
            return Task.FromResult(fromTheAction);
        }).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(result, Is.SameAs(fromTheAction));
        });
        booking.VerifyNoOtherCalls();
    }

    private static Task<CallToolResult> WouldDo(IBookingClient booking)
    {
        return ConfirmationGate.RunAsync("reserve_seat", ClassSessionId, confirm: false, Find(booking), () => Task.FromResult(new CallToolResult()));
    }

    private static Func<Task<ClassSession?>> Find(IBookingClient booking)
    {
        return () => booking.GetClassSessionAsync(ClassSessionId, CancellationToken.None);
    }

    private static ClassSession Spinning(DateTimeOffset startTime)
    {
        return new ClassSession(ClassSessionId, Guid.NewGuid(), "Aarhus C", Guid.NewGuid(), "Spinning", "Louise", startTime, 45, 20, 3, IsCancelled: false);
    }

    private static Mock<IBookingClient> BookingWith(ClassSession? classSession)
    {
        var booking = new Mock<IBookingClient>();
        booking.Setup(client => client.GetClassSessionAsync(ClassSessionId, It.IsAny<CancellationToken>())).ReturnsAsync(classSession);
        return booking;
    }

    private static string Text(CallToolResult result)
    {
        return result.Content.OfType<TextContentBlock>().Single().Text;
    }
}
