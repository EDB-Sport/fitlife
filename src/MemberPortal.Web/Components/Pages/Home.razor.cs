using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace MemberPortal.Web.Components.Pages;

/// <summary>
/// The front page: the home page, or the member's dashboard (<see cref="Dashboard.MemberDashboard"/>, #735) for someone
/// who is logged in.
/// </summary>
public partial class Home
{
    // Null where no authentication state cascades (a component test without authorization): then nobody is logged in
    [CascadingParameter]
    private Task<AuthenticationState>? AuthenticationState { get; set; }

    private bool IsLoggedIn { get; set; }

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        if (AuthenticationState is not null)
        {
            AuthenticationState state = await AuthenticationState.ConfigureAwait(false);
            IsLoggedIn = state.User.Identity?.IsAuthenticated == true;
        }
    }
}
