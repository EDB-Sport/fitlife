using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace FitLife.AspNetCore.Testing;

/// <summary>
/// The closed-by-default case every service shares (#368, #369): an endpoint with no authorization metadata needs a
/// token, so a new endpoint can't be left open by mistake. A service's <c>ClosedByDefaultTests</c> derives from this
/// base and supplies its app and its token (#1072).
/// </summary>
/// <typeparam name="TProgram">The service's entry point.</typeparam>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "#1072: the services keep the test names they had before the base class, and test names are sentences (tests/README.md).")]
public abstract class ClosedByDefaultTestsBase<TProgram>
    where TProgram : class
{
    private const string NewEndpoint = "/test/endpoint-without-authorization";

    /// <summary>Creates the service's app with the setup its tests need, e.g. <c>new WebApplicationFactory&lt;Program&gt;()</c>.</summary>
    /// <returns>The factory that starts the service; the test disposes it.</returns>
    protected abstract WebApplicationFactory<TProgram> CreateApp();

    /// <summary>A valid token for the service, e.g. <c>TestTokens.For(Guid.NewGuid())</c>.</summary>
    protected abstract string Token { get; }

    /// <summary>An endpoint with no authorization metadata needs a token, so a new endpoint can't be left open by mistake.</summary>
    [Test]
    public async Task NewEndpoint_WithoutAuthorization_IsClosedByDefault()
    {
        // Arrange
        using WebApplicationFactory<TProgram> app = CreateApp();
        using WebApplicationFactory<TProgram> factory = WithNewEndpoint(app);
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri(NewEndpoint, UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    /// <summary>The same endpoint answers through the app's own authorization pipeline when the request has a token.</summary>
    [Test]
    public async Task NewEndpoint_WithAToken_IsAnswered()
    {
        // Arrange
        using WebApplicationFactory<TProgram> app = CreateApp();
        using WebApplicationFactory<TProgram> factory = WithNewEndpoint(app);
        using HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri(NewEndpoint, UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    /// <summary>
    /// The app with one more endpoint that has no authorization metadata, as a new endpoint would be.
    /// A startup filter maps it ahead of the app's own pipeline, with the app's own authorization services.
    /// </summary>
    /// <param name="app">The service's app.</param>
    /// <returns>The app with the endpoint added.</returns>
    private static WebApplicationFactory<TProgram> WithNewEndpoint(WebApplicationFactory<TProgram> app)
    {
        return app.WithWebHostBuilder(AddNewEndpoint);
    }

    private static void AddNewEndpoint(IWebHostBuilder builder)
    {
        builder.ConfigureTestServices(AddNewEndpointFilter);
    }

    private static void AddNewEndpointFilter(IServiceCollection services)
    {
        services.AddSingleton<IStartupFilter>(new NewEndpointFilter());
    }

    private sealed class NewEndpointFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app =>
            {
                app.UseRouting();
                app.UseAuthentication();
                app.UseAuthorization();
                app.UseEndpoints(MapNewEndpoint);
                next(app);
            };
        }

        private static void MapNewEndpoint(IEndpointRouteBuilder endpoints)
        {
            endpoints.MapGet(NewEndpoint, Answer);
        }

        private static IResult Answer()
        {
            return Results.Ok();
        }
    }
}
