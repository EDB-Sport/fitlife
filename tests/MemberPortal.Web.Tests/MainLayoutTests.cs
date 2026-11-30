using System.Diagnostics.CodeAnalysis;
using Bunit;
using MemberPortal.Web.Components.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace MemberPortal.Web.Tests;

/// <summary>The layout's landmarks, its skip link, its error banner (#731) and its error boundary (#773).</summary>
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

    [Test]
    public void MainLayout_WhenAPageThrows_ShowsTheDanishSentenceAndNotTheException()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<MainLayout> cut = Render<MainLayout>(parameters => parameters.Add(p => p.Body, BrokenPage()));

        // Assert: the one sentence, in the Alert style, and nothing from the exception
        Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo(ErrorSentences.PageFailed));
        Assert.That(cut.Find("[role=alert]").GetAttribute("class"), Does.Contain("alert-danger"));
        Assert.That(cut.Markup, Does.Not.Contain("Test page failed.").And.Not.Contain(nameof(InvalidOperationException)));
    }

    [Test]
    public void MainLayout_WhenAPageThrows_StillShowsTheNavigationAndTheMain()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<MainLayout> cut = Render<MainLayout>(parameters => parameters.Add(p => p.Body, BrokenPage()));

        // Assert: the rest of the layout is still there
        Assert.That(cut.FindAll("nav.nav"), Is.Not.Empty);
        Assert.That(cut.FindAll("main#main article.content"), Is.Not.Empty);
    }

    private static RenderFragment BrokenPage()
    {
        return builder =>
        {
            builder.OpenComponent<BrokenPageComponent>(0);
            builder.CloseComponent();
        };
    }

    private sealed class FakeAntiforgery : AntiforgeryStateProvider
    {
        public override AntiforgeryRequestToken GetAntiforgeryToken()
        {
            return new AntiforgeryRequestToken("antiforgery-test-value", "__RequestVerificationToken");
        }
    }

    /// <summary>A page whose component throws while it initializes (#773).</summary>
    [SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "#773: the test renderer instantiates it from the render tree.")]
    private sealed class BrokenPageComponent : ComponentBase
    {
        /// <inheritdoc />
        protected override void OnInitialized()
        {
            throw new InvalidOperationException("Test page failed.");
        }
    }
}
