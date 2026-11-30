using BookingService.Domain;

namespace BookingService.Application;

/// <summary>What <see cref="JoinWaitlistCommandHandler"/> answered (#263).</summary>
/// <param name="Outcome">How far it got.</param>
/// <param name="Waitlist">The class session's answer, when <see cref="JoinWaitlistOutcome.Answered"/>.</param>
/// <param name="Position">The waitlist entry's place in <see cref="ClassSession.Waitlist"/>, 1 for the first; 0 unless the member joined.</param>
public sealed record JoinWaitlistResult(JoinWaitlistOutcome Outcome, WaitlistResult Waitlist, int Position);
