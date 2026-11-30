namespace MembershipService.Domain;

/// <summary>Opkrævning: the charge of one month's fee for a membership (UC18, #753).</summary>
/// <param name="Month">The first day of the month that was charged.</param>
public sealed record MembershipCharge(DateOnly Month);
