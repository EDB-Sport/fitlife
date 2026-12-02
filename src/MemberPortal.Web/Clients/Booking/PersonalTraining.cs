namespace MemberPortal.Web.Clients.Booking;

/// <summary>
/// What the portal knows about personal training (#1144): a class session of Booking's fixed class type, 30 minutes with one seat.
/// Booking decides and rejects anything else; this is only what the portal sends. The portal's own copy: it references no code
/// from Booking (FITLIFE001).
/// </summary>
public static class PersonalTraining
{
    /// <summary>How long one time lasts, in minutes.</summary>
    public const int DurationMinutes = 30;

    /// <summary>How many members one time is for.</summary>
    public const int Capacity = 1;

    /// <summary>Booking's class type "Personlig træning".</summary>
    public static readonly Guid ClassTypeId = new("7a2b3c4d-0000-4000-8000-000000000004");
}
