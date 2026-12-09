namespace MemberPortal.Web.Clients.Training;

/// <summary>The member's helbredsdata on a træningspas, as the Træner writes them (#1113). Training stores them only with the member's Samtykke.</summary>
/// <param name="Pulse">The pulse in beats per minute, or null.</param>
/// <param name="Weight">The weight in kilograms, or null.</param>
public sealed record HealthData(int? Pulse, decimal? Weight);
