namespace NotificationService.Clients;

/// <summary>Which answer <see cref="IMembershipClient.FindMemberAsync"/> gave.</summary>
public enum MembershipLookupOutcome
{
    /// <summary>The account is a member; the member id is known.</summary>
    Found,

    /// <summary>The account is not a member.</summary>
    NotAMember,

    /// <summary>Membership gave no usable answer, so Notification can't tell.</summary>
    Unavailable,
}
