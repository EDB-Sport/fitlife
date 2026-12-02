using static Team.Analyzers.Tests.ModelTypesInGlossaryVerifier;

namespace Team.Analyzers.Tests;

/// <summary>
/// TEAM008 on the namespaces the rule gained in #1085: <c>*.Domain</c> and <c>FitLife.Messaging.Events</c>,
/// with test assemblies and the types that are not domain words exempt.
/// </summary>
[TestFixture]
public sealed class ModelTypesInGlossaryAnalyzerDomainTests
{
    // --- *.Domain namespaces ---

    [Test]
    public Task PublicDomainTypeNotInGlossary_ReportsTeam008()
    {
        const string source = """
            namespace BookingService.Domain
            {
                public class {|TEAM008:Booking|} { }
            }
            """;
        return VerifyAsync(source);
    }

    [Test]
    public Task PublicDomainRecordEnumAndStructNotInGlossary_ReportTeam008()
    {
        const string source = """
            namespace MembershipService.Domain
            {
                public record {|TEAM008:Seat|}(int Number);
                public enum {|TEAM008:Status|} { Open }
                public struct {|TEAM008:Slot|} { }
            }
            """;
        return VerifyAsync(source);
    }

    [Test]
    public Task PublicDomainTypeInGlossary_ReportsNothing()
    {
        const string source = """
            namespace BookingService.Domain
            {
                public class ClassSession { }
                public class Reservation { }
            }
            """;
        return VerifyAsync(source);
    }

    [TestCase("PaymentResult")]
    [TestCase("ReservationOutcome")]
    [TestCase("PaymentException")]
    [TestCase("PaymentDeadlineCheck")]
    [TestCase("PaymentStart")]
    [TestCase("RoleChange")]
    public Task TypesThatAreNotDomainWordsInDomain_ReportNothing(string name)
    {
        string source = $$"""
            namespace MembershipService.Domain
            {
                public enum {{name}} { None }
            }
            """;
        return VerifyAsync(source);
    }

    [Test]
    public Task RepositoryInterfaceInDomain_ReportsNothing()
    {
        const string source = """
            namespace MembershipService.Domain
            {
                public interface IMemberRepository { }
            }
            """;
        return VerifyAsync(source);
    }

    [Test]
    public Task AbstractDomainEventBase_ReportsNothing()
    {
        const string source = """
            namespace BookingService.Domain
            {
                public abstract record DomainEvent(int Id);
            }
            """;
        return VerifyAsync(source);
    }

    [Test]
    public Task ConcreteEventOnTheDomainEventBase_ReportsTeam008()
    {
        const string source = """
            namespace BookingService.Domain
            {
                public abstract record DomainEvent(int Id);
                public sealed record {|TEAM008:SeatGiven|}(int Id) : DomainEvent(Id);
            }
            """;
        return VerifyAsync(source);
    }

    // --- FitLife.Messaging.Events ---

    [Test]
    public Task PublicEventNotInGlossary_ReportsTeam008()
    {
        const string source = """
            namespace FitLife.Messaging.Events
            {
                public sealed record {|TEAM008:SeatGiven|} { }
            }
            """;
        return VerifyAsync(source);
    }

    [Test]
    public Task PublicEventInGlossary_ReportsNothing()
    {
        const string source = """
            namespace FitLife.Messaging.Events
            {
                public sealed record ReservationMade { }
            }
            """;
        return VerifyAsync(source);
    }

    // --- test assemblies ---

    [TestCase("BookingService.Tests")]
    [TestCase("BookingService.IntegrationTests")]
    public Task PublicDomainTypeInATestAssembly_ReportsNothing(string assemblyName)
    {
        const string source = """
            namespace BookingService.Tests.Domain
            {
                public class ClassSessionTests { }
            }
            """;
        return VerifyInAssemblyAsync(assemblyName, source);
    }
}
