using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace FitLife.Authentication.Tests;

/// <summary>
/// The one transformer that puts the bearer token in a service's OpenAPI document (#668): the scheme <c>Bearer</c> once, and
/// a security requirement on each operation that needs authorization and isn't <c>[AllowAnonymous]</c>.
/// </summary>
public sealed class BearerSecurityTransformerTests
{
    private static readonly string[] BearerOnly = ["Bearer"];

    [Test]
    public async Task TransformDocument_AnyDocument_AddsTheBearerSchemeForAJwt()
    {
        // Arrange
        var document = new OpenApiDocument();
        using ServiceProvider services = new ServiceCollection().BuildServiceProvider();
        var context = new OpenApiDocumentTransformerContext { DocumentName = "v1", DescriptionGroups = [], ApplicationServices = services };

        // Act
        await new BearerSecurityTransformer().TransformAsync(document, context, CancellationToken.None);

        // Assert
        IOpenApiSecurityScheme? scheme = null;
        document.Components?.SecuritySchemes?.TryGetValue("Bearer", out scheme);
        Assert.That(scheme, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(scheme?.Type, Is.EqualTo(SecuritySchemeType.Http));
            Assert.That(scheme?.Scheme, Is.EqualTo("bearer"));
            Assert.That(scheme?.BearerFormat, Is.EqualTo("JWT"));
            Assert.That(scheme?.Description, Is.EqualTo("The token from POST /api/identity/tokens."));
        });
    }

    [Test]
    public async Task TransformOperation_ThatNeedsAuthorization_RequiresTheBearerScheme()
    {
        // Arrange
        var operation = new OpenApiOperation();

        // Act
        await TransformAsync(operation, new AuthorizeAttribute());

        // Assert
        IEnumerable<string?> schemes = (operation.Security ?? []).SelectMany(requirement => requirement.Keys).Select(scheme => scheme.Reference.Id);
        Assert.That(schemes, Is.EqualTo(BearerOnly));
    }

    [Test]
    public async Task TransformOperation_MarkedAllowAnonymous_RequiresNoToken()
    {
        // Arrange
        var operation = new OpenApiOperation();

        // Act
        await TransformAsync(operation, new AuthorizeAttribute(), new AllowAnonymousAttribute());

        // Assert
        Assert.That(operation.Security, Is.Null.Or.Empty);
    }

    [Test]
    public async Task TransformOperation_WithoutAuthorization_RequiresNoToken()
    {
        // Arrange
        var operation = new OpenApiOperation();

        // Act
        await TransformAsync(operation);

        // Assert
        Assert.That(operation.Security, Is.Null.Or.Empty);
    }

    private static async Task TransformAsync(OpenApiOperation operation, params object[] endpointMetadata)
    {
        var description = new ApiDescription { ActionDescriptor = new ActionDescriptor { EndpointMetadata = endpointMetadata } };
        using ServiceProvider services = new ServiceCollection().BuildServiceProvider();
        var context = new OpenApiOperationTransformerContext
        {
            DocumentName = "v1",
            Description = description,
            ApplicationServices = services,
            Document = new OpenApiDocument(),
        };
        await new BearerSecurityTransformer().TransformAsync(operation, context, CancellationToken.None).ConfigureAwait(false);
    }
}
