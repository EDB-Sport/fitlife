using BookingService.Domain;

namespace BookingService.Tests.Domain;

/// <summary>Kapacitet: how many members can have a reservation, from 1 to the maximum (#1206).</summary>
public sealed class CapacityTests
{
    [Test]
    public void Capacity_WithTheMaximum_IsCreated()
    {
        // Act
        var capacity = new Capacity(200);

        // Assert
        Assert.That(capacity.Value, Is.EqualTo(200));
    }

    [Test]
    public void Capacity_OneOverTheMaximum_IsRejected()
    {
        // Act
        Action create = () => _ = new Capacity(201);

        // Assert
        Assert.That(create, Throws.InstanceOf<ArgumentOutOfRangeException>());
    }
}
