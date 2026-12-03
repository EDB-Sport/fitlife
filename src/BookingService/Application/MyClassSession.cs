namespace BookingService.Application;

/// <summary>One class session the asking Træner leads (#1143).</summary>
/// <param name="ClassSession">The class session as the class schedule shows it.</param>
/// <param name="Participants">Who is on it.</param>
public sealed record MyClassSession(ClassSessionSummary ClassSession, Participants Participants);
