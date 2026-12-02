extern alias membership;

using DotNet.Testcontainers.Containers;
using membership::MembershipService.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FitLife.Flows.IntegrationTests;

/// <summary>MembershipService on the flow tests' containers. Only the payment provider is faked: it accepts every charge.</summary>
internal sealed class MembershipHost : WebApplicationFactory<membership::Program>
{
    private const string User = "membership-svc";
    private const string Password = "membership-test-password";

    private readonly string _database = $"membership-{Guid.NewGuid():N}";

    /// <summary>
    /// Creates the service's user in its own database, as compose does: Membership signs in there (an empty
    /// <c>MongoDb:AuthSource</c>, #1075), and the container only has its root user. Call it before the first request.
    /// </summary>
    /// <returns>A task that completes when the user exists.</returns>
    public async Task CreateDatabaseUserAsync()
    {
        ExecResult result = await FlowInfrastructure.MongoDb.ExecScriptAsync(
            $"db.getSiblingDB('{_database}').createUser({{ user: '{User}', pwd: '{Password}', roles: [{{ role: 'readWrite', db: '{_database}' }}] }})")
            .ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"Found no {User} user after the create script: {result.Stderr}");
        }
    }

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseContainers(_database);
        builder.UseSetting("MongoDb:Username", User);
        builder.UseSetting("MongoDb:Password", Password);
        builder.UseSetting("MongoDb:AuthSource", string.Empty); // the user above, not UseContainers' admin (#1075)

        // The payment provider is outside FitLife; its mock is tested in Postman (#174)
        builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<IPaymentProvider>(new AcceptingPaymentProvider())));
    }

    private sealed class AcceptingPaymentProvider : IPaymentProvider
    {
        public Task<bool> ChargeMembershipFeeAsync(Guid memberId, decimal amountDkk, CancellationToken cancellationToken)
        {
            return Task.FromResult(true);
        }
    }
}
