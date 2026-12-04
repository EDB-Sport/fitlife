namespace MemberPortal.Web.Clients.Membership;

/// <summary>Membership's <c>GET members/first-fee</c> (#1294): what joining costs today.</summary>
/// <param name="FirstFeeDkk">The first fee for a member who joins today, pro rata for the days left of the month, in Danish kroner.</param>
/// <param name="MonthlyFeeDkk">The full monthly fee charged on the 1st of each month after it, in Danish kroner.</param>
public sealed record FirstFeeResponse(decimal FirstFeeDkk, decimal MonthlyFeeDkk);
