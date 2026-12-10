namespace TrainingService.Application;

/// <summary>A list of the member's own, or why there is none: empty for an account that is not a member.</summary>
/// <typeparam name="T">What is listed.</typeparam>
/// <param name="IsMembershipUnavailable">Membership gave no usable answer; the list is empty.</param>
/// <param name="Items">The member's items.</param>
public sealed record MemberList<T>(bool IsMembershipUnavailable, IReadOnlyList<T> Items);
