namespace MemberPortal.Browser.Tests.Support;

/// <summary>The class session a browser flow scheduled for itself (#937).</summary>
/// <param name="Id">Its id, which the flow books.</param>
/// <param name="CenterName">The centre's name, as Booking shows it.</param>
/// <param name="ClassTypeName">The class type's name, as Booking shows it.</param>
/// <param name="InstructorName">Who teaches it; unique per run, so the flow finds its own row in the class schedule.</param>
/// <param name="StartsAt">When it starts.</param>
public sealed record SeededClassSession(Guid Id, string CenterName, string ClassTypeName, string InstructorName, DateTimeOffset StartsAt);
