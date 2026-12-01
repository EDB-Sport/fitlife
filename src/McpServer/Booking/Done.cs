using System.Text.Json.Serialization;

namespace McpServer.Booking;

/// <summary>Booking's 204 to cancelling a reservation or leaving the waitlist (#705): it is done, and has no body.</summary>
/// <param name="ClassSessionId">The class session it was done on.</param>
public sealed record Done(Guid ClassSessionId)
{
    /// <summary>Always <see langword="true"/>: a rejection is a <see cref="BookingAnswer{T}"/> that isn't ok, never a <see cref="Done"/>.</summary>
    [JsonPropertyName("done")]
    public bool Completed { get; } = true;
}
