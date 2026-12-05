using Bunit;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The page <c>/bliv-medlem</c> (#209). Creating the account, logging in and joining in one go is in the integration
/// tests, because the log-in needs the request's cookie.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed partial class BecomeMemberTests : BunitContext
{
    private readonly FakeIdentityClient _identity = new(new TokenResponse("header.payload.signature", new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero)));
    private readonly FakeMembershipClient _membership = new();
    private readonly Dictionary<string, string?> _settings = new(StringComparer.Ordinal);

    public BecomeMemberTests()
    {
        Services.AddSingleton<IConfiguration>(_ => new ConfigurationBuilder().AddInMemoryCollection(_settings).Build());
        Services.AddSingleton<IIdentityClient>(_identity);
        Services.AddSingleton<IMembershipClient>(_membership);
    }

    [Test]
    public void BecomeMember_HasTheHeadingTheFieldsAndTheButton()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<BecomeMember> cut = Render<BecomeMember>();

        // Assert
        Assert.That(cut.Find("h1").TextContent, Is.EqualTo("Bliv medlem"));
        Assert.That(cut.Find("label[for=name]").TextContent, Is.EqualTo("Navn"));
        Assert.That(cut.Find("label[for=email]").TextContent, Is.EqualTo("E-mail"));
        Assert.That(cut.Find("label[for=password]").TextContent, Is.EqualTo("Adgangskode"));
        Assert.That(cut.Find("#password").GetAttribute("type"), Is.EqualTo("password"));
        Assert.That(cut.Find("button[type=submit]").TextContent, Is.EqualTo("Bliv medlem"));
    }

    [Test]
    public void BecomeMember_SaysWhatTheFirstFeeCostsToday()
    {
        // Arrange: Membership's answer for a day with 7 of 30 days left (#1294)
        AddAuthorization();
        _membership.FirstFee = new FirstFeeResponse(81.67m, 350m);

        // Act
        IRenderedComponent<BecomeMember> cut = Render<BecomeMember>();

        // Assert
        Assert.That(
            cut.Find("#first-fee").TextContent,
            Is.EqualTo("Melder du dig ind i dag, betaler du 81,67 kr. for resten af måneden. Derefter betaler du 350,00 kr. den 1. i hver måned."));
    }

    [Test]
    public void BecomeMember_WhenMembershipDoesNotAnswerTheFirstFee_LeavesTheSentenceOut()
    {
        // Arrange
        AddAuthorization();
        _membership.FirstFee = null;

        // Act
        IRenderedComponent<BecomeMember> cut = Render<BecomeMember>();

        // Assert: the form still works
        Assert.That(cut.FindAll("#first-fee"), Is.Empty);
        Assert.That(cut.Find("button[type=submit]").TextContent, Is.EqualTo("Bliv medlem"));
    }

    [Test]
    public void BecomeMember_WhenTheEmailIsTaken_ShowsTheSentence()
    {
        // Arrange
        AddAuthorization();
        _identity.CreateAccountAnswer = CreateAccountAnswer.EmailAlreadyTaken;
        IRenderedComponent<BecomeMember> cut = Render<BecomeMember>();

        // Act
        SubmitAll(cut);

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo("Der findes allerede en konto med den e-mail. Log ind i stedet."));
        Assert.That(cut.Find("[role=alert] a").GetAttribute("href"), Is.EqualTo("/log-ind"));
        Assert.That(_identity.Request, Is.Null, "Logged in although no account was made.");
        Assert.That(_membership.Calls, Is.Zero);
    }

    [Test]
    public void BecomeMember_WhenIdentityRefusesTheEmailOrPassword_ShowsTheSentence()
    {
        // Arrange
        AddAuthorization();
        _identity.CreateAccountAnswer = CreateAccountAnswer.Rejected;
        IRenderedComponent<BecomeMember> cut = Render<BecomeMember>();

        // Act
        SubmitAll(cut);

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo("Skriv en gyldig e-mail og en adgangskode på mindst 8 tegn."));
        Assert.That(_identity.Request, Is.Null);
        Assert.That(_membership.Calls, Is.Zero);
    }

    [Test]
    public void BecomeMember_SendsTheEmailAndPasswordToIdentity()
    {
        // Arrange
        AddAuthorization();
        _identity.CreateAccountAnswer = CreateAccountAnswer.EmailAlreadyTaken;
        IRenderedComponent<BecomeMember> cut = Render<BecomeMember>();

        // Act
        SubmitAll(cut);

        // Assert
        Assert.That(_identity.CreateAccountRequest, Is.EqualTo(new CreateAccountRequest("medlem@fitlife.test", "hemmelig1")));
    }

    [Test]
    public void BecomeMember_WhenIdentityIsUnavailable_ShowsTheGenericSentence()
    {
        // Arrange
        AddAuthorization();
        Services.AddSingleton<IIdentityClient>(new FakeIdentityClient(new IdentityUnavailableException("Identity is not reachable.")));
        IRenderedComponent<BecomeMember> cut = Render<BecomeMember>();

        // Act
        SubmitAll(cut);

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo(ErrorSentences.Generic));
        Assert.That(_membership.Calls, Is.Zero);
    }

    [Test]
    public void BecomeMember_WhenLoggedIn_AsksOnlyForTheName()
    {
        // Arrange
        AddAuthorization().SetAuthorized("medlem@fitlife.test");

        // Act
        IRenderedComponent<BecomeMember> cut = Render<BecomeMember>();

        // Assert
        Assert.That(cut.Find("label[for=name]").TextContent, Is.EqualTo("Navn"));
        Assert.That(cut.FindAll("#email"), Is.Empty);
        Assert.That(cut.FindAll("#password"), Is.Empty);
        Assert.That(cut.Find("button[type=submit]").TextContent, Is.EqualTo("Bliv medlem"));
    }

    [Test]
    public void BecomeMember_WhenLoggedIn_OnlyJoinsWithTheCookiesToken()
    {
        // Arrange
        AddAuthorization().SetAuthorized("medlem@fitlife.test");
        IRenderedComponent<BecomeMember> cut = Render<BecomeMember>();

        // Act
        SubmitName(cut);

        // Assert: no token passed in, so the bearer handler adds the cookie's
        Assert.That(_identity.CreateAccountRequest, Is.Null);
        Assert.That(_identity.Request, Is.Null);
        Assert.That(_membership.Calls, Is.EqualTo(1));
        Assert.That(_membership.AccessToken, Is.Null);
        Assert.That(_membership.Name, Is.EqualTo("Mette Medlem"));
    }

    [Test]
    public void BecomeMember_WhenAlreadyAMember_ShowsTheSentence()
    {
        // Arrange
        AddAuthorization().SetAuthorized("medlem@fitlife.test");
        _membership.Answer = JoinMembershipAnswer.AlreadyAMember;
        IRenderedComponent<BecomeMember> cut = Render<BecomeMember>();

        // Act
        SubmitName(cut);

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo("Du er allerede medlem."));
    }

    [Test]
    public void BecomeMember_WhenTheFirstFeeIsNotPaid_ShowsThatPaymentIsMissing()
    {
        // Arrange
        AddAuthorization().SetAuthorized("medlem@fitlife.test");
        _membership.Answer = JoinMembershipAnswer.PaymentMissing;
        IRenderedComponent<BecomeMember> cut = Render<BecomeMember>();
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/bliv-medlem");

        // Act
        SubmitName(cut);

        // Assert: it stays on the page, with the sentence, a link to pay and no form (#1099)
        Assert.That(cut.Find("[role=status]").TextContent, Is.EqualTo("Du er meldt ind, men betalingen mangler. Du kan ikke tilmelde dig, før den er betalt."));
        Assert.That(cut.Find("a[href='/mit-medlemskab']").TextContent.Trim(), Is.EqualTo("Betal nu"));
        Assert.That(cut.FindAll("form"), Is.Empty);
        Assert.That(navigation.Uri, Is.EqualTo(navigation.BaseUri + "bliv-medlem"), "It left the page.");
    }

    [Test]
    public void BecomeMember_WhenJoiningFailsAfterTheAccountIsMade_ShowsTheSentenceAndLinksToLogIn()
    {
        // Arrange: a new person whose account is made, but Membership can't be asked
        AddAuthorization();
        _membership.Failure = new MembershipUnavailableException("Membership is not reachable.");
        var cookie = new FakeCookie();
        IRenderedComponent<BecomeMember> cut = Render<BecomeMember>(parameters => parameters.AddCascadingValue(cookie.Request()));

        // Act
        SubmitAll(cut);

        // Assert: the account exists, and the next step is a log-in (#1099)
        Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo(ErrorSentences.AccountMadeButNotJoined));
        Assert.That(cut.Find("a[href='/log-ind']").TextContent.Trim(), Is.EqualTo("Log ind"));
        Assert.That(cut.FindAll("form"), Is.Empty, "The page still asks for the account it just made.");
        Assert.That(cookie.Ticket, Is.Not.Null, "The person wasn't logged in after the account was made.");
    }

    [Test]
    public void BecomeMember_WhenTheMembershipIsActive_GoesToTheDashboard()
    {
        // Arrange
        AddAuthorization().SetAuthorized("medlem@fitlife.test");
        IRenderedComponent<BecomeMember> cut = Render<BecomeMember>();
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/bliv-medlem");

        // Act
        SubmitName(cut);

        // Assert: the dashboard, not the front page, which in compose is the status page (#1100)
        Assert.That(navigation.Uri, Is.EqualTo(navigation.BaseUri + "overblik"));
    }

    [Test]
    public void BecomeMember_WhenLoggedInAndMembershipIsUnavailable_ShowsTheGenericSentence()
    {
        // Arrange
        AddAuthorization().SetAuthorized("medlem@fitlife.test");
        _membership.Failure = new MembershipUnavailableException("Membership is not reachable.");
        IRenderedComponent<BecomeMember> cut = Render<BecomeMember>();

        // Act
        SubmitName(cut);

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo(ErrorSentences.Generic));
    }

    [Test]
    public void BecomeMember_WithoutAName_CallsNothing()
    {
        // Arrange
        AddAuthorization();
        IRenderedComponent<BecomeMember> cut = Render<BecomeMember>();
        cut.Find("#email").Change("medlem@fitlife.test");
        cut.Find("#password").Change("hemmelig1");

        // Act
        cut.Find("form").Submit();

        // Assert
        Assert.That(_identity.CreateAccountRequest, Is.Null);
        Assert.That(_membership.Calls, Is.Zero);
    }

    [Test]
    public void BecomeMember_WithoutDevTools_HasNoDeclinedPaymentChoice()
    {
        // Arrange: every environment but compose (#901)
        AddAuthorization();

        // Act
        IRenderedComponent<BecomeMember> cut = Render<BecomeMember>();

        // Assert
        Assert.That(cut.FindAll("#decline-first-payment"), Is.Empty);
    }

    [Test]
    public void BecomeMember_WithDevToolsAndTheDeclinedPaymentChosen_JoinsWithADeclinedCharge()
    {
        // Arrange: compose, where the payment mock can decline (#901)
        _settings["DevTools:Enabled"] = "true";
        AddAuthorization().SetAuthorized("medlem@fitlife.test");
        _membership.Answer = JoinMembershipAnswer.PaymentMissing;
        IRenderedComponent<BecomeMember> cut = Render<BecomeMember>();

        // Act
        Assert.That(cut.Find("label[for=decline-first-payment]").TextContent.Trim(), Is.EqualTo(AccountTexts.DeclineFirstPayment));
        cut.Find("#decline-first-payment").Change(true);
        SubmitName(cut);

        // Assert: the declined join, and the page says the payment is missing
        Assert.That(_membership.DeclinedJoins, Is.EqualTo(1));
        Assert.That(cut.Find("[role=status]").TextContent, Is.EqualTo(ErrorSentences.JoinedButPaymentMissing));
    }

    [Test]
    public void BecomeMember_WithDevToolsAndNothingChosen_JoinsAsUsual()
    {
        // Arrange
        _settings["DevTools:Enabled"] = "true";
        AddAuthorization().SetAuthorized("medlem@fitlife.test");
        IRenderedComponent<BecomeMember> cut = Render<BecomeMember>();

        // Act
        SubmitName(cut);

        // Assert
        Assert.That(_membership.DeclinedJoins, Is.Zero);
        Assert.That(_membership.Calls, Is.EqualTo(1));
    }

    private static void SubmitAll(IRenderedComponent<BecomeMember> cut)
    {
        cut.Find("#name").Change("Mette Medlem");
        cut.Find("#email").Change("medlem@fitlife.test");
        cut.Find("#password").Change("hemmelig1");
        cut.Find("form").Submit();
    }

    private static void SubmitName(IRenderedComponent<BecomeMember> cut)
    {
        cut.Find("#name").Change("Mette Medlem");
        cut.Find("form").Submit();
    }
}
