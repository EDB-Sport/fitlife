using System.Globalization;
using MemberPortal.Web.Clients.Training;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Training;

/// <summary>One træningspas on <c>/mine-pt-forloeb</c>, with the træningsdata and helbredsdata the member's træner wrote (#1114).</summary>
public partial class MyTrainingSession
{
    /// <summary>The træningspas.</summary>
    [Parameter, EditorRequired]
    public TrainingSessionResponse Session { get; set; } = new(Guid.Empty, DateTimeOffset.MinValue);

    // Danish decimals, "62,5 kg", whatever the machine's culture is
    private static string Kilograms(decimal value)
    {
        return $"{value.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',')} kg";
    }
}
