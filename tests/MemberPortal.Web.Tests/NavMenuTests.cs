using AngleSharp.Dom;
using Bunit;
using FitLife.Authentication;
using MemberPortal.Web.Components.Layout;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>The nav menu says who is logged in, and logs in or out (#206).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class NavMenuTests : BunitContext
{
    private static readonly string[] MemberPages = ["Overblik", "Holdplan", "Personlig træning", "Mine hold", "Mine PT-forløb", "Mit samtykke", "Mit medlemskab", "Mine beskeder"];

    public NavMenuTests()
    {
        Services.AddSingleton<AntiforgeryStateProvider>(new FakeAntiforgery());
    }

    [Test]
    public void NavMenu_WhenNotLoggedIn_ShowsLogInd()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=log-ind]").TextContent.Trim(), Is.EqualTo("Log ind"));
        Assert.That(cut.FindAll("form[action=log-ud]"), Is.Empty);
    }

    [Test]
    public void NavMenu_WhenNotLoggedIn_ShowsBlivMedlem()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=bliv-medlem]").TextContent.Trim(), Is.EqualTo("Bliv medlem"));
    }

    [Test]
    public void NavMenu_WhenLoggedIn_ShowsTheEmailAndLogUd()
    {
        // Arrange
        AddAuthorization().SetAuthorized("medlem@fitlife.test");

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find(".logged-in-email").TextContent, Is.EqualTo("medlem@fitlife.test"));
        Assert.That(cut.Find("form[action=log-ud] button[type=submit]").TextContent, Is.EqualTo("Log ud"));
        Assert.That(cut.FindAll("a[href=log-ind]"), Is.Empty);
        Assert.That(cut.FindAll("a[href=bliv-medlem]"), Is.Empty);
    }

    [Test]
    public void NavMenu_WhenNotLoggedIn_ShowsHoldplan()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=hold]").TextContent.Trim(), Is.EqualTo("Holdplan"));
    }

    [Test]
    public void NavMenu_WhenLoggedIn_ShowsHoldplan()
    {
        // Arrange
        AddAuthorization().SetAuthorized("medlem@fitlife.test");

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=hold]").TextContent.Trim(), Is.EqualTo("Holdplan"));
    }

    [Test]
    public void NavMenu_WhenNotLoggedIn_ShowsPersonligTraening()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=personlig-traening]").TextContent.Trim(), Is.EqualTo("Personlig træning"));
    }

    [Test]
    public void NavMenu_WhenLoggedIn_ShowsMitMedlemskab()
    {
        // Arrange
        AddAuthorization().SetAuthorized("medlem@fitlife.test");

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=mit-medlemskab]").TextContent.Trim(), Is.EqualTo("Mit medlemskab"));
    }

    [Test]
    public void NavMenu_WhenLoggedIn_ShowsOverblik()
    {
        // Arrange: in compose "/" is the status page, so the dashboard needs its own link (#899)
        AddAuthorization().SetAuthorized("medlem@fitlife.test");

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=overblik]").TextContent.Trim(), Is.EqualTo("Overblik"));
    }

    [Test]
    public void NavMenu_WhenNotLoggedIn_HasNoOverblik()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.FindAll("a[href=overblik]"), Is.Empty);
    }

    [Test]
    public void NavMenu_WhenNotLoggedIn_HasNoMitMedlemskab()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.FindAll("a[href=mit-medlemskab]"), Is.Empty);
    }

    [Test]
    public void NavMenu_WhenLoggedIn_LinksSkiftAdgangskodeByTheEmail()
    {
        // Arrange (#1195): any role, so a Medlem with no other role too
        AddAuthorization().SetAuthorized("medlem@fitlife.test");

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find(".account a[href=skift-adgangskode]").TextContent.Trim(), Is.EqualTo("Skift adgangskode"));
    }

    [Test]
    public void NavMenu_WhenNotLoggedIn_HasNoSkiftAdgangskode()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.FindAll("a[href=skift-adgangskode]"), Is.Empty);
    }

    [Test]
    public void NavMenu_WhenLoggedOut_ShowsLogIndAndBlivMedlemAndNotMineHold()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=log-ind]").TextContent.Trim(), Is.EqualTo("Log ind"));
        Assert.That(cut.Find("a[href=bliv-medlem]").TextContent.Trim(), Is.EqualTo("Bliv medlem"));
        Assert.That(cut.FindAll("a[href=mine-hold]"), Is.Empty);
    }

    [Test]
    public void NavMenu_WhenLoggedIn_ShowsMitMedlemskabAndLogUd()
    {
        // Arrange
        AddAuthorization().SetAuthorized("medlem@fitlife.test");

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=mit-medlemskab]").TextContent.Trim(), Is.EqualTo("Mit medlemskab"));
        Assert.That(cut.Find("form[action=log-ud] button[type=submit]").TextContent, Is.EqualTo("Log ud"));
    }

    [Test]
    public void NavMenu_WhenLoggedIn_ShowsMineHold()
    {
        // Arrange: the link is hidden by log-in state only, never by role (decision O14)
        AddAuthorization().SetAuthorized("medlem@fitlife.test");

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=mine-hold]").TextContent.Trim(), Is.EqualTo("Mine hold"));
    }

    [Test]
    public void NavMenu_WhenLoggedIn_ShowsMineBeskeder()
    {
        // Arrange: the member's own notifications (#1028), hidden by log-in state like the other member pages
        AddAuthorization().SetAuthorized("medlem@fitlife.test").SetRoles(FitLifeRoles.Medlem);

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=mine-beskeder]").TextContent.Trim(), Is.EqualTo("Mine beskeder"));
    }

    [Test]
    public void NavMenu_WhenNotLoggedIn_HasNoMineBeskeder()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.FindAll("a[href=mine-beskeder]"), Is.Empty);
    }

    [Test]
    public void NavMenu_WhenLoggedIn_ShowsMitSamtykke()
    {
        // Arrange: the member's own Samtykke and log of helbredsdata reads (#1327)
        AddAuthorization().SetAuthorized("medlem@fitlife.test").SetRoles(FitLifeRoles.Medlem);

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=mit-samtykke]").TextContent.Trim(), Is.EqualTo("Mit samtykke"));
    }

    [Test]
    public void NavMenu_WhenNotLoggedIn_HasNoMitSamtykke()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.FindAll("a[href=mit-samtykke]"), Is.Empty);
    }

    [Test]
    public void NavMenu_AsStaff_ShowsTheNotificationLog()
    {
        // Arrange: the staff policy (#740)
        AddAuthorization().SetAuthorized("traener@fitlife.test").SetPolicies(FitLifePolicies.TraenerOrAdmin);

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href='personale/beskeder']").TextContent.Trim(), Is.EqualTo("Notifikationslog"));
    }

    [Test]
    public void NavMenu_AsAMember_HasNoNotificationLog()
    {
        // Arrange: a member without the staff policy
        AddAuthorization().SetAuthorized("medlem@fitlife.test").SetRoles(FitLifeRoles.Medlem);

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.FindAll("a[href='personale/beskeder']"), Is.Empty);
    }

    [Test]
    public void NavMenu_WhenNotLoggedIn_HasNoNotificationLog()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.FindAll("a[href='personale/beskeder']"), Is.Empty);
    }

    [Test]
    public void NavMenu_ForAnAdmin_ShowsKonti()
    {
        // Arrange
        AddAuthorization().SetAuthorized("admin@fitlife.test").SetRoles(FitLifeRoles.Admin).SetPolicies(FitLifePolicies.Admin);

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=\"admin/konti\"]").TextContent.Trim(), Is.EqualTo("Konti"));
    }

    [TestCase(FitLifeRoles.Traener)]
    [TestCase(FitLifeRoles.Medlem)]
    public void NavMenu_ForAnyOtherRole_HasNoKonti(string role)
    {
        // Arrange
        AddAuthorization().SetAuthorized("konto@fitlife.test").SetRoles(role);

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.FindAll("a[href=\"admin/konti\"]"), Is.Empty);
    }

    [Test]
    public void NavMenu_WhenNotLoggedIn_HasNoKonti()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.FindAll("a[href=\"admin/konti\"]"), Is.Empty);
    }

    [Test]
    public void NavMenu_LogUd_PostsWithTheAntiforgeryToken()
    {
        // Arrange
        AddAuthorization().SetAuthorized("medlem@fitlife.test");

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("form[action=log-ud]").GetAttribute("method"), Is.EqualTo("post"));
        Assert.That(cut.Find("form[action=log-ud] input[type=hidden]").GetAttribute("value"), Is.EqualTo(FakeAntiforgery.Value));
    }

    [TestCase(FitLifeRoles.Traener)]
    [TestCase(FitLifeRoles.Admin)]
    public void NavMenu_ForStaff_ShowsPlanlaegHold(string role)
    {
        // Arrange: the cookie's role passes the portal's TraenerOrAdmin policy (#774)
        AddAuthorization().SetAuthorized("personale@fitlife.test").SetRoles(role).SetPolicies(FitLifePolicies.TraenerOrAdmin);

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=\"personale/hold\"]").TextContent.Trim(), Is.EqualTo("Planlæg hold"));
    }

    [Test]
    public void NavMenu_ForStaff_ShowsMineTider()
    {
        // Arrange
        AddAuthorization().SetAuthorized("personale@fitlife.test").SetRoles(FitLifeRoles.Traener).SetPolicies(FitLifePolicies.TraenerOrAdmin);

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=\"personale/mine-tider\"]").TextContent.Trim(), Is.EqualTo("Mine tider"));
    }

    [Test]
    public void NavMenu_ForStaff_ShowsMinKalender()
    {
        // Arrange
        AddAuthorization().SetAuthorized("personale@fitlife.test").SetRoles(FitLifeRoles.Traener).SetPolicies(FitLifePolicies.TraenerOrAdmin);

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=\"personale/kalender\"]").TextContent.Trim(), Is.EqualTo("Min kalender"));
    }

    [Test]
    public void NavMenu_ForAMember_HasNoPlanlaegHold()
    {
        // Arrange
        AddAuthorization().SetAuthorized("medlem@fitlife.test").SetRoles(FitLifeRoles.Medlem);

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.FindAll("a[href=\"personale/hold\"]"), Is.Empty);
    }

    [Test]
    public void NavMenu_ForStaff_ShowsPtForloeb()
    {
        // Arrange
        AddAuthorization().SetAuthorized("personale@fitlife.test").SetRoles(FitLifeRoles.Traener).SetPolicies(FitLifePolicies.TraenerOrAdmin);

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=\"personale/pt-forloeb\"]").TextContent.Trim(), Is.EqualTo("PT-forløb"));
    }

    [Test]
    public void NavMenu_WhenLoggedIn_ListsTheMemberPagesInTheV3Order()
    {
        // Arrange: design v3's sidebar (2026-12-01); Beskeder waits for a messages page for the member
        AddAuthorization().SetAuthorized("medlem@fitlife.test").SetRoles(FitLifeRoles.Medlem);

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.FindAll("nav a").Select(link => link.TextContent.Trim()), Is.EqualTo(MemberPages));
    }

    [Test]
    public void NavMenu_TheLogo_LeadsToTheFrontPage()
    {
        // Arrange: the logo takes the place of the Forside link
        AddAuthorization();

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a.brand").GetAttribute("href"), Is.EqualTo(string.Empty));
        Assert.That(cut.Find("a.brand").TextContent.Trim(), Is.EqualTo("fitlife"));
    }

    [Test]
    public void NavMenu_TheLogo_IsInABannerLandmark()
    {
        // Arrange: axe's region rule wants all page content in a landmark (#965)
        AddAuthorization();

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("header.top-row a.brand").TextContent.Trim(), Is.EqualTo("fitlife"));
    }

    [Test]
    public void NavMenu_WhenLoggedIn_TheNameAndLogUd_AreInAComplementaryLandmark()
    {
        // Arrange: axe's region rule wants all page content in a landmark (#965)
        AddAuthorization().SetAuthorized("medlem@fitlife.test");

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert: the name and Log ud are a landmark of their own, beside the menu
        IElement account = cut.Find("aside[aria-label=Konto]");
        Assert.Multiple(() =>
        {
            Assert.That(account.QuerySelector(".logged-in-email")?.TextContent, Is.EqualTo("medlem@fitlife.test"));
            Assert.That(account.QuerySelector("form[action=log-ud] button[type=submit]")?.TextContent, Is.EqualTo("Log ud"));
        });
    }

    private sealed class FakeAntiforgery : AntiforgeryStateProvider
    {
        public const string Value = "antiforgery-test-value";

        public override AntiforgeryRequestToken GetAntiforgeryToken()
        {
            return new AntiforgeryRequestToken(Value, "__RequestVerificationToken");
        }
    }
}
