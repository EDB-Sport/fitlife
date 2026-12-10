using System.Reflection;
using System.Text;
using System.Text.Json;
using FitLife.Contracts.Testing;
using FitLife.Messaging.Events;

namespace FitLife.Messaging.Tests;

/// <summary>The C# PaymentDeadlinePassed and contracts/events/payment-deadline-passed.schema.json describe the same message (#863).</summary>
public sealed class PaymentDeadlinePassedContractTests
{
    [Test]
    public void Serialize_PaymentDeadlinePassed_ValidatesAgainstTheSchema()
    {
        // Act
        byte[] body = EventJson.Serialize(Example());

        // Assert
        Assert.That(EventSchemas.Validate(PaymentDeadlinePassed.RoutingKey, Encoding.UTF8.GetString(body)), Is.Empty);
    }

    [Test]
    public void Deserialize_TheSchemasExample_ReadsEveryField()
    {
        // Arrange
        byte[] body = Encoding.UTF8.GetBytes(EventSchemas.Example("payment-deadline-passed"));

        // Act
        PaymentDeadlinePassed read = EventJson.Deserialize<PaymentDeadlinePassed>(body);

        // Assert
        Assert.That(read, Is.EqualTo(Example()));
    }

    [Test]
    public void Deserialize_WithoutMemberId_Throws()
    {
        // Arrange
        byte[] body = Encoding.UTF8.GetBytes("""{"paymentMissingSince":"2026-12-01","passedAt":"2026-12-08T00:30:00+00:00"}""");

        // Act and assert
        Assert.Throws<JsonException>(() => EventJson.Deserialize<PaymentDeadlinePassed>(body));
    }

    [Test]
    public void RoutingKey_IsTheSchemasFileName()
    {
        // Act
        string key = PaymentDeadlinePassed.RoutingKey;

        // Assert
        Assert.That(key, Is.EqualTo("payment-deadline-passed"));
    }

    [Test]
    public void Description_NamesBookingAndNotificationAsConsumers()
    {
        // Act
        string? description = typeof(PaymentDeadlinePassed).GetCustomAttribute<System.ComponentModel.DescriptionAttribute>()?.Description;

        // Assert
        Assert.That(description, Does.Contain("consumed by Booking and Notification"));
    }

    // The same values as the record's Example, written out so the test doesn't read what it checks
    private static PaymentDeadlinePassed Example()
    {
        return new PaymentDeadlinePassed(
            "7d0f6c1a-2b3c-4d5e-8f90-a1b2c3d4e5f6",
            new DateOnly(2026, 12, 1),
            new DateTimeOffset(2026, 12, 8, 0, 30, 0, TimeSpan.Zero));
    }
}
