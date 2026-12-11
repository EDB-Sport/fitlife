using MembershipService.Application;

namespace MembershipService.Tests;

/// <summary>A membership starts on the Danish date (#1295).</summary>
public sealed partial class JoinMembershipHandlerTests
{
    [Test]
    public async Task Join_AfterDanishMidnight_StartsTheMembershipOnTheDanishDate()
    {
        // Arrange: 23:30 UTC on 30 Nov is 00:30 on 1 Dec in Denmark (#1295)
        _clock.SetUtcNow(new DateTimeOffset(2026, 11, 30, 23, 30, 0, TimeSpan.Zero));
        JoinMembershipHandler handler = Handler();

        // Act
        JoinResult result = await handler.HandleAsync(new JoinMembershipCommand("account-1"), CancellationToken.None);

        // Assert
        Assert.That(result.Membership?.StartDate, Is.EqualTo(new DateOnly(2026, 12, 1)));
    }

    [Test]
    public async Task Join_AsStaffAfterDanishMidnight_StartsThePersonalemedlemskabOnTheDanishDate()
    {
        // Arrange: 23:30 UTC on 30 Nov is 00:30 on 1 Dec in Denmark (#1295)
        _clock.SetUtcNow(new DateTimeOffset(2026, 11, 30, 23, 30, 0, TimeSpan.Zero));
        JoinMembershipHandler handler = Handler();

        // Act
        JoinResult result = await handler.HandleAsync(new JoinMembershipCommand("staff-1", IsStaff: true), CancellationToken.None);

        // Assert
        Assert.That(result.Membership?.StartDate, Is.EqualTo(new DateOnly(2026, 12, 1)));
    }
}
