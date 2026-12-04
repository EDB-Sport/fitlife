using MembershipService.Domain;

namespace MembershipService.Application;

/// <summary>What happened when an account tried to join.</summary>
public sealed class JoinResult
{
    private JoinResult(Member? member, Membership? membership, bool endedMembershipOwesFee = false)
    {
        Member = member;
        Membership = membership;
        EndedMembershipOwesFee = endedMembershipOwesFee;
    }

    /// <summary>The new member, or null when the account was already a member.</summary>
    public Member? Member { get; }

    /// <summary>The new membership, or null when the account was already a member.</summary>
    public Membership? Membership { get; }

    /// <summary>Whether the rejoin was refused because the ended membership still owes a fee (#1309).</summary>
    public bool EndedMembershipOwesFee { get; }

    /// <summary>Whether the account became a member.</summary>
    public bool Joined => Member is not null;

    /// <summary>The account became a member.</summary>
    /// <param name="member">The new member.</param>
    /// <param name="membership">The new membership.</param>
    /// <returns>The result.</returns>
    public static JoinResult Success(Member member, Membership membership)
    {
        return new JoinResult(member, membership);
    }

    /// <summary>The account was already a member.</summary>
    /// <returns>The result.</returns>
    public static JoinResult AlreadyAMember()
    {
        return new JoinResult(member: null, membership: null);
    }

    /// <summary>The member's membership is Afsluttet and still owes a fee, so they pay it before joining again (#1309).</summary>
    /// <returns>The result.</returns>
    public static JoinResult OwesFeeOnEndedMembership()
    {
        return new JoinResult(member: null, membership: null, endedMembershipOwesFee: true);
    }
}
