using System.Reflection;
using AngleSharp.Dom;
using Bunit;
using FitLife.Authentication;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Clients.Notification;
using MemberPortal.Web.Clients.Training;
using MemberPortal.Web.Components.Pages;
using MemberPortal.Web.DevTools;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// One <c>h1</c> per page and no skipped heading level (#1122): a screen reader's heading list must not jump from 1 to 5.
/// The guard renders every page (a component with a route) with the fake clients, so a new page can't skip a level unnoticed.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class HeadingLevelTests : BunitContext
{
    private static readonly int[] FrontPageLevels = [1, 2, 2];

    public HeadingLevelTests()
    {
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        Services.AddSingleton<IIdentityClient>(new FakeIdentityClient((TokenResponse?)null));
        Services.AddSingleton<IAccountPasswordClient>(new FakeAccountPasswordClient());
        Services.AddSingleton<IPasswordResetClient>(new FakePasswordResetClient());
        Services.AddSingleton<IBookingClient>(new FakeBookingClient());
        Services.AddSingleton<IMyClassSessionsClient>(new FakeMyClassSessionsClient());
        Services.AddSingleton<IOtherMembersClient>(new FakeOtherMembersClient());
        Services.AddSingleton<ITrainingClient>(new FakeTrainingClient());
        Services.AddSingleton<IMembershipClient>(new FakeMembershipClient());
        Services.AddSingleton<INameVisibilityClient>(new FakeNameVisibilityClient());
        Services.AddSingleton<INotificationClient>(new FakeNotificationClient());
        Services.AddSingleton<IServiceStatusReader>(new FakeServiceStatusReader());
        Services.AddSingleton<IQueueStatusReader>(new FakeQueueStatusReader());
        Services.AddFeatureStatusReader();
        Services.AddSingleton(TimeProvider.System);
    }

    // Each page twice: logged out, and as an Admin who has every role, so a page behind AuthorizeView shows its headings
    private static IEnumerable<TestCaseData> Pages()
    {
        return typeof(Home).Assembly.GetTypes()
            .Where(type => typeof(IComponent).IsAssignableFrom(type) && type.GetCustomAttributes<RouteAttribute>().Any())
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .SelectMany(type => new[] { new TestCaseData(type, false), new TestCaseData(type, true) });
    }

    [Test]
    public void Home_WhenLoggedOut_HeadingsGoOneTwoTwo()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<Home> cut = Render<Home>();

        // Assert
        Assert.That(Levels(cut.FindAll("h1, h2, h3, h4, h5, h6")), Is.EqualTo(FrontPageLevels));
    }

    [TestCaseSource(nameof(Pages))]
    public void Page_HasAtMostOneH1AndSkipsNoHeadingLevel(Type page, bool asAdmin)
    {
        // Arrange
        if (!asAdmin)
        {
            AddAuthorization();
        }
        else
        {
            AddAuthorization().SetAuthorized("admin@fitlife.test")
                .SetRoles(FitLifeRoles.Medlem, FitLifeRoles.Traener, FitLifeRoles.Admin)
                .SetPolicies(FitLifePolicies.Medlem, FitLifePolicies.TraenerOrAdmin, FitLifePolicies.Admin);
        }

        // Act
        IRenderedComponent<DynamicComponent> cut = Render<DynamicComponent>(parameters => parameters.Add(component => component.Type, page));

        // Assert
        List<int> levels = Levels(cut.FindAll("h1, h2, h3, h4, h5, h6"));
        Assert.Multiple(() =>
        {
            // Logged out, a page behind AuthorizeView shows no heading at all; as an Admin every page shows its h1
            Assert.That(levels.Count(level => level == 1), asAdmin ? Is.EqualTo(1) : Is.AtMost(1), $"{page.Name}: one h1, headings {string.Join(", ", levels)}");
            Assert.That(SkippedLevels(levels), Is.Empty, $"{page.Name}: headings {string.Join(", ", levels)}");
        });
    }

    private static List<int> Levels(IEnumerable<IElement> headings)
    {
        return [.. headings.Select(heading => heading.LocalName[1] - '0')];
    }

    // Each heading that is more than one level below the one before it, e.g. an h5 straight after an h1
    private static List<int> SkippedLevels(List<int> levels)
    {
        return [.. levels.Where((level, index) => level > (index == 0 ? 1 : levels[index - 1] + 1))];
    }
}
