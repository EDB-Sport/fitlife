using System.Globalization;
using System.Security.Claims;

namespace MembershipService.Api;

/// <summary>
/// When the token was written: its <c>iat</c> claim, whole seconds since 1970, which Identity writes in every token (#1335).
/// A token written before the Personalemedlemskab started doesn't end it (<see cref="Domain.Membership.EndStaffMembership"/>).
/// </summary>
internal static class TokenIssuedAt
{
    private const string IssuedAtClaim = "iat";

    // DateTimeOffset.MaxValue in seconds since 1970: a larger iat is no time
    private static readonly long LatestSecond = DateTimeOffset.MaxValue.ToUnixTimeSeconds();

    /// <summary>Reads the token's <c>iat</c>.</summary>
    /// <param name="user">The signed-in user.</param>
    /// <returns>When the token was written; null when it has no <c>iat</c>, or one that isn't a second since 1970.</returns>
    internal static DateTimeOffset? Read(ClaimsPrincipal user)
    {
        string? iat = user.FindFirstValue(IssuedAtClaim);
        if (!long.TryParse(iat, NumberStyles.None, CultureInfo.InvariantCulture, out long seconds) || seconds > LatestSecond)
        {
            return null;
        }

        return DateTimeOffset.FromUnixTimeSeconds(seconds);
    }
}
