using MembershipService.Application;

namespace MembershipService.Api;

/// <summary>
/// What a lookup with the account's own token does about a staff role (#1140, #1162): a Træner or Admin joins with a free
/// Personalemedlemskab, and an account without either role any more has it ended.
/// </summary>
/// <param name="Join">Joins a Træner or Admin.</param>
/// <param name="EndStaffMembership">Ends the Personalemedlemskab of an account that no longer holds a staff role.</param>
public sealed record StaffRoleFollowers(JoinMembershipHandler Join, EndStaffMembershipHandler EndStaffMembership);
