using System.Reflection;
using System.Text;
using System.Text.Json;
using FitLife.Contracts.Testing;
using FitLife.Messaging.Events;

namespace FitLife.Messaging.Tests;

/// <summary>The C# MembershipCancellationWithdrawn and contracts/events/membership-cancellation-withdrawn.schema.json describe the same message (#1289).</summary>
public sealed class MembershipCancellationWithdrawnContractTests
{
    [Test]
    public void Serialize_MembershipCancellationWithdrawn_ValidatesAgainstTheSchema()
    {
        // Act
        byte[] body = EventJson.Serialize(Example());

        // Assert
        Assert.That(EventSchemas.Validate(MembershipCancellationWithdrawn.RoutingKey, Encoding.UTF8.GetString(body)), Is.Empty);
    }

    [Test]
    public void Deserialize_TheSchemasExample_ReadsEveryField()
    {
        // Arrange
        byte[] body = Encoding.UTF8.GetBytes(EventSchemas.Example("membership-cancellation-withdrawn"));

        // Act
        MembershipCancellationWithdrawn read = EventJson.Deserialize<MembershipCancellationWithdrawn>(body);

        // Assert
        Assert.That(read, Is.EqualTo(Example()));
    }

    [Test]
    public void Deserialize_WithoutMemberId_Throws()
    {
        // Arrange
        byte[] body = Encoding.UTF8.GetBytes("""{"lastTrainingDay":"2027-01-31","withdrawnAt":"2027-01-12T09:30:00+00:00"}""");

        // Act and assert
        Assert.Throws<JsonException>(() => EventJson.Deserialize<MembershipCancellationWithdrawn>(body));
    }

    [Test]
    public void Deserialize_AMemberIdThatIsNull_Throws()
    {
        // Arrange
        byte[] body = Encoding.UTF8.GetBytes("""{"memberId":null,"lastTrainingDay":"2027-01-31","withdrawnAt":"2027-01-12T09:30:00+00:00"}""");

        // Act and assert
        Assert.Throws<JsonException>(() => EventJson.Deserialize<MembershipCancellationWithdrawn>(body));
    }

    [Test]
    public void RoutingKey_IsTheSchemasFileName()
    {
        // Act
        string key = MembershipCancellationWithdrawn.RoutingKey;

        // Assert
        Assert.That(key, Is.EqualTo("membership-cancellation-withdrawn"));
    }

    [Test]
    public void Description_NamesBookingAndNotificationAsConsumers()
    {
        // Act
        string? description = typeof(MembershipCancellationWithdrawn).GetCustomAttribute<System.ComponentModel.DescriptionAttribute>()?.Description;

        // Assert
        Assert.That(description, Does.Contain("consumed by Booking and Notification"));
    }

    // The same values as the record's Example, written out so the test doesn't read what it checks
    private static MembershipCancellationWithdrawn Example()
    {
        return new MembershipCancellationWithdrawn(
        "6741f0c2a9e1b3d4c5f6071a",
        new DateOnly(2027, 1, 31),
        new DateTimeOffset(2027, 1, 12, 9, 30, 0, TimeSpan.Zero));
    }
}
