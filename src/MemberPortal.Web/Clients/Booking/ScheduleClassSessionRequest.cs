namespace MemberPortal.Web.Clients.Booking;

/// <summary>
/// The body of <c>POST class-sessions</c> (#238): Booking's <c>ScheduleClassSessionRequest</c> (contracts/openapi/bookingservice.json).
/// The portal's own record: it references no code from Booking (FITLIFE001).
/// </summary>
/// <param name="CenterId">The centre it takes place in.</param>
/// <param name="ClassTypeId">The kind of class it is a run of.</param>
/// <param name="InstructorName">Who teaches it.</param>
/// <param name="StartsAt">When it starts; after now.</param>
/// <param name="DurationMinutes">How long it lasts, in minutes; 1 or more.</param>
/// <param name="Capacity">How many members can have a reservation; 1 or more.</param>
/// <param name="InstructorAccountId">The account an Admin chose to lead it, or <see langword="null"/>. Booking writes a Træner\'s own (#1143).</param>
public sealed record ScheduleClassSessionRequest(
    Guid CenterId,
    Guid ClassTypeId,
    string InstructorName,
    DateTimeOffset StartsAt,
    int DurationMinutes,
    int Capacity,
    string? InstructorAccountId = null);
