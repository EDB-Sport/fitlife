using System.Diagnostics.CodeAnalysis;
using FitLife.Contracts.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using NUnit.Framework;

namespace FitLife.AspNetCore.Testing;

/// <summary>
/// The access-table case every service shares: the service's rows in docs/domain/ACCESS.md match its real endpoints
/// (#489), and its OpenAPI document lists the refusals they give (#784). A service's <c>AccessTableTests</c> derives
/// from this base and supplies its name and its app (#1072).
/// </summary>
/// <typeparam name="TProgram">The service's entry point.</typeparam>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "#1072: the services keep the test names they had before the base class, and test names are sentences (tests/README.md).")]
public abstract class AccessTableTestsBase<TProgram>
    where TProgram : class
{
    /// <summary>The service's name, as its rows in docs/domain/ACCESS.md write it, e.g. <c>BookingService</c>.</summary>
    protected abstract string ServiceName { get; }

    /// <summary>Creates the service's app with the setup its tests need, e.g. <c>new WebApplicationFactory&lt;Program&gt;()</c>.</summary>
    /// <returns>The factory that starts the service; the test disposes it.</returns>
    protected abstract WebApplicationFactory<TProgram> CreateApp();

    /// <summary>The service's rows in docs/domain/ACCESS.md match its real endpoints (#489).</summary>
    [Test]
    public async Task AccessRows_MatchTheEndpoints()
    {
        // Arrange
        using WebApplicationFactory<TProgram> factory = CreateApp();

        // Act
        IReadOnlyList<string> differences = await AccessTable.CompareAsync(ServiceName, factory.Services).ConfigureAwait(false);

        // Assert
        Assert.That(differences, Is.Empty);
    }

    /// <summary>The OpenAPI document of an operation that needs a token lists the refusals its row gives (#784).</summary>
    [Test]
    public async Task OpenApiDocument_OfAnOperationThatNeedsAToken_ListsItsRefusals()
    {
        // Arrange
        using WebApplicationFactory<TProgram> app = CreateApp();
        using WebApplicationFactory<TProgram> factory = app.WithWebHostBuilder(host => host.UseEnvironment("Development"));
        using HttpClient client = factory.CreateClient();

        // Act
        IReadOnlyList<string> missing = await AccessTable.UndocumentedRefusalsAsync(ServiceName, client).ConfigureAwait(false);

        // Assert
        Assert.That(missing, Is.Empty, string.Join('\n', missing));
    }
}
