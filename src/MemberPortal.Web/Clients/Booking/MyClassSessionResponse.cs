namespace MemberPortal.Web.Clients.Booking;

/// <summary>One class session a Træner leads, and who is on it: <c>GET class-sessions/mine</c> (#1143).</summary>
/// <param name="ClassSession">The class session.</param>
/// <param name="Participants">Its reservations and its waitlist.</param>
public sealed record MyClassSessionResponse(ClassSessionResponse ClassSession, ParticipantsResponse Participants);
