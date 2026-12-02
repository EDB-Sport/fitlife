using System.Net;
using MembershipService.Domain;
using MembershipService.PaymentProvider;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace MembershipService.Tests;

/// <summary>
/// The local stack can ask the payment mock for a declined charge (#901): with
/// <see cref="MockResponseNameHandler.ForwardConfigurationKey"/> on, the request's <c>x-mock-response-name</c> goes on to
/// the provider. Off, which is every environment but compose, it never does. Where the mock needs the header to approve
/// a charge, as the Postman Mock Server in Azure does, <c>PaymentProvider:MockResponseName</c> names the example to send
/// when none is forwarded (#762).
/// </summary>
public sealed class MockResponseNameForwardingTests
{
    private const string DefaultNameKey = "PaymentProvider:MockResponseName";

    [Test]
    public async Task Charge_WithForwardingOn_SendsTheRequestsMockResponseName()
    {
        // Arrange
        using var provider = new StubProvider();
        using ServiceProvider services = Services(provider, forward: true, mockResponseName: "charge-declined");

        // Act
        await services.GetRequiredService<IPaymentProvider>().ChargeMembershipFeeAsync(Guid.NewGuid(), 350m, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(provider.MockResponseName, Is.EqualTo("charge-declined"));
    }

    [Test]
    public async Task Charge_WithForwardingOff_SendsNoMockResponseName()
    {
        // Arrange
        using var provider = new StubProvider();
        using ServiceProvider services = Services(provider, forward: false, mockResponseName: "charge-declined");

        // Act
        await services.GetRequiredService<IPaymentProvider>().ChargeMembershipFeeAsync(Guid.NewGuid(), 350m, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(provider.MockResponseName, Is.Null);
    }

    [Test]
    public async Task Charge_WithForwardingOnAndNoHeader_SendsNoMockResponseName()
    {
        // Arrange
        using var provider = new StubProvider();
        using ServiceProvider services = Services(provider, forward: true, mockResponseName: null);

        // Act
        await services.GetRequiredService<IPaymentProvider>().ChargeMembershipFeeAsync(Guid.NewGuid(), 350m, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(provider.MockResponseName, Is.Null);
    }

    [TestCase(false, null, TestName = "Charge_WithADefaultName_SendsIt")]
    [TestCase(false, "charge-declined", TestName = "Charge_WithADefaultNameAndForwardingOff_SendsTheDefault")]
    [TestCase(true, null, TestName = "Charge_WithADefaultNameAndNothingToForward_SendsTheDefault")]
    public async Task Charge_WithADefaultMockResponseName(bool forward, string? requestsName)
    {
        // Arrange
        using var provider = new StubProvider();
        using ServiceProvider services = Services(provider, forward, requestsName, defaultName: "charge-approved");

        // Act
        await services.GetRequiredService<IPaymentProvider>().ChargeMembershipFeeAsync(Guid.NewGuid(), 350m, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(provider.MockResponseName, Is.EqualTo("charge-approved"));
    }

    [Test]
    public async Task Charge_WithADefaultNameOutsideARequest_SendsTheDefault()
    {
        // Arrange: the monthly charge runs with no request to forward from
        using var provider = new StubProvider();
        using ServiceProvider services = Services(provider, forward: false, mockResponseName: null, defaultName: "charge-approved", inRequest: false);

        // Act
        await services.GetRequiredService<IPaymentProvider>().ChargeMembershipFeeAsync(Guid.NewGuid(), 350m, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(provider.MockResponseName, Is.EqualTo("charge-approved"));
    }

    [Test]
    public async Task Charge_WithAForwardedName_SendsItInsteadOfTheDefault()
    {
        // Arrange
        using var provider = new StubProvider();
        using ServiceProvider services = Services(provider, forward: true, mockResponseName: "charge-declined", defaultName: "charge-approved");

        // Act
        await services.GetRequiredService<IPaymentProvider>().ChargeMembershipFeeAsync(Guid.NewGuid(), 350m, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(provider.MockResponseName, Is.EqualTo("charge-declined"));
    }

    private static ServiceProvider Services(
        StubProvider provider, bool forward, string? mockResponseName, string? defaultName = null, bool inRequest = true)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [PaymentProviderClient.BaseUrlConfigurationKey] = "https://payment-provider.test",
                [MockResponseNameHandler.ForwardConfigurationKey] = forward.ToString(),
                [DefaultNameKey] = defaultName,
            })
            .Build();
        var context = new DefaultHttpContext();
        if (mockResponseName is not null)
        {
            context.Request.Headers[MockResponseNameHandler.HeaderName] = mockResponseName;
        }

        var accessor = new HttpContextAccessor();
        if (inRequest)
        {
            accessor.HttpContext = context;
        }

        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddSingleton<IHttpContextAccessor>(accessor);
        services.AddPaymentProvider();
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => provider));
        return services.BuildServiceProvider();
    }

    /// <summary>The payment provider: approves every charge and remembers the mock header it got.</summary>
    private sealed class StubProvider : HttpMessageHandler
    {
        public string? MockResponseName { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Headers.TryGetValues(MockResponseNameHandler.HeaderName, out IEnumerable<string>? values))
            {
                MockResponseName = values.Single();
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent("""{"outcome":"approved"}""") });
        }
    }
}
