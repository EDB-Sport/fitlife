using MembershipService.Domain;
using Microsoft.Extensions.Options;

namespace MembershipService.Application;

/// <summary>The monthly fee, the first fee at Indmeldelse, and the payment provider that charges them.</summary>
/// <param name="payments">The payment provider, behind its anticorruption layer.</param>
/// <param name="settings">The monthly fee.</param>
public sealed class MembershipFee(IPaymentProvider payments, IOptions<MembershipFeeSettings> settings)
{
    /// <summary>Charges the monthly fee.</summary>
    /// <param name="memberId">The member who pays.</param>
    /// <param name="cancellationToken">Cancels the charge.</param>
    /// <returns>True when the provider accepted the charge.</returns>
    public Task<bool> ChargeAsync(Guid memberId, CancellationToken cancellationToken)
    {
        return payments.ChargeMembershipFeeAsync(memberId, settings.Value.MonthlyFeeDkk, cancellationToken);
    }

    /// <summary>Charges the first fee at Indmeldelse: pro rata for the days left of the joining month (#1294).</summary>
    /// <param name="memberId">The member who pays.</param>
    /// <param name="joiningDay">The day the member joins.</param>
    /// <param name="cancellationToken">Cancels the charge.</param>
    /// <returns>True when the provider accepted the charge.</returns>
    public Task<bool> ChargeFirstFeeAsync(Guid memberId, DateOnly joiningDay, CancellationToken cancellationToken)
    {
        return payments.ChargeMembershipFeeAsync(memberId, FirstFeeOn(joiningDay), cancellationToken);
    }

    /// <summary>The first fee for a member who joins on the day (#1294).</summary>
    /// <param name="joiningDay">The day the member joins.</param>
    /// <returns>The first fee in Danish kroner.</returns>
    public decimal FirstFeeOn(DateOnly joiningDay)
    {
        return Membership.FirstFee(settings.Value.MonthlyFeeDkk, joiningDay);
    }

    /// <summary>Gets the monthly fee in Danish kroner.</summary>
    public decimal MonthlyFeeDkk => settings.Value.MonthlyFeeDkk;
}
