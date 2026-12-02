using System.Text.Json.Serialization;

namespace BookingService.Api;

/// <summary>The body of <c>PUT /class-sessions/{id}/capacity</c> (#1029).</summary>
/// <param name="Capacity">How many members can have a reservation from now on; at least 1 and at least the reservations.</param>
public sealed record ChangeCapacityRequest([property: JsonRequired] int Capacity);
