namespace MembershipService.Domain;

/// <summary>
/// Medlemstype: the kind of membership. The case offers exactly one [PB p. 3]; staff hold a free one of their own (#1140).
/// </summary>
public enum MembershipType
{
    /// <summary>The one membership FitLife offers.</summary>
    Standard = 0,

    /// <summary>Personalemedlemskab: the free membership a Træner or Admin holds while they have the role (#1140).</summary>
    Staff = 1,
}
