namespace BookingService.Domain;

/// <summary>
/// Personal training (Personlig træningstid, #1144): a class session of one fixed class type that always lasts 30 minutes, has one
/// seat and no waitlist. Everything else is as for any class session.
/// </summary>
public static class PersonalTraining
{
    /// <summary>The class type's id. Fixed, so the rules know it without reading the reference data.</summary>
    public static readonly Guid ClassTypeId = new("7a2b3c4d-0000-4000-8000-000000000004");

    private const int Minutes = 30;
    private const int Seats = 1;

    /// <summary>Whether a duration and a capacity are those of personal training.</summary>
    /// <param name="durationMinutes">How long the class session lasts.</param>
    /// <param name="capacity">How many seats it has.</param>
    /// <returns><see langword="true"/> for 30 minutes and one seat.</returns>
    public static bool HasItsShape(int durationMinutes, int capacity)
    {
        return durationMinutes == Minutes && capacity == Seats;
    }
}
