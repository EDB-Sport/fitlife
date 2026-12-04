namespace MembershipService.Api;

/// <summary>What joining costs today (#1294): the first fee at Indmeldelse, and the monthly fee after it.</summary>
/// <param name="FirstFeeDkk">The first fee for a member who joins today, pro rata for the days left of the month, in Danish kroner.</param>
/// <param name="MonthlyFeeDkk">The full monthly fee charged on the 1st of each month after it (Opkrævning), in Danish kroner.</param>
public sealed record FirstFeeResponse(decimal FirstFeeDkk, decimal MonthlyFeeDkk);
