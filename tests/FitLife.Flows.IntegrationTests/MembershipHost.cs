extern alias membership;

using membership::MembershipService.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FitLife.Flows.IntegrationTests;

/// <summary>
/// MembershipService on the flow tests' containers (#700). Only the payment provider is faked: it accepts every charge, as the
/// provider is outside FitLife.
/// </summary>
internal sealed class MembershipHost : WebApplicationFactory<membership::Program>
{
    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseContainers($"membership-{Guid.NewGuid():N}");
        builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<IPaymentProvider>(new AcceptingPaymentProvider())));
    }

    private sealed class AcceptingPaymentProvider : IPaymentProvider
    {
        public Task<bool> ChargeMembershipFeeAsync(Guid memberId, decimal amountDkk, CancellationToken cancellationToken)
        {
            return Task.FromResult(true);
        }
    }
}
