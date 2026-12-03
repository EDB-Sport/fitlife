namespace BookingService.Application;

/// <summary>What <see cref="GetOtherMembersQueryHandler"/> answered (#1145).</summary>
public enum GetOtherMembersOutcome
{
    /// <summary>The member has a reservation, so they see the others.</summary>
    Found,

    /// <summary>The member has no reservation on the class session, or the account is not a member.</summary>
    NoReservation,

    /// <summary>There is no such class session.</summary>
    ClassSessionNotFound,

    /// <summary>Membership gave no usable answer, so Booking can't tell who the member is.</summary>
    MembershipUnavailable,
}
