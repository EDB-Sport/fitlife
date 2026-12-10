using System.Text.Json;
using McpServer.Booking;
using McpServer.Tools;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Protocol;
using Moq;

namespace McpServer.Tests.Tools;

/// <summary>
/// The MCP tool list_class_sessions (#214): it asks Booking through <see cref="IBookingClient"/> and passes the answer on.
/// The server holds no business rule (PA3), so it doesn't filter, sort or decide anything.
/// </summary>
public sealed class ClassScheduleToolsTests
{
    private static readonly Guid CenterId = Guid.Parse("6f1f6d0e-0b0e-4a6e-9a43-3c6a0d6f0001");

    private static readonly Guid ClassTypeId = Guid.Parse("6f1f6d0e-0b0e-4a6e-9a43-3c6a0d6f0020");

    private static readonly ClassSession LaterSession = new(
        Guid.Parse("6f1f6d0e-0b0e-4a6e-9a43-3c6a0d6f0010"),
        CenterId,
        "Aarhus",
        Guid.Parse("6f1f6d0e-0b0e-4a6e-9a43-3c6a0d6f0020"),
        "Yoga",
        "Louise",
        new DateTimeOffset(2026, 12, 2, 18, 0, 0, TimeSpan.FromHours(1)),
        DurationMinutes: 60,
        Capacity: 15,
        FreeSeats: 0,
        IsCancelled: true);

    private static readonly ClassSession EarlierSession = LaterSession with
    {
        Id = Guid.Parse("6f1f6d0e-0b0e-4a6e-9a43-3c6a0d6f0011"),
        ClassTypeName = "Spinning",
        StartTime = new DateTimeOffset(2026, 12, 1, 17, 0, 0, TimeSpan.FromHours(1)),
        FreeSeats = 3,
        IsCancelled = false,
    };

    [Test]
    public async Task ListClassSessions_WhenBookingAnswers_ReturnsItsClassSessions()
    {
        // Arrange: in Booking's order, which isn't by start and has a cancelled session; the tool keeps it all as it is
        ClassSession[] fromBooking = [LaterSession, EarlierSession];
        var booking = new Mock<IBookingClient>();
        booking.Setup(client => client.GetClassSessionsAsync(CenterId, null, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(fromBooking);
        var tools = new ClassScheduleTools(booking.Object, NullLogger<ClassScheduleTools>.Instance);

        // Act
        CallToolResult result = await tools.ListClassSessions(CenterId, classTypeId: null, from: null, to: null, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(result.IsError, Is.Not.True);
        Assert.That(JsonSerializer.Deserialize<ClassSession[]>(Text(result), JsonSerializerOptions.Web), Is.EqualTo(fromBooking));
    }

    [Test]
    public async Task ListClassSessions_WithoutACenterId_AsksBookingForEveryCenter()
    {
        // Arrange
        var booking = new Mock<IBookingClient>();
        booking.Setup(client => client.GetClassSessionsAsync(null, null, null, null, It.IsAny<CancellationToken>())).ReturnsAsync([EarlierSession]);
        var tools = new ClassScheduleTools(booking.Object, NullLogger<ClassScheduleTools>.Instance);

        // Act
        CallToolResult result = await tools.ListClassSessions(centerId: null, classTypeId: null, from: null, to: null, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(JsonSerializer.Deserialize<ClassSession[]>(Text(result), JsonSerializerOptions.Web), Is.EqualTo(new[] { EarlierSession }));
        booking.Verify(client => client.GetClassSessionsAsync(null, null, null, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task ListClassSessions_WithAClassTypeId_AsksBookingForThatClassType()
    {
        // Arrange
        var booking = new Mock<IBookingClient>();
        booking.Setup(client => client.GetClassSessionsAsync(null, ClassTypeId, null, null, It.IsAny<CancellationToken>())).ReturnsAsync([EarlierSession]);
        var tools = new ClassScheduleTools(booking.Object, NullLogger<ClassScheduleTools>.Instance);

        // Act
        CallToolResult result = await tools.ListClassSessions(centerId: null, classTypeId: ClassTypeId, from: null, to: null, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(JsonSerializer.Deserialize<ClassSession[]>(Text(result), JsonSerializerOptions.Web), Is.EqualTo(new[] { EarlierSession }));
        booking.Verify(client => client.GetClassSessionsAsync(null, ClassTypeId, null, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task ListClassSessions_WithACenterIdAndAClassTypeId_AsksBookingWithBoth()
    {
        // Arrange
        var booking = new Mock<IBookingClient>();
        booking.Setup(client => client.GetClassSessionsAsync(CenterId, ClassTypeId, null, null, It.IsAny<CancellationToken>())).ReturnsAsync([EarlierSession]);
        var tools = new ClassScheduleTools(booking.Object, NullLogger<ClassScheduleTools>.Instance);

        // Act
        CallToolResult result = await tools.ListClassSessions(CenterId, ClassTypeId, from: null, to: null, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(JsonSerializer.Deserialize<ClassSession[]>(Text(result), JsonSerializerOptions.Web), Is.EqualTo(new[] { EarlierSession }));
        booking.Verify(client => client.GetClassSessionsAsync(CenterId, ClassTypeId, null, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task ListClassSessions_WithFromAndTo_AsksBookingForThatWindow()
    {
        // Arrange (#1205)
        var booking = new Mock<IBookingClient>();
        booking.Setup(client => client.GetClassSessionsAsync(null, null, new DateOnly(2026, 12, 4), new DateOnly(2026, 12, 6), It.IsAny<CancellationToken>())).ReturnsAsync([EarlierSession]);
        var tools = new ClassScheduleTools(booking.Object, NullLogger<ClassScheduleTools>.Instance);

        // Act
        CallToolResult result = await tools.ListClassSessions(
            centerId: null, classTypeId: null, from: new DateOnly(2026, 12, 4), to: new DateOnly(2026, 12, 6), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(JsonSerializer.Deserialize<ClassSession[]>(Text(result), JsonSerializerOptions.Web), Is.EqualTo(new[] { EarlierSession }));
        booking.Verify(
            client => client.GetClassSessionsAsync(null, null, new DateOnly(2026, 12, 4), new DateOnly(2026, 12, 6), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Test]
    public async Task ListClassSessions_WhenBookingCantBeReached_ReturnsAnErrorWithoutAStackTrace()
    {
        // Arrange: the inner exception carries details that must not reach the AI assistant
        const string Detail = "connection refused by gateway.internal:80";
        var booking = new Mock<IBookingClient>();
        booking.Setup(client => client.GetClassSessionsAsync(It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<DateOnly?>(), It.IsAny<DateOnly?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new BookingUnavailableException("Booking can't be reached.", new HttpRequestException(Detail)));
        var tools = new ClassScheduleTools(booking.Object, NullLogger<ClassScheduleTools>.Instance);

        // Act
        CallToolResult result = await tools.ListClassSessions(centerId: null, classTypeId: null, from: null, to: null, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(result.IsError, Is.True);
        Assert.That(Text(result), Is.EqualTo("The class schedule can't be fetched right now. Try again later."));
        Assert.That(Text(result), Does.Not.Contain(Detail).And.Not.Contain(" at "));
    }

    private static string Text(CallToolResult result)
    {
        return result.Content.OfType<TextContentBlock>().Single().Text;
    }
}
