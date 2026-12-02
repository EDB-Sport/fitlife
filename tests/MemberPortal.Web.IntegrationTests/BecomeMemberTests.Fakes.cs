using System.Net;
using FitLife.Authentication;
using MemberPortal.Web;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Membership;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>The fakes and the portal of <see cref="BecomeMemberTests"/>.</summary>
public sealed partial class BecomeMemberTests
{
    private sealed class FakeIdentity(List<string> calls) : IIdentityClient
    {
        public Task<IReadOnlyList<AccountResponse>> GetAccountsAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This test lists no accounts.");
        }

        public Task GiveTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This test gives no role.");
        }

        public Task<TakeTraenerAnswer> TakeTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This test takes no role.");
        }

        // A new account's token: Identity gives every new account the role Medlem
        public static readonly string AccessToken = Jwt(FitLifeRoles.Medlem);

        public string LogInToken { get; set; } = AccessToken;

        public string? MedlemRoleToken { get; set; }

        public Exception? MedlemRoleFailure { get; set; }

        // An unsigned token with the roles: the portal reads a token's roles, a service checks the signature
        public static string Jwt(params string[] roles)
        {
            var claims = new Dictionary<string, object>(StringComparer.Ordinal) { [FitLifeJwt.AccountIdClaim] = Guid.NewGuid().ToString(), [FitLifeJwt.RoleClaim] = roles };
            return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor { Claims = claims });
        }

        public Task<TokenResponse?> GiveMyMedlemRoleAsync(CancellationToken cancellationToken)
        {
            calls.Add("PUT api/identity/accounts/me/roles/medlem");
            if (MedlemRoleFailure is not null)
            {
                return Task.FromException<TokenResponse?>(MedlemRoleFailure);
            }

            if (MedlemRoleToken is null)
            {
                return Task.FromResult<TokenResponse?>(null);
            }

            return Task.FromResult<TokenResponse?>(new TokenResponse(MedlemRoleToken, ExpiresAt));
        }

        public CreateAccountAnswer CreateAccountAnswer { get; set; } = CreateAccountAnswer.Created;

        public Task<CreateAccountAnswer> CreateAccountAsync(CreateAccountRequest request, CancellationToken cancellationToken)
        {
            calls.Add("POST api/identity/accounts");
            return Task.FromResult(CreateAccountAnswer);
        }

        public Task<TokenResponse?> LogInAsync(LogInRequest request, CancellationToken cancellationToken)
        {
            calls.Add("POST api/identity/tokens");
            return Task.FromResult<TokenResponse?>(new TokenResponse(LogInToken, ExpiresAt));
        }
    }

    private sealed class FakeMembership(List<string> calls) : IMembershipClient
    {
        public Task<Guid?> GetMemberIdAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This test looks up no member.");
        }

        public Exception? Failure { get; set; }

        public JoinMembershipAnswer Answer { get; set; } = JoinMembershipAnswer.Joined;

        public string? AccessToken { get; private set; }

        // Set by a join that succeeded, as Membership would
        private MyMembershipResponse? Membership { get; set; }

        public Task<JoinMembershipAnswer> JoinAsync(string? accessToken, CancellationToken cancellationToken)
        {
            calls.Add("POST api/membership/members");
            AccessToken = accessToken;
            if (Failure is not null)
            {
                return Task.FromException<JoinMembershipAnswer>(Failure);
            }

            if (Answer == JoinMembershipAnswer.Joined)
            {
                Membership = new MyMembershipResponse(Guid.NewGuid(), "Standard", "Active", IsActive: true, new DateOnly(2026, 12, 2));
            }

            return Task.FromResult(Answer);
        }

        public Task<MyMembershipResponse?> GetMyMembershipAsync(CancellationToken cancellationToken)
        {
            calls.Add("GET api/membership/members/me");
            return Task.FromResult(Membership);
        }

        public Task<ClientResult<MyMembershipResponse>> PayAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Becoming a member pays nothing.");
        }

        public Task<ClientResult<MyMembershipResponse>> PauseAsync(PauseRequest request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Becoming a member pauses nothing.");
        }

        public Task<ClientResult<MyMembershipResponse>> EndPauseAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Becoming a member ends no pause.");
        }

        public Task<ClientResult<DateOnly>> CancelAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Becoming a member cancels nothing.");
        }
    }

    /// <summary>A member without reservations: the dashboard after joining.</summary>
    /// <summary>Answers 403 to a token without Medlem, as Booking does, so the dashboard shows which roles the cookie has.</summary>
    private sealed class FakeBooking(IHttpContextAccessor http) : IBookingClient
    {
        public Task<MyReservationsResponse> GetMyReservationsAsync(CancellationToken cancellationToken)
        {
            if (http.HttpContext?.User.IsInRole(FitLifeRoles.Medlem) != true)
            {
                return Task.FromException<MyReservationsResponse>(new BookingForbiddenException("The token has no role Medlem."));
            }

            return Task.FromResult(new MyReservationsResponse([], []));
        }

        public Task<ClientResult<int?>> CancelReservationAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Becoming a member cancels nothing.");
        }

        public Task<ClientResult<int?>> LeaveWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Becoming a member leaves no waitlist.");
        }

        public Task<IReadOnlyList<ClassSessionResponse>> GetClassSessionsAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Becoming a member lists no class sessions.");
        }

        public Task<ClientResult<int?>> ReserveAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Becoming a member reserves nothing.");
        }

        public Task<ClientResult<int?>> JoinWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Becoming a member joins no waitlist.");
        }

        public Task<ClientResult<int?>> ScheduleClassSessionAsync(ScheduleClassSessionRequest request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("A member schedules no class session.");
        }

        public Task<ClientResult<int?>> ChangeStartAsync(Guid classSessionId, DateTimeOffset startsAt, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("A member moves no class session.");
        }

        public Task<ClientResult<int?>> ChangeCapacityAsync(Guid classSessionId, int capacity, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("A member changes no capacity.");
        }

        public Task<ClientResult<int?>> CancelClassSessionAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("A member cancels no class session.");
        }
    }

    private sealed class PortalFactory : WebApplicationFactory<Program>
    {
        private readonly bool _devToolsEnabled;

        // DevTools on puts the status page on the front page, as in compose
        public PortalFactory(bool devToolsEnabled = false)
        {
            _devToolsEnabled = devToolsEnabled;
            Identity = new FakeIdentity(Calls);
            Membership = new FakeMembership(Calls);
        }

        public List<string> Calls { get; } = [];

        public FakeIdentity Identity { get; }

        public FakeMembership Membership { get; }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("DevTools:Enabled", _devToolsEnabled.ToString());
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IIdentityClient>(Identity);
                services.AddSingleton<IMembershipClient>(Membership);
                services.AddSingleton<IBookingClient>(provider => new FakeBooking(provider.GetRequiredService<IHttpContextAccessor>()));
            });
        }
    }
}
