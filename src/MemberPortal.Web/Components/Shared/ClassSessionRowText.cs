namespace MemberPortal.Web.Components.Shared;

/// <summary>
/// The words that name one class session in a row's button or input label (#1123): its class type and its start in
/// Danish time, the same text the <c>&lt;DanishDateTime /&gt;</c> component shows. Every page with a class session row
/// uses it, so the rows read the same everywhere.
/// </summary>
public static class ClassSessionRowText
{
    /// <summary>The class type and the start, such as <c>Spinning 03-12-2026 17:30</c>.</summary>
    /// <param name="classTypeName">The class type's name.</param>
    /// <param name="startsAt">The class session's start, as Booking sends it, with no time zone conversion.</param>
    /// <returns>The row text.</returns>
    public static string For(string classTypeName, DateTimeOffset startsAt)
    {
        return $"{classTypeName} {DanishDateTimeFormat.Format(startsAt.DateTime)}";
    }
}
