using AngleSharp.Dom;
using Bunit;
using FitLife.Authentication;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Components.Pages.Admin;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The Admin page <c>/admin/konti</c> (#741): every account with its roles, and "Giv træner" or "Fjern træner" per account.
/// That only an Admin may open it is in the integration tests, because only the real pipeline reads <c>[Authorize]</c>.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class AccountsTests : BunitContext
{
    private static readonly Guid AdminId = new("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid MedlemId = new("00000000-0000-0000-0000-00000000000b");
    private static readonly Guid TraenerId = new("00000000-0000-0000-0000-00000000000c");

    private readonly FakeIdentityClient _identity = new(token: null);

    public AccountsTests()
    {
        _identity.Accounts.Add(new AccountResponse(AdminId, "admin@fitlife.test", [FitLifeRoles.Admin]));
        _identity.Accounts.Add(new AccountResponse(MedlemId, "medlem@fitlife.test", [FitLifeRoles.Medlem]));
        _identity.Accounts.Add(new AccountResponse(TraenerId, "traener@fitlife.test", [FitLifeRoles.Medlem, FitLifeRoles.Traener]));
        Services.AddSingleton<IIdentityClient>(_identity);
    }

    [Test]
    public void Accounts_AsAdmin_ListsTheAccountsWithTheirRoles()
    {
        // Act
        IRenderedComponent<Accounts> cut = Render<Accounts>();

        // Assert: Identity's order, the e-mail address and the roles
        Assert.That(cut.Find("h1").TextContent, Is.EqualTo("Konti"));
        Assert.That(Column(cut, 0), Is.EqualTo("admin@fitlife.test | medlem@fitlife.test | traener@fitlife.test"));
        Assert.That(Column(cut, 1), Is.EqualTo("Admin | Medlem | Medlem, Træner"));
    }

    [Test]
    public void Accounts_GiveForAnAccountWithoutTraener_TakeForOneWithIt()
    {
        // Act
        IRenderedComponent<Accounts> cut = Render<Accounts>();

        // Assert
        Assert.That(Column(cut, 2), Is.EqualTo("Giv træner | Giv træner | Fjern træner"));
        Assert.That(cut.FindAll("tbody form").Select(form => form.GetAttribute("method")), Is.All.EqualTo("post"));
    }

    [Test]
    public void Accounts_EachTraenerButton_NamesItsAccountInVisuallyHiddenText()
    {
        // Act
        IRenderedComponent<Accounts> cut = Render<Accounts>();

        // Assert: a screen reader reads the account's e-mail address after the button's visible text (WCAG 2.5.3)
        IReadOnlyList<IElement> buttons = cut.FindAll("tbody button");
        Assert.Multiple(() =>
        {
            Assert.That(AccessibleName.Of(buttons[0]), Is.EqualTo("Giv træner admin@fitlife.test"));
            Assert.That(AccessibleName.Of(buttons[1]), Is.EqualTo("Giv træner medlem@fitlife.test"));
            Assert.That(AccessibleName.Of(buttons[2]), Is.EqualTo("Fjern træner traener@fitlife.test"));
            Assert.That(buttons[0].FirstChild?.TextContent, Is.EqualTo("Giv træner"), "the visible text comes first");
        });
    }

    [Test]
    public void Accounts_SaysThatARoleChangeAppliesFromTheNextLogIn()
    {
        // Act
        IRenderedComponent<Accounts> cut = Render<Accounts>();

        // Assert
        Assert.That(cut.Find(".role-change-note").TextContent.Trim(), Is.EqualTo("En ændret rolle gælder fra kontoens næste log-ind."));
    }

    [Test]
    public void GiveTraener_ShowsTheConfirmation()
    {
        // Arrange
        IRenderedComponent<Accounts> cut = Render<Accounts>();

        // Act
        Form(cut, "medlem@fitlife.test").Submit();

        // Assert: Identity got the account's id, and the list shows the new role
        Assert.That(_identity.GivenTraener, Is.EqualTo((Guid[])[MedlemId]));
        Assert.That(cut.Find("[role=status]").TextContent.Trim(), Is.EqualTo("medlem@fitlife.test er nu træner. Det gælder fra kontoens næste log-ind."));
        Assert.That(Column(cut, 1), Is.EqualTo("Admin | Medlem, Træner | Medlem, Træner"));
        Assert.That(Column(cut, 2), Is.EqualTo("Giv træner | Fjern træner | Fjern træner"));
    }

    [Test]
    public void TakeTraener_ShowsTheConfirmation()
    {
        // Arrange
        IRenderedComponent<Accounts> cut = Render<Accounts>();

        // Act
        Form(cut, "traener@fitlife.test").Submit();

        // Assert
        Assert.That(_identity.TakenTraener, Is.EqualTo((Guid[])[TraenerId]));
        Assert.That(cut.Find("[role=status]").TextContent.Trim(), Is.EqualTo("traener@fitlife.test er ikke længere træner. Det gælder fra kontoens næste log-ind."));
        Assert.That(Column(cut, 1), Is.EqualTo("Admin | Medlem | Medlem"));
        Assert.That(Column(cut, 2), Is.EqualTo("Giv træner | Giv træner | Giv træner"));
    }

    [Test]
    public void TakeTraener_WhenIdentityRejects_ShowsTheSentence()
    {
        // Arrange: Identity's 409, Træner is the account's only role
        _identity.Accounts[2] = _identity.Accounts[2] with { Roles = [FitLifeRoles.Traener] };
        _identity.TakeTraenerAnswer = TakeTraenerAnswer.OnlyRole;
        IRenderedComponent<Accounts> cut = Render<Accounts>();

        // Act
        Form(cut, "traener@fitlife.test").Submit();

        // Assert: the sentence, and the account as it was
        Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo("Træner er kontoens eneste rolle, og en konto har altid mindst én rolle."));
        Assert.That(cut.FindAll("[role=status]"), Is.Empty);
        Assert.That(Column(cut, 1), Is.EqualTo("Admin | Medlem | Træner"));
    }

    [Test]
    public void Accounts_WhenIdentityFails_ShowsTheGenericSentence()
    {
        // Arrange
        _identity.AccountsFailure = new IdentityUnavailableException("Identity answered 500.");

        // Act
        IRenderedComponent<Accounts> cut = Render<Accounts>();

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo("Det lykkedes ikke. Prøv igen om lidt."));
        Assert.That(cut.FindAll("table"), Is.Empty);
        Assert.That(VisibleText.Of(cut.Markup), Does.Not.Contain("500"));
    }

    [Test]
    public void Accounts_WithNoAccounts_ShowsTheEmptyState()
    {
        // Arrange
        _identity.Accounts.Clear();

        // Act
        IRenderedComponent<Accounts> cut = Render<Accounts>();

        // Assert
        Assert.That(cut.Find("p.text-muted").TextContent, Is.EqualTo("Der er ingen konti."));
        Assert.That(cut.FindAll("table"), Is.Empty);
    }

    // One column of the table, its cells joined with " | "
    private static string Column(IRenderedComponent<Accounts> cut, int index)
    {
        return string.Join(" | ", cut.FindAll("tbody tr").Select(row => Cell(row.QuerySelectorAll("td")[index])));
    }

    // A cell's text: for the role column, the button's visible text, without the row in hidden text
    private static string Cell(IElement cell)
    {
        IElement? button = cell.QuerySelector("button");
        if (button is null)
        {
            return cell.TextContent.Trim();
        }

        return AccessibleName.VisibleOf(button);
    }

    private static AngleSharp.Dom.IElement Form(IRenderedComponent<Accounts> cut, string email)
    {
        return cut.FindAll("tbody tr").Single(row => string.Equals(row.QuerySelector("td")?.TextContent.Trim(), email, StringComparison.Ordinal)).QuerySelector("form")
            ?? throw new InvalidOperationException($"Found no form for {email}.");
    }
}
