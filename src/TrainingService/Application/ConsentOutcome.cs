namespace TrainingService.Application;

/// <summary>How a member's request about their Samtykke ended (#1112).</summary>
public enum ConsentOutcome
{
    /// <summary>Done.</summary>
    Done,

    /// <summary>The member has no given Samtykke to that trainer.</summary>
    ConsentNotGiven,

    /// <summary>The account is not a member.</summary>
    NotAMember,

    /// <summary>Membership gave no usable answer, so Training can't tell who the member is.</summary>
    MembershipUnavailable,
}
