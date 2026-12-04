using Bunit;
using MemberPortal.Web.Components.Pages.Membership;

namespace MemberPortal.Web.Tests;

/// <summary>The link to <c>/bliv-medlem</c> on an Afsluttet membership, so the member can join again (#1041).</summary>
public sealed partial class MyMembershipTests
{
    [Test]
    public void MyMembership_WhenEnded_ShowsTheLinkToBlivMedlem()
    {
        // Arrange (#1041): an account whose membership is Afsluttet joins again on /bliv-medlem
        _membership.MyMembership = Membership("Ended");

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(cut.Find("a[href='/bliv-medlem']").TextContent, Is.EqualTo(MembershipTexts.JoinAgain));
    }

    [TestCase("Active")]
    [TestCase("Cancelled")]
    public void MyMembership_WhenNotEnded_ShowsNoLinkToBlivMedlem(string status)
    {
        // Arrange
        _membership.MyMembership = Membership(status);

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(cut.FindAll("a[href='/bliv-medlem']"), Is.Empty);
    }
}
