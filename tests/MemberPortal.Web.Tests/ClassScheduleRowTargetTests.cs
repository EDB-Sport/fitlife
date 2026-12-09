using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Bunit;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Components.Pages.Booking;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// A click anywhere on a Hold's row on <c>/hold</c> opens and closes it (#1321): the row's "Vis holdoplysninger" link is
/// stretched over the whole row, Tilmeld and "Skriv på venteliste" stay above it, and the Holdoplysninger slide down,
/// at once under reduced motion. Without a script (ADR 003): the markup is checked here, the stretch and the motion in the
/// row's stylesheet. Opening, closing and the details themselves are in <see cref="ClassScheduleDetailsTests"/>.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed partial class ClassScheduleRowTargetTests : BunitContext
{
    private static readonly Guid Aarhus = new("6a0c3f4e-1b2d-4c5e-8f90-1a2b3c4d5e01");
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 17, 30, 0, TimeSpan.FromHours(1));

    private readonly FakeBookingClient _booking = new();

    public ClassScheduleRowTargetTests()
    {
        Services.AddSingleton<IBookingClient>(_booking);
        Services.AddSingleton(TimeProvider.System);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ClassSchedule_TheRowsLink_CoversTheWholeRow(bool isOpen)
    {
        // Arrange: a closed row, and the row the link has opened
        ClassSessionResponse session = Session();
        _booking.ClassSessions = [session];
        if (isOpen)
        {
            Services.GetRequiredService<NavigationManager>().NavigateTo($"/hold?vis={session.Id}");
        }

        // Act
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Assert: the one link of the row is the row's target, and it still says whether the row is open
        IElement row = cut.Find($"tr#hold-{session.Id}");
        IElement link = cut.Find("a.show-details");
        Assert.Multiple(() =>
        {
            Assert.That(row.ClassList, Does.Contain("row-target"));
            Assert.That(link.ClassList, Does.Contain("row-link"));
            Assert.That(row.QuerySelectorAll("a.row-link"), Has.Length.EqualTo(1));
            Assert.That(link.GetAttribute("aria-expanded"), Is.EqualTo(isOpen ? "true" : "false"));
            Assert.That(_booking.Calls, Is.EqualTo(1), "no new call");
        });
    }

    [Test]
    public void ClassSchedule_TheRowsButtons_StayAboveTheRowsLink()
    {
        // Arrange: a logged-in member sees Tilmeld in the row
        AddAuthorization().SetAuthorized("medlem@fitlife.test");
        _booking.ClassSessions = [Session()];

        // Act
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Assert: the cell with the forms is lifted above the stretched link, so a click on a button only does what it says
        Assert.That(cut.Find("td.actions").ClassList, Does.Contain("above-row-link"));
        Assert.That(cut.Find("td.actions button[type=submit]").TextContent, Does.Contain("Tilmeld"));
    }

    [Test]
    public void RowCss_StretchesTheLinkOverTheRow()
    {
        // Arrange
        string css = RowStylesheet();

        // Act
        string row = Declarations(css, "tr.row-target");
        string stretch = Declarations(css, "a.row-link::after");
        string buttons = Declarations(css, ".above-row-link");

        // Assert: the link's ::after fills the row, which is its containing block; the buttons' cell sits above it
        Assert.Multiple(() =>
        {
            Assert.That(row, Does.Contain("position: relative"));
            Assert.That(stretch, Does.Contain("position: absolute").And.Contain("inset: 0").And.Contain("content: \"\""));
            Assert.That(buttons, Does.Contain("position: relative").And.Contain("z-index: 1"));
        });
    }

    [Test]
    public void RowCss_SlidesTheHoldoplysningerDown_ButNotUnderReducedMotion()
    {
        // Arrange
        string css = RowStylesheet();

        // Act
        string card = Declarations(css, ".holdoplysninger-card");
        Match reduced = ReducedMotion().Match(css);

        // Assert: a short slide down when the row opens, and none when the person asks for less motion
        Assert.Multiple(() =>
        {
            Assert.That(card, Does.Contain("animation: holdoplysninger-slide-down"));
            Assert.That(css, Does.Contain("@keyframes holdoplysninger-slide-down"));
            Assert.That(reduced.Success, Is.True, "a prefers-reduced-motion: reduce block");
            Assert.That(reduced.Groups["body"].Value, Does.Contain(".holdoplysninger-card").And.Contain("animation: none"));
        });
    }

    // The declarations of the first rule whose selector list is exactly the selector
    private static string Declarations(string css, string selector)
    {
        Match rule = Regex.Match(css, $@"(^|\}})\s*{Regex.Escape(selector)}\s*\{{(?<body>[^}}]*)\}}", RegexOptions.Multiline, TimeSpan.FromSeconds(1));
        if (!rule.Success)
        {
            return string.Empty;
        }

        return rule.Groups["body"].Value;
    }

    private static string RowStylesheet()
    {
        var directory = new DirectoryInfo(NUnit.Framework.TestContext.CurrentContext.TestDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "src", "MemberPortal.Web")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new DirectoryNotFoundException("Found no src/MemberPortal.Web above the test directory.");
        }

        return File.ReadAllText(Path.Combine(directory.FullName, "src", "MemberPortal.Web", "Components", "Pages", "Booking", "ClassSessionRow.razor.css"));
    }

    private static ClassSessionResponse Session()
    {
        return new ClassSessionResponse(
            Guid.NewGuid(), Aarhus, "FitLife Aarhus", Guid.NewGuid(), "Spinning", "Louise", Start, 60, 20, FreeSeats: 5, IsCancelled: false);
    }

    [GeneratedRegex(@"@media \(prefers-reduced-motion: reduce\)\s*\{(?<body>(?:[^{}]|\{[^{}]*\})*)\}", RegexOptions.None, 1000)]
    private static partial Regex ReducedMotion();
}
