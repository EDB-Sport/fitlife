using Bunit;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Pages.Account;

namespace MemberPortal.Web.Tests;

/// <summary><c>/bliv-medlem</c> for a member whose ended membership still owes a fee (#1309): pay first, then join again.</summary>
public sealed partial class BecomeMemberTests
{
    [Test]
    public void BecomeMember_WhenTheEndedMembershipOwesAFee_SaysToPayFirst()
    {
        // Arrange: Membership's 409 EndedMembershipOwesFee (Lucas's decision on #1309: option 1)
        AddAuthorization().SetAuthorized("medlem@fitlife.test");
        _membership.Answer = JoinMembershipAnswer.EndedMembershipOwesFee;
        IRenderedComponent<BecomeMember> cut = Render<BecomeMember>();

        // Act
        SubmitName(cut);

        // Assert: the sentence, and the way to the Betal button on the ended membership
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo("Dit tidligere medlemskab skylder stadig betaling. Betal på Mit medlemskab, før du melder dig ind igen."));
            Assert.That(cut.Find("a.pay-first").GetAttribute("href"), Is.EqualTo("/mit-medlemskab"));
        });
    }
}
