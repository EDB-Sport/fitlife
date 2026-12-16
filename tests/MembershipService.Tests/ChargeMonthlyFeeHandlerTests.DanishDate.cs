using MembershipService.Domain;
using Moq;

namespace MembershipService.Tests;

/// <summary>The monthly charge runs on the Danish date (#1295).</summary>
public sealed partial class ChargeMonthlyFeeHandlerTests
{
    [Test]
    public async Task ChargeMonthlyFee_AtDanishMidnightOnTheFirstInSummerTime_ChargesThatMonth()
    {
        // Arrange: 22:30 UTC on 31 Mar is 00:30 on 1 Apr in Denmark, in summer time (#1295)
        _clock.SetUtcNow(new DateTimeOffset(2027, 3, 31, 22, 30, 0, TimeSpan.Zero));
        Guid memberId = GivenAnActiveMembership();

        // Act
        await Handler().HandleAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        VerifyCharges(memberId, Times.Once());
        Assert.That(_memberships.Get(memberId).LastCharge, Is.EqualTo(new MembershipCharge(new DateOnly(2027, 4, 1))));
    }
}
