using System.Net;
using System.Text.RegularExpressions;
using FitLife.Authentication;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Components.Pages;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>The fakes of <see cref="StaffClassSessionsTests"/>.</summary>
public sealed partial class StaffClassSessionsTests
{
    /// <summary>Identity: logs anybody in with a token that carries <see cref="Role"/>, as Identity's does.</summary>
    private sealed class FakeIdentity : IIdentityClient
    {
        public string Role { get; set; } = FitLifeRoles.Medlem;

        public Task<CreateAccountAnswer> CreateAccountAsync(CreateAccountRequest request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The staff page creates no account.");
        }

        public Task<TokenResponse?> LogInAsync(LogInRequest request, CancellationToken cancellationToken)
        {
            var claims = new Dictionary<string, object>(StringComparer.Ordinal) { [FitLifeJwt.AccountIdClaim] = Guid.NewGuid().ToString(), [FitLifeJwt.RoleClaim] = new[] { Role } };
            string token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor { Claims = claims });
            return Task.FromResult<TokenResponse?>(new TokenResponse(token, new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero)));
        }

        public Task<IReadOnlyList<AccountResponse>> GetAccountsAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The staff page lists no accounts.");
        }

        public Task<TokenResponse?> GiveMyMedlemRoleAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This test gives no role Medlem.");
        }

        public Task GiveTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The staff page gives no role.");
        }

        public Task<TakeTraenerAnswer> TakeTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The staff page takes no role.");
        }
    }

    /// <summary>Two class sessions; every staff change is accepted and remembered.</summary>
    private sealed class FakeBooking : IBookingClient
    {
        public int Calls { get; private set; }

        public List<(Guid ClassSessionId, DateTimeOffset StartsAt)> Moved { get; } = [];

        public List<Guid> Cancelled { get; } = [];

        public List<ScheduleClassSessionRequest> Scheduled { get; } = [];

        public Task<IReadOnlyList<ClassSessionResponse>> GetClassSessionsAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<IReadOnlyList<ClassSessionResponse>>([First, Second]);
        }

        public Task<ClientResult<int?>> ReserveAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Staff reserve no seat here.");
        }

        public Task<ClientResult<int?>> JoinWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Staff join no waitlist here.");
        }

        public Task<ClientResult<int?>> ScheduleClassSessionAsync(ScheduleClassSessionRequest request, CancellationToken cancellationToken)
        {
            Scheduled.Add(request);
            return Task.FromResult(ClientResult.Ok<int?>(null));
        }

        public Task<ClientResult<int?>> ChangeStartAsync(Guid classSessionId, DateTimeOffset startsAt, CancellationToken cancellationToken)
        {
            Moved.Add((classSessionId, startsAt));
            return Task.FromResult(ClientResult.Ok<int?>(null));
        }

        public List<(Guid ClassSessionId, int Capacity)> CapacityChanges { get; } = [];

        public Task<ClientResult<int?>> ChangeCapacityAsync(Guid classSessionId, int capacity, CancellationToken cancellationToken)
        {
            CapacityChanges.Add((classSessionId, capacity));
            return Task.FromResult(ClientResult.Ok<int?>(null));
        }

        public Task<ClientResult<int?>> CancelClassSessionAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            Cancelled.Add(classSessionId);
            return Task.FromResult(ClientResult.Ok<int?>(null));
        }

        public Task<MyReservationsResponse> GetMyReservationsAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Only /personale/hold is under test.");
        }

        public Task<ClientResult<int?>> CancelReservationAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Only /personale/hold is under test.");
        }

        public Task<ClientResult<int?>> LeaveWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Only /personale/hold is under test.");
        }
    }
}
