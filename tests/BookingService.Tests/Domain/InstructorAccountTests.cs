using BookingService.Domain;

namespace BookingService.Tests.Domain;

/// <summary>The Træner's account on an instructor, and who may change a class session (#1143).</summary>
public sealed class InstructorAccountTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void Instructor_WithABlankAccountId_IsRejected()
    {
        // Act
        Action create = () => _ = new Instructor("Mette", " ");

        // Assert
        Assert.That(create, Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void Instructor_WithAnAccountId_KeepsIt()
    {
        // Act
        var instructor = new Instructor("Mette", "mettes-account");

        // Assert
        Assert.That(instructor.AccountId, Is.EqualTo("mettes-account"));
    }

    [TestCase("mettes-account", "mettes-account", false, true)]
    [TestCase("mettes-account", "jonas-account", false, false)]
    [TestCase("mettes-account", "jonas-account", true, true)] // an Admin
    [TestCase(null, "jonas-account", false, true)] // nobody's: any Træner, as before #1143
    public void MayBeChangedBy_TheInstructor_AnAdmin_OrAnyoneWhenItIsNobodys(string? instructorAccountId, string askingAccountId, bool isAdmin, bool expected)
    {
        // Arrange
        ClassSession classSession = LedBy(instructorAccountId);

        // Act
        bool mayChange = classSession.MayBeChangedBy(new StaffAccount(askingAccountId, isAdmin));

        // Assert
        Assert.That(mayChange, Is.EqualTo(expected));
    }

    [TestCase(-60, 60, false)] // ends as it starts: back to back
    [TestCase(60, 60, false)] // starts as it ends: back to back
    [TestCase(-59, 60, true)]
    [TestCase(59, 60, true)]
    [TestCase(15, 30, true)] // inside it
    [TestCase(-30, 120, true)] // around it
    public void Overlaps_OnlyWhenSomeTimeIsShared(int minutesAfterStart, int durationMinutes, bool expected)
    {
        // Act
        bool overlaps = LedBy("mettes-account").Overlaps(Start.AddMinutes(minutesAfterStart), TimeSpan.FromMinutes(durationMinutes));

        // Assert
        Assert.That(overlaps, Is.EqualTo(expected));
    }

    private static ClassSession LedBy(string? accountId)
    {
        var details = new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette", accountId), TimeSpan.FromMinutes(60));
        return new ClassSession(Guid.NewGuid(), new Capacity(2), Start, details);
    }
}
