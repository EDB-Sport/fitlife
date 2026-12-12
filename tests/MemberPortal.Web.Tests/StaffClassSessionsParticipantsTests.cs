using AngleSharp.Dom;
using Bunit;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Pages.Staff;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary><c>/personale/hold</c> opens the list of who is on one class session at a time, with <c>?vis={id}</c> (#1024).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class StaffClassSessionsParticipantsTests : BunitContext
{
    private static readonly DateTimeOffset Start = new(2026, 12, 3, 17, 30, 0, TimeSpan.FromHours(1));
    private static readonly Guid AarhusId = new("aaaaaaaa-1111-4111-8111-111111111111");
    private static readonly Guid SpinningId = new("bbbbbbbb-2222-4222-8222-222222222222");
    private static readonly ClassSessionResponse Spinning = new(
        new Guid("11111111-1111-4111-8111-111111111111"), AarhusId, "FitLife Aarhus", SpinningId, "Spinning", "Louise", Start, 60, 20, 12, IsCancelled: false);

    private static readonly ClassSessionResponse Yoga = Spinning with { Id = new Guid("22222222-2222-4222-8222-222222222222"), ClassTypeName = "Yoga" };

    public StaffClassSessionsParticipantsTests()
    {
        Services.AddSingleton<IBookingClient>(new FakeBookingClient { ClassSessions = [Spinning, Yoga] });
        Services.AddSingleton<IMembershipClient>(new FakeMembershipClient());
        Services.AddSingleton(TimeProvider.System);
    }

    [Test]
    public void StaffClassSessions_LinksToEachClassSessionsBookings()
    {
        // Act
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();

        // Assert
        IReadOnlyList<IElement> links = cut.FindAll("tr.class-session a.show-participants");
        Assert.Multiple(() =>
        {
            Assert.That(links.Select(AccessibleName.VisibleOf), Is.EqualTo<string[]>(["Vis tilmeldinger", "Vis tilmeldinger"]));
            Assert.That(links.Select(AccessibleName.Of), Is.EqualTo<string[]>(["Vis tilmeldinger Spinning 03-12-2026 17:30", "Vis tilmeldinger Yoga 03-12-2026 17:30"]));
            Assert.That(links[1].GetAttribute("href"), Is.EqualTo($"/personale/hold?vis={Yoga.Id}#hold-{Yoga.Id}"));
            Assert.That(cut.FindAll("tr.participants"), Is.Empty);
        });
    }

    [Test]
    public void StaffClassSessions_WithVis_OpensThatClassSessionsListAndLinksToCloseIt()
    {
        // Arrange
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/personale/hold?vis={Yoga.Id}");

        // Act
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();

        // Assert
        IElement open = cut.Find("tr.participants");
        Assert.Multiple(() =>
        {
            Assert.That(open.PreviousElementSibling?.Id, Is.EqualTo($"hold-{Yoga.Id}"));
            Assert.That(open.TextContent, Does.Contain("Ingen er tilmeldt endnu."));
            Assert.That(AccessibleName.Of(cut.Find($"#hold-{Yoga.Id} a.show-participants")), Is.EqualTo("Skjul tilmeldinger Yoga 03-12-2026 17:30"));
            Assert.That(cut.Find($"#hold-{Yoga.Id} a.show-participants").GetAttribute("href"), Is.EqualTo($"/personale/hold#hold-{Yoga.Id}"));
        });
    }
}
