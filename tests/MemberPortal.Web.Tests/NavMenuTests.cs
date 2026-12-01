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
    public void NavMenu_WhenNotLoggedIn_ShowsHold()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=hold]").TextContent.Trim(), Is.EqualTo("Hold"));
    }

    [Test]
    public void NavMenu_WhenLoggedIn_ShowsHold()
    {
        // Arrange
        AddAuthorization().SetAuthorized("medlem@fitlife.test");

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=hold]").TextContent.Trim(), Is.EqualTo("Hold"));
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
    public void NavMenu_WhenLoggedIn_ShowsMitOverblik()
    {
        // Arrange: in compose "/" is the status page, so the dashboard needs its own link (#899)
        AddAuthorization().SetAuthorized("medlem@fitlife.test");

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=overblik]").TextContent.Trim(), Is.EqualTo("Mit overblik"));
    }

    [Test]
    public void NavMenu_WhenNotLoggedIn_HasNoMitOverblik()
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
    public void NavMenu_WhenLoggedOut_ShowsLogIndAndBlivMedlemAndNotMineBookinger()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=log-ind]").TextContent.Trim(), Is.EqualTo("Log ind"));
        Assert.That(cut.Find("a[href=bliv-medlem]").TextContent.Trim(), Is.EqualTo("Bliv medlem"));
        Assert.That(cut.FindAll("a[href=mine-bookinger]"), Is.Empty);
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
    public void NavMenu_WhenLoggedIn_ShowsMineBookinger()
    {
        // Arrange: the link is hidden by log-in state only, never by role (decision O14)
        AddAuthorization().SetAuthorized("medlem@fitlife.test");

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.Find("a[href=mine-bookinger]").TextContent.Trim(), Is.EqualTo("Mine bookinger"));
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
    public void NavMenu_ForAMember_HasNoPlanlaegHold()
    {
        // Arrange
        AddAuthorization().SetAuthorized("medlem@fitlife.test").SetRoles(FitLifeRoles.Medlem);

        // Act
        IRenderedComponent<NavMenu> cut = Render<NavMenu>();

        // Assert
        Assert.That(cut.FindAll("a[href=\"personale/hold\"]"), Is.Empty);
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
