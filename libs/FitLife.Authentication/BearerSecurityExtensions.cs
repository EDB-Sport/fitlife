using Microsoft.AspNetCore.OpenApi;

namespace FitLife.Authentication;

/// <summary>Registers the <see cref="BearerSecurityTransformer"/> on a service's OpenAPI document (#668).</summary>
public static class BearerSecurityExtensions
{
    /// <summary>The bearer token in the document: the scheme, and a requirement on each operation that needs a token.</summary>
    /// <param name="options">The options of <c>AddOpenApi</c>.</param>
    /// <returns>The same options.</returns>
    public static OpenApiOptions AddFitLifeBearerSecurity(this OpenApiOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var bearer = new BearerSecurityTransformer();
        options.AddDocumentTransformer(bearer);
        options.AddOperationTransformer(bearer);
        return options;
    }
}
