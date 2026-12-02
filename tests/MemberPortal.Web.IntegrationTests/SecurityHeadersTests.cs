using System.Net;
using MemberPortal.Web.Clients.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>
/// Every answer from the portal, pages and error answers alike, carries the headers against clickjacking and
/// MIME sniffing (#1036).
/// </summary>
[TestFixture]
public sealed class SecurityHeadersTests
{
    private const string FailingPath = "/test-only/throws";

    private static readonly (string Name, string Value)[] ExpectedHeaders =
    [
        ("Content-Security-Policy", "frame-ancestors 'none'"),
        ("X-Frame-Options", "DENY"),
        ("X-Content-Type-Options", "nosniff"),
        ("Referrer-Policy", "strict-origin-when-cross-origin"),
    ];

    [TestCase("/", HttpStatusCode.OK)]
    [TestCase("/log-ind", HttpStatusCode.OK)]
    [TestCase("/findes-ikke", HttpStatusCode.NotFound)]
    [TestCase("/status", HttpStatusCode.NotFound)] // the DevTools guard answers 404 before routing (#713)
    [TestCase(FailingPath, HttpStatusCode.InternalServerError)] // the error page
    public async Task Answer_InProduction_CarriesTheSecurityHeaders(string path, HttpStatusCode expectedStatus)
    {
        // Arrange
        using PortalFactory factory = new();
        using HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri(path, UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(expectedStatus));
        Assert.Multiple(() =>
        {
            foreach ((string name, string value) in ExpectedHeaders)
            {
                Assert.That(response.Headers.TryGetValues(name, out IEnumerable<string>? values) ? values : [], Is.EqualTo(new[] { value }), name);
            }
        });
    }

    private sealed class PortalFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.UseSetting(IdentityClient.BaseUrlConfigurationKey, "http://gateway.fitlife.test"); // /log-ind makes an Identity client; nothing is called
            builder.ConfigureServices(services => services.AddSingleton<IStartupFilter>(new ThrowingPathFilter()));
        }
    }

    // Runs after the app's own pipeline, so the exception passes through UseExceptionHandler like any other
    private sealed class ThrowingPathFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app =>
            {
                next(app);
                app.Use((HttpContext context, RequestDelegate _) =>
                {
                    if (context.Request.Path == FailingPath)
                    {
                        throw new InvalidOperationException("Thrown on purpose by the test.");
                    }

                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return Task.CompletedTask;
                });
            };
        }
    }
}
