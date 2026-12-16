using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;

namespace Team.Analyzers.Tests;

/// <summary>
/// TEAM013: type names follow their kind (METHODOLOGY 11.2 rule 6, #661). A <c>*Query</c> is <c>Get&lt;Noun&gt;Query</c>, a
/// <c>*Command</c> starts with an imperative verb, and an event (an <c>IIntegrationEvent</c> or a <c>DomainEvent</c>) is in the
/// past tense.
/// </summary>
[TestFixture]
public sealed class TypeNamesFollowKindAnalyzerTests
{
    // How the repo marks an event: FitLife.Messaging's interface and Booking's domain event base record
    private const string EventMarkers = """
        namespace FitLife.Messaging
        {
            public interface IIntegrationEvent { }
        }

        namespace BookingService.Domain
        {
            public abstract record DomainEvent(System.Guid ClassSessionId);
        }
        """;

    private static Task VerifyAsync(string source, params DiagnosticResult[] expected)
    {
        return AnalyzerVerifier.VerifyAsync<TypeNamesFollowKindAnalyzer>(source, analyzerConfigFile: null, TestBehaviors.None, expected);
    }

    // --- raises TEAM013 ---

    [Test]
    public Task QueryNamedList_ReportsTeam013()
    {
        const string source = """
            namespace IdentityService.Application;

            public sealed record {|TEAM013:ListAccountsQuery|}(int Page);
            """;
        return VerifyAsync(source);
    }

    [Test]
    public Task QueryWithoutTheGetPrefix_ReportsTeam013()
    {
        const string source = """
            namespace BookingService.Application;

            public sealed class {|TEAM013:ClassSessionsQuery|}
            {
            }
            """;
        return VerifyAsync(source);
    }

    [Test]
    public Task QueryWithGetButNoNoun_ReportsTeam013()
    {
        const string source = """
            namespace BookingService.Application;

            public sealed record {|TEAM013:GetQuery|};
            """;
        return VerifyAsync(source);
    }

    [Test]
    public Task QueryWhoseGetIsPartOfAnotherWord_ReportsTeam013()
    {
        const string source = """
            namespace MembershipService.Application;

            public sealed record {|TEAM013:GetawayQuery|};
            """;
        return VerifyAsync(source);
    }

    [TestCase("MembershipCancellationCommand")]
    [TestCase("SeatReservationCommand")]
    [TestCase("ReservedSeatCommand")]
    [TestCase("CancellingReservationCommand")]
    public Task CommandWithoutAnImperativeVerb_ReportsTeam013(string name)
    {
        string source = $$"""
            namespace BookingService.Application;

            public sealed record {|TEAM013:{{name}}|}(System.Guid ClassSessionId);
            """;
        return VerifyAsync(source);
    }

    [TestCase("ReserveSeat")]
    [TestCase("MembershipCancellation")]
    [TestCase("PaymentFails")]
    public Task IntegrationEventNotInThePastTense_ReportsTeam013(string name)
    {
        string source = $$"""
            {{EventMarkers}}

            namespace FitLife.Messaging.Events
            {
                public sealed record {|TEAM013:{{name}}|}(string MemberId) : FitLife.Messaging.IIntegrationEvent;
            }
            """;
        return VerifyAsync(source);
    }

    [Test]
    public Task DomainEventNotInThePastTense_ReportsTeam013()
    {
        const string source = $$"""
            {{EventMarkers}}

            namespace BookingService.Domain
            {
                public sealed record {|TEAM013:SeatReservation|}(System.Guid ClassSessionId, System.Guid MemberId) : DomainEvent(ClassSessionId);
            }
            """;
        return VerifyAsync(source);
    }

    [Test]
    public Task EventWithAnUnlistedIrregularPastForm_SaysWhereToAddIt()
    {
        // "Reset" is past tense, but no list knows every irregular verb: the message must show the way out
        const string source = $$"""
            {{EventMarkers}}

            namespace FitLife.Messaging.Events
            {
                public sealed record {|#0:PasswordReset|}(string MemberId) : FitLife.Messaging.IIntegrationEvent;
            }
            """;
        return VerifyAsync(
            source,
            new DiagnosticResult("TEAM013", DiagnosticSeverity.Error)
                .WithLocation(0)
                .WithMessage(
                    "Found the event 'PasswordReset', whose last word 'Reset' neither ends in 'ed' nor is one of TEAM013's irregular past forms. "
                    + "Do name it <Noun><PastTenseVerb>, for example ReservationMade, or add an irregular past form to IrregularPastForms in "
                    + "tools/Analyzers/Team.Analyzers/TypeNamesFollowKindAnalyzer.cs (METHODOLOGY 11.2 rule 6)."));
    }

