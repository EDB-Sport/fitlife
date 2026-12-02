using System.Globalization;

// The namespace is the Components/Shared folder, the convention in docs/TECHNICAL_REFERENCE.md (#729); CA1716 is about the VB keyword.
#pragma warning disable CA1716 // #729: the namespace is the Components/Shared folder that the convention fixes
namespace MemberPortal.Web.Components.Shared;
#pragma warning restore CA1716 // #729: the namespace is the Components/Shared folder that the convention fixes

/// <summary>
/// The one place the portal writes a date and time as Danes read it (#729): <c>dd-MM-yyyy HH:mm</c>, or <c>dd-MM-yyyy</c>
/// for a date alone. Always <see cref="CultureInfo.InvariantCulture"/>, so the machine's culture doesn't change the text.
/// The <c>&lt;DanishDateTime /&gt;</c> component renders <see cref="Format"/>.
/// </summary>
public static class DanishDateTimeFormat
{
    /// <summary>The pattern for a date and time.</summary>
    public const string DateTimePattern = "dd-MM-yyyy HH:mm";

    /// <summary>The pattern for a date alone.</summary>
    public const string DatePattern = "dd-MM-yyyy";

    /// <summary>The pattern for a time alone, under a day's heading (#972).</summary>
    public const string TimePattern = "HH:mm";

    /// <summary>Formats a date and time as <c>dd-MM-yyyy HH:mm</c>.</summary>
    /// <param name="value">The date and time to format.</param>
    /// <returns>The text, for example <c>01-12-2026 09:05</c>.</returns>
    public static string Format(DateTime value)
    {
        return value.ToString(DateTimePattern, CultureInfo.InvariantCulture);
    }

    /// <summary>Formats a date alone as <c>dd-MM-yyyy</c>.</summary>
    /// <param name="value">The date to format.</param>
    /// <returns>The text, for example <c>01-12-2026</c>.</returns>
    public static string FormatDate(DateOnly value)
    {
        return value.ToString(DatePattern, CultureInfo.InvariantCulture);
    }

    /// <summary>Formats the time of a date and time as <c>HH:mm</c>, for a row under its day's heading (#972).</summary>
    /// <param name="value">The date and time whose time to format.</param>
    /// <returns>The text, for example <c>09:05</c>.</returns>
    public static string FormatTime(DateTime value)
    {
        return value.ToString(TimePattern, CultureInfo.InvariantCulture);
    }

    /// <summary>Formats a date's day of the week in short Danish, for a strip of days (#1144). Not from a culture: the runtime image has none.</summary>
    /// <param name="value">The date.</param>
    /// <returns>The text, for example <c>tir</c>.</returns>
    public static string FormatDayOfWeek(DateOnly value)
    {
        return value.DayOfWeek switch
        {
            DayOfWeek.Monday => "man",
            DayOfWeek.Tuesday => "tir",
            DayOfWeek.Wednesday => "ons",
            DayOfWeek.Thursday => "tor",
            DayOfWeek.Friday => "fre",
            DayOfWeek.Saturday => "lør",
            _ => "søn",
        };
    }
}
