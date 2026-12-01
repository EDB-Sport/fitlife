namespace MembershipService.PaymentProvider;

/// <summary>
/// Lets the local stack ask the payment mock for a declined charge (#901): when <see cref="ForwardConfigurationKey"/> is
/// true, the incoming request's <see cref="HeaderName"/> goes on to the provider, which picks its saved example by it
/// (<c>deploy/compose/README.md</c>, "Mock server"). Only compose sets it; everywhere else the header is never sent.
/// </summary>
/// <param name="configuration">Holds <see cref="ForwardConfigurationKey"/>.</param>
/// <param name="httpContextAccessor">The request that leads to the charge.</param>
public sealed class MockResponseNameHandler(IConfiguration configuration, IHttpContextAccessor httpContextAccessor) : DelegatingHandler
{
    /// <summary>The setting that turns forwarding on: compose only.</summary>
    public const string ForwardConfigurationKey = "PaymentProvider:ForwardMockResponseName";

    /// <summary>The header the payment mock picks its saved example by.</summary>
    public const string HeaderName = "x-mock-response-name";

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (configuration.GetValue<bool>(ForwardConfigurationKey)
            && httpContextAccessor.HttpContext?.Request.Headers[HeaderName].ToString() is { Length: > 0 } name)
        {
            request.Headers.TryAddWithoutValidation(HeaderName, name);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
