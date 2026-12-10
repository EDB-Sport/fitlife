using System.Text.Json;
using McpServer.Booking;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace McpServer.IntegrationTests;

/// <summary>The tool list_class_sessions, called through a real MCP client over HTTP (#214).</summary>
public sealed class ListClassSessionsToolTests
{
    private static readonly Guid CenterId = Guid.Parse("6f1f6d0e-0b0e-4a6e-9a43-3c6a0d6f0001");

    [Test]
    public async Task CallTool_WhenBookingAnswers_ReturnsTheFieldsOfBookingsContract()
    {
        // Arrange
        var session = new ClassSession(
            Guid.Parse("6f1f6d0e-0b0e-4a6e-9a43-3c6a0d6f0010"),
            CenterId,
            "Aarhus",
            Guid.Parse("6f1f6d0e-0b0e-4a6e-9a43-3c6a0d6f0020"),
            "Spinning",
            "Louise",
            new DateTimeOffset(2026, 12, 1, 17, 0, 0, TimeSpan.FromHours(1)),
            DurationMinutes: 45,
            Capacity: 20,
            FreeSeats: 3,
            IsCancelled: false);
        using var factory = new McpFactory(new StubBookingClient((_, _, _, _) => [session]));
        using HttpClient http = factory.CreateClient();
        await using HttpClientTransport transport = McpFactory.TransportFor(http);
        await using McpClient client = await McpClient.CreateAsync(transport).ConfigureAwait(false);

        // Act
        CallToolResult result = await client.CallToolAsync("list_class_sessions", new Dictionary<string, object?>(StringComparer.Ordinal) { ["centerId"] = CenterId }).ConfigureAwait(false);

        // Assert
        Assert.That(result.IsError, Is.Not.True);
        using var body = JsonDocument.Parse(result.Content.OfType<TextContentBlock>().Single().Text);
        JsonElement listed = body.RootElement.EnumerateArray().Single();
        Assert.That(listed.EnumerateObject().Select(property => property.Name), Is.EquivalentTo(FieldsOfBookingsContract()));
        Assert.That(listed.GetProperty("id").GetGuid(), Is.EqualTo(session.Id));
        Assert.That(listed.GetProperty("freeSeats").GetInt32(), Is.EqualTo(3));
    }

    [Test]
    public async Task CallTool_WithFromAndTo_PassesThemToBooking()
    {
        // Arrange (#1205): the tool passes the window on unchanged, as it passes the filters
        DateOnly? askedFrom = null;
        DateOnly? askedTo = null;
        using var factory = new McpFactory(new StubBookingClient((_, _, from, to) =>
        {
            askedFrom = from;
            askedTo = to;
            return [];
        }));
        using HttpClient http = factory.CreateClient();
        await using HttpClientTransport transport = McpFactory.TransportFor(http);
        await using McpClient client = await McpClient.CreateAsync(transport).ConfigureAwait(false);

        // Act
        CallToolResult result = await client.CallToolAsync(
            "list_class_sessions",
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["from"] = "2026-12-04", ["to"] = "2026-12-06" }).ConfigureAwait(false);

        // Assert
        Assert.That(result.IsError, Is.Not.True);
        Assert.That((askedFrom, askedTo), Is.EqualTo(((DateOnly?)new DateOnly(2026, 12, 4), (DateOnly?)new DateOnly(2026, 12, 6))));
    }

    [Test]
    public async Task CallTool_WhenBookingCantBeReached_IsAToolErrorWithOneSentence()
    {
        // Arrange
        using var factory = new McpFactory(new StubBookingClient((_, _, _, _) => throw new BookingUnavailableException("Booking can't be reached.", new HttpRequestException("connection refused by gateway.internal:80"))));
        using HttpClient http = factory.CreateClient();
        await using HttpClientTransport transport = McpFactory.TransportFor(http);
        await using McpClient client = await McpClient.CreateAsync(transport).ConfigureAwait(false);

        // Act
        CallToolResult result = await client.CallToolAsync("list_class_sessions").ConfigureAwait(false);

        // Assert
        Assert.That(result.IsError, Is.True);
        Assert.That(result.Content.OfType<TextContentBlock>().Single().Text, Is.EqualTo("The class schedule can't be fetched right now. Try again later."));
    }

    /// <summary>The property names of <c>ClassSessionResponse</c> in Booking's committed contract.</summary>
    private static IEnumerable<string> FieldsOfBookingsContract()
    {
        string path = Path.Combine(RepoRoot(), "contracts", "openapi", "bookingservice.json");
        using var contract = JsonDocument.Parse(File.ReadAllText(path));
        return [.. contract.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("ClassSessionResponse").GetProperty("properties").EnumerateObject().Select(property => property.Name)];
    }

    private static string RepoRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "FitLife.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("No FitLife.slnx above " + AppContext.BaseDirectory);
    }

    private sealed class StubBookingClient(Func<Guid?, Guid?, DateOnly?, DateOnly?, IReadOnlyList<ClassSession>> answer) : IBookingClient
    {
        public Task<IReadOnlyList<ClassSession>> GetClassSessionsAsync(Guid? centerId, Guid? classTypeId, DateOnly? from, DateOnly? until, CancellationToken cancellationToken)
        {
            return Task.FromResult(answer(centerId, classTypeId, from, until));
        }

        public Task<ClassSession?> GetClassSessionAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Only the class schedule is under test.");
        }

        public Task<BookingAnswer<MyReservations>> GetMyReservationsAsync(string? authorization, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Only the class schedule is under test.");
        }

        public Task<BookingAnswer<Reservation>> ReserveSeatAsync(Guid classSessionId, string? authorization, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Only the class schedule is under test.");
        }

        public Task<BookingAnswer<Done>> CancelReservationAsync(Guid classSessionId, string? authorization, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Only the class schedule is under test.");
        }

        public Task<BookingAnswer<WaitlistEntry>> JoinWaitlistAsync(Guid classSessionId, string? authorization, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Only the class schedule is under test.");
        }

        public Task<BookingAnswer<Done>> LeaveWaitlistAsync(Guid classSessionId, string? authorization, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Only the class schedule is under test.");
        }
    }
}
