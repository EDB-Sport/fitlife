using System.Globalization;
using Bunit;
using MemberPortal.Web.Components.Shared;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The one place the portal writes a date and time as Danes read it, <c>dd-MM-yyyy HH:mm</c> (#729): the static
/// <see cref="DanishDateTimeFormat"/> and the <c>&lt;DanishDateTime /&gt;</c> component that renders it.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class DanishDateTimeTests : BunitContext
{
    [Test]
    public void Format_ADateTime_GivesDdMmYyyyHhMm()
    {
        // Arrange
        var value = new DateTime(2026, 12, 1, 9, 5, 0, DateTimeKind.Unspecified);

        // Act
        string text = DanishDateTimeFormat.Format(value);

        // Assert
        Assert.That(text, Is.EqualTo("01-12-2026 09:05"));
    }

    [Test]
    public void Format_ADateOnly_GivesDdMmYyyy()
    {
        // Arrange
        var value = new DateOnly(2026, 12, 1);

        // Act
        string text = DanishDateTimeFormat.FormatDate(value);

        // Assert
        Assert.That(text, Is.EqualTo("01-12-2026"));
    }

    [Test]
    public void Format_ATime_GivesHhMm()
    {
        // Arrange: a row under its day's heading shows the time only (#972)
        var value = new DateTime(2026, 12, 1, 9, 5, 0, DateTimeKind.Unspecified);

        // Act
        string text = DanishDateTimeFormat.FormatTime(value);

        // Assert
        Assert.That(text, Is.EqualTo("09:05"));
    }

    [TestCase(7, "man")]
    [TestCase(8, "tir")]
    [TestCase(9, "ons")]
    [TestCase(10, "tor")]
    [TestCase(11, "fre")]
    [TestCase(12, "lør")]
    [TestCase(13, "søn")]
    public void FormatDayOfWeek_GivesTheShortDanishName(int day, string name)
    {
        // Act
        string text = DanishDateTimeFormat.FormatDayOfWeek(new DateOnly(2026, 12, day));

        // Assert
        Assert.That(text, Is.EqualTo(name));
    }

    [Test]
    public void Format_DoesNotDependOnTheMachinesCulture()
    {
        // Arrange: da-DK, the culture this portal is most likely to run under, writing the time with "." as its
        // separator (`dd-MM-yyyy HH.mm`), so a dropped InvariantCulture changes the text. ICU (Linux) has "."
        // for da-DK already; Windows NLS has ":", so the separator is pinned here.
        CultureInfo before = CultureInfo.CurrentCulture;
        var danish = (CultureInfo)new CultureInfo("da-DK").Clone();
        danish.DateTimeFormat.TimeSeparator = ".";
        CultureInfo.CurrentCulture = danish;
        var value = new DateTime(2026, 12, 1, 9, 5, 0, DateTimeKind.Unspecified);

        try
        {
            // Act
            string text = DanishDateTimeFormat.Format(value);
            string dateOnly = DanishDateTimeFormat.FormatDate(new DateOnly(2026, 12, 1));

            // Assert
            Assert.That(text, Is.EqualTo("01-12-2026 09:05"));
            Assert.That(dateOnly, Is.EqualTo("01-12-2026"));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Test]
    public void DanishDateTimeComponent_RendersTheDateAndTime()
    {
        // Arrange
        var value = new DateTime(2026, 12, 1, 9, 5, 0, DateTimeKind.Unspecified);

        // Act
        IRenderedComponent<DanishDateTime> cut = Render<DanishDateTime>(parameters => parameters.Add(component => component.Value, value));

        // Assert
        Assert.That(cut.Markup.Trim(), Is.EqualTo("01-12-2026 09:05"));
    }
}
