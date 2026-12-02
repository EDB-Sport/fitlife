using System.Text;
using System.Text.Json;
using FitLife.Contracts.Testing;
using FitLife.Messaging.Events;

namespace FitLife.Messaging.Tests;

/// <summary>The C# ClassSessionChanged and contracts/events/class-session-changed.schema.json describe the same message (#231).</summary>
public sealed class ClassSessionChangedContractTests
{
    [Test]
    public void Serialize_ClassSessionChanged_ValidatesAgainstTheSchema()
    {
        // Act
        byte[] body = EventJson.Serialize(Example());

        // Assert
        Assert.That(EventSchemas.Validate(ClassSessionChanged.RoutingKey, Encoding.UTF8.GetString(body)), Is.Empty);
    }

    [Test]
    public void Deserialize_TheSchemasExample_ReadsEveryField()
    {
        // Arrange
        byte[] body = Encoding.UTF8.GetBytes(EventSchemas.Example("class-session-changed"));

        // Act
        ClassSessionChanged read = EventJson.Deserialize<ClassSessionChanged>(body);

        // Assert
        ClassSessionChanged expected = Example();
        Assert.Multiple(() =>
        {
            Assert.That(read.ClassSessionId, Is.EqualTo(expected.ClassSessionId));
            Assert.That(read.MemberIds, Is.EqualTo(expected.MemberIds));
            Assert.That(read.PreviousStartTime, Is.EqualTo(expected.PreviousStartTime));
            Assert.That(read.StartTime, Is.EqualTo(expected.StartTime));
        });
    }

    [Test]
    public void Serialize_WithWaitlistedMembers_ValidatesAgainstTheSchemaAndReadsThemBack()
    {
        // Arrange (#1025)
        string[] waitlisted = ["6741f0c2a9e1b3d4c5f6071b"];
        ClassSessionChanged withWaitlist = Example() with { WaitlistedMemberIds = waitlisted };

        // Act
        byte[] body = EventJson.Serialize(withWaitlist);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(EventSchemas.Validate(ClassSessionChanged.RoutingKey, Encoding.UTF8.GetString(body)), Is.Empty);
            Assert.That(EventJson.Deserialize<ClassSessionChanged>(body).WaitlistedMemberIds, Is.EqualTo(waitlisted));
        });
    }

    [Test]
    public void Deserialize_AMessageFromBeforeTheWaitlistedMembers_ReadsNone()
    {
        // Arrange (#1025): an older Booking sends no waitlistedMemberIds; the change is additive
        byte[] body = Encoding.UTF8.GetBytes("""{"classSessionId":"6741f0c2a9e1b3d4c5f60719","memberIds":["6741f0c2a9e1b3d4c5f6071a"],"previousStartTime":"2026-12-01T17:00:00+00:00","startTime":"2026-12-01T18:00:00+00:00"}""");

        // Act
        ClassSessionChanged read = EventJson.Deserialize<ClassSessionChanged>(body);

        // Assert
        Assert.That(read.WaitlistedMemberIds ?? [], Is.Empty);
    }

    [Test]
    public void Deserialize_WithoutClassSessionId_Throws()
    {
        // Arrange
        byte[] body = Encoding.UTF8.GetBytes("""{"memberIds":["6741f0c2a9e1b3d4c5f6071a"],"previousStartTime":"2026-12-01T17:00:00+00:00","startTime":"2026-12-01T18:00:00+00:00"}""");

        // Act and assert
        Assert.Throws<JsonException>(() => EventJson.Deserialize<ClassSessionChanged>(body));
    }

    [Test]
    public void Deserialize_AClassSessionIdThatIsNull_Throws()
    {
        // Arrange
        byte[] body = Encoding.UTF8.GetBytes("""{"classSessionId":null,"memberIds":["6741f0c2a9e1b3d4c5f6071a"],"previousStartTime":"2026-12-01T17:00:00+00:00","startTime":"2026-12-01T18:00:00+00:00"}""");

        // Act and assert
        Assert.Throws<JsonException>(() => EventJson.Deserialize<ClassSessionChanged>(body));
    }

    [Test]
    public void RoutingKey_IsTheSchemasFileName()
    {
        // Act
        string key = ClassSessionChanged.RoutingKey;

        // Assert
        Assert.That(key, Is.EqualTo("class-session-changed"));
    }

    // The same values as the record's Example, written out so the test doesn't read what it checks
    private static ClassSessionChanged Example()
    {
        return new ClassSessionChanged(
        "6741f0c2a9e1b3d4c5f60719",
        ["6741f0c2a9e1b3d4c5f6071a"],
        new DateTimeOffset(2026, 12, 1, 17, 0, 0, TimeSpan.Zero),
        new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero));
    }
}
