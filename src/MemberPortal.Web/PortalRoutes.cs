namespace MemberPortal.Web;

/// <summary>
/// The portal's routes in one place (issue #713). When <c>DevTools:Enabled</c> is on, the front page is
/// rewritten to <see cref="Status"/>; moving the status page off the front page is deleting that rewrite.
/// </summary>
public static class PortalRoutes
{
    /// <summary>The front page: the home page, or the status page when the setting is on.</summary>
    public const string FrontPage = "/";

    /// <summary>The status page: the dev front page when the setting is on, and 404 when it is off.</summary>
    public const string Status = "/status";

    /// <summary>The smoke collection's HTML report, linked from the status page (#724). Under <see cref="Status"/>.</summary>
    public const string NewmanReport = Status + "/newman-rapport";

    /// <summary>
    /// The logged-in member's dashboard on its own route (#735). The front page shows the same dashboard to a logged-in
    /// person; this route is how it is reached when the status page owns the front page (DevTools, decision O17).
    /// </summary>
    public const string Dashboard = "/overblik";

    /// <summary>A logged-in person changes their own password (#1195). Any role.</summary>
    public const string ChangeSecret = "/skift-adgangskode";

    /// <summary>The Admin page: every account, and give or take the role Træner (#741). Admin only.</summary>
    public const string AdminAccounts = "/admin/konti";

    /// <summary>
    /// Where the cookie sends a logged-in person who lacks the page's role, such as a Medlem on a staff page (#896).
    /// </summary>
    public const string AccessDenied = "/ingen-adgang";

    /// <summary>The member's own page: their reservations and waitlist entries (#1104).</summary>
    public const string MyHold = "/mine-hold";

    /// <summary>The member's own page's address before #1104; it redirects to <see cref="MyHold"/>, so old links work.</summary>
    public const string MyHoldBefore = "/mine-bookinger";

    /// <summary>The member's own PT-forløb with their træningsdata and helbredsdata (#1331, #1114).</summary>
    public const string MyTrainingPrograms = "/mine-pt-forloeb";

    /// <summary>Downloads the member's export of all their træningsdata and helbredsdata as a file (#1114).</summary>
    public const string MyTrainingDataExport = MyTrainingPrograms + "/eksport";
}
