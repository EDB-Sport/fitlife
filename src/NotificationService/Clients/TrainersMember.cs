namespace NotificationService.Clients;

/// <summary>One member of a personlig træner, from Training's PT-forløb (#1118).</summary>
/// <param name="MemberId">The member.</param>
/// <param name="Active">Whether their PT-forløb is active; otherwise a former member (#1115).</param>
public sealed record TrainersMember(Guid MemberId, bool Active);