    [Test]
    public Task EventDerivedFromAnotherEvent_ReportsTeam013()
    {
        const string source = $$"""
            {{EventMarkers}}

            namespace BookingService.Domain
            {
                public abstract record ReservationEvent(System.Guid ClassSessionId) : DomainEvent(ClassSessionId);

                public sealed record {|TEAM013:LateCancellation|}(System.Guid ClassSessionId) : ReservationEvent(ClassSessionId);
            }
            """;
        return VerifyAsync(source);
    }

    // --- does not raise TEAM013 ---

    [TestCase("GetClassSessionsQuery")]
    [TestCase("GetAccountsQuery")]
    public Task QueryNamedGetNounQuery_IsAllowed(string name)
    {
        string source = $$"""
            namespace BookingService.Application;

            public sealed record {{name}}(int Page);
            """;
        return VerifyAsync(source);
    }

    // Every command on develop when TEAM013 was built (#661), LeaveWaitlistCommand (#264), ResetPasswordCommand (#1097) and WithdrawCancellationCommand (#1289)
    [TestCase("CancelClassSessionCommand")]
    [TestCase("CancelMembershipCommand")]
    [TestCase("CancelReservationCommand")]
    [TestCase("ChangeClassSessionStartCommand")]
    [TestCase("CreateAccountCommand")]
    [TestCase("EndPauseCommand")]
    [TestCase("GiveRoleCommand")]
    [TestCase("JoinMembershipCommand")]
    [TestCase("LeaveWaitlistCommand")]
    [TestCase("LogInCommand")]
    [TestCase("PauseMembershipCommand")]
    [TestCase("PayMembershipCommand")]
    [TestCase("ReserveSeatCommand")]
    [TestCase("ResetPasswordCommand")]
    [TestCase("ScheduleClassSessionCommand")]
    [TestCase("TakeRoleCommand")]
    [TestCase("WithdrawCancellationCommand")]
    public Task CommandStartingWithAnImperativeVerb_IsAllowed(string name)
    {
        string source = $$"""
            namespace BookingService.Application;

            public sealed record {{name}}(System.Guid Id);
            """;
        return VerifyAsync(source);
    }

    // Every event on develop when TEAM013 was built (#661), and the irregular past forms of the commands' verbs
    [TestCase("ClassSessionCancelled")]
    [TestCase("ClassSessionChanged")]
    [TestCase("MembershipCancelled")]
    [TestCase("MembershipPaused")]
    [TestCase("PaymentFailed")]
    [TestCase("ReservationCancelled")]
    [TestCase("ReservationMade")]
    [TestCase("MembershipPaid")]
    [TestCase("RoleGiven")]
    [TestCase("RoleTaken")]
    [TestCase("MembershipCancellationWithdrawn")]
    public Task IntegrationEventInThePastTense_IsAllowed(string name)
    {
        string source = $$"""
            {{EventMarkers}}

            namespace FitLife.Messaging.Events
            {
                public sealed record {{name}}(string MemberId) : FitLife.Messaging.IIntegrationEvent;
            }
            """;
        return VerifyAsync(source);
    }

    [TestCase("ReservationMade")]
    [TestCase("WaitlistEntryExpired")]
    public Task DomainEventInThePastTense_IsAllowed(string name)
    {
        string source = $$"""
            {{EventMarkers}}

            namespace BookingService.Domain
            {
                public sealed record {{name}}(System.Guid ClassSessionId) : DomainEvent(ClassSessionId);
            }
            """;
        return VerifyAsync(source);
    }

    [Test]
    public Task TheEventMarkersThemselves_AreAllowed()
    {
        // An interface and an abstract base type mark events; they aren't events themselves
        return VerifyAsync(EventMarkers);
    }

    [Test]
    public Task TypesThatAreNoCommandQueryOrEvent_AreAllowed()
    {
        const string source = """
            namespace BookingService.Application
            {
                public sealed record MembershipCommandResult(bool IsMember);

                public sealed class QueryBuilder
                {
                }

                public sealed record ReservationRequest(System.Guid ClassSessionId);

                public interface ICommand
                {
                }

                public sealed record Command;

                public sealed record Query;
            }
            """;
        return VerifyAsync(source);
    }
}
