using Bunit;
using MemberPortal.Web.Components.Layout;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace MemberPortal.Web.Tests;

/// <summary>The layout's landmarks, its skip link and its error banner (#731).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class MainLayoutTests : BunitContext
{
    public MainLayoutTests()
    {
        Services.AddSingleton<AntiforgeryStateProvider>(new FakeAntiforgery());
    }

    [Test]
    public void MainLayout_HasAMainLandmarkAndASkipLink()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<MainLayout> cut = Render<MainLayout>();

        // Assert
        Assert.That(cut.FindAll("main#main"), Is.Not.Empty);
        Assert.That(cut.Find("main#main").GetAttribute("tabindex"), Is.EqualTo("-1"));
        Assert.That(cut.Find("a[href='#main']").TextContent.Trim(), Is.EqualTo("Spring til indhold"));
    }

    [Test]
    public void MainLayout_ErrorBannerIsInDanish()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<MainLayout> cut = Render<MainLayout>();

        // Assert
        Assert.That(cut.Find("#blazor-error-ui").TextContent, Does.Contain("Der skete en uventet fejl."));
        Assert.That(cut.Markup, Does.Not.Contain("An unhandled error has occurred."));
    }

    private sealed class FakeAntiforgery : AntiforgeryStateProvider
    {
        public override AntiforgeryRequestToken GetAntiforgeryToken()
        {
            return new AntiforgeryRequestToken("antiforgery-test-value", "__RequestVerificationToken");
        }
    }
}
