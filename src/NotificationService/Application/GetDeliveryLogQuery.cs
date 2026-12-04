namespace NotificationService.Application;

/// <summary>Asks for a member's Notifikationslog, as staff read it (#221, #1278).</summary>
/// <param name="MemberId">The member whose notifications are read.</param>
/// <param name="ReaderIsAdmin">Whether the reader has the role Admin; a Træner reads only the Booking notifications.</param>
public sealed record GetDeliveryLogQuery(string MemberId, bool ReaderIsAdmin);
