namespace MembershipService.PaymentProvider;

/// <summary>
/// Names the saved example the payment mock answers a charge with, in <see cref="HeaderName"/>. When
/// <see cref="ForwardConfigurationKey"/> is true (compose only), the incoming request's header goes on to the provider, so
/// the local stack can ask for a declined charge (#901, <c>deploy/compose/README.md</c>, "Mock server"). Otherwise the name
/// in <see cref="DefaultConfigurationKey"/> is sent: Azure sets it, as its mock declines a charge that names no example
/// (#762). With neither, no header is sent.
/// </summary>
/// <param name="configuration">Holds <see cref="ForwardConfigurationKey"/> and <see cref="DefaultConfigurationKey"/>.</param>
/// <param name="httpContextAccessor">The request that leads to the charge.</param>
public sealed class MockResponseNameHandler(IConfiguration configuration, IHttpContextAccessor httpContextAccessor) : DelegatingHandler
{
    /// <summary>The setting that turns forwarding on: compose only.</summary>
    public const string ForwardConfigurationKey = "PaymentProvider:ForwardMockResponseName";

    /// <summary>The setting with the example to ask for when none is forwarded.</summary>
    public const string DefaultConfigurationKey = "PaymentProvider:MockResponseName";

    /// <summary>The header the payment mock picks its saved example by.</summary>
    public const string HeaderName = "x-mock-response-name";

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (MockResponseName() is { Length: > 0 } name)
        {
            request.Headers.TryAddWithoutValidation(HeaderName, name);
        }

        return base.SendAsync(request, cancellationToken);
    }

    // A forwarded name wins over the configured one
    private string? MockResponseName()
    {
        if (configuration.GetValue<bool>(ForwardConfigurationKey)
            && httpContextAccessor.HttpContext?.Request.Headers[HeaderName].ToString() is { Length: > 0 } forwarded)
        {
            return forwarded;
        }

        return configuration[DefaultConfigurationKey];
    }
}
