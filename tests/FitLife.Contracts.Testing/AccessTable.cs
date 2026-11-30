using System.Text.Json;
using System.Text.RegularExpressions;
using FitLife.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace FitLife.Contracts.Testing;

/// <summary>
/// Compares a service's rows in <c>docs/domain/ACCESS.md</c> with the service's real endpoints (#489):
/// route, HTTP method, Authorize roles and policies, and AllowAnonymous, read from the endpoint metadata in-process.
/// Rows marked "(planned)" and rows without an HTTP method (pages, <c>/mcp</c>) are skipped. <c>/health</c>, the
/// OpenAPI document and Scalar have their own shared rows, so their endpoints and rows are skipped too.
/// Every row of the table, whatever its service, must also give Admin what it gives Træner (#738).
/// </summary>
public static partial class AccessTable
{
    private const string Yes = "yes";
    private const string No = "–";
    private static readonly string[] Roles = [FitLifeRoles.Medlem, FitLifeRoles.Traener, FitLifeRoles.Admin];
    private static readonly string[] SharedRowPaths = ["/health", "/openapi", "/scalar"];

    /// <summary>Compares the service's rows in the repo's <c>docs/domain/ACCESS.md</c> with the app's endpoints.</summary>
    /// <param name="service">The Service column of the rows, e.g. <c>BookingService</c>.</param>
    /// <param name="services">The app's services, which hold its endpoints and authorization policies.</param>
    /// <returns>One line per difference; empty when the rows match the endpoints.</returns>
    public static async Task<IReadOnlyList<string>> CompareAsync(string service, IServiceProvider services)
    {
        string accessMarkdown = await ReadAccessMarkdownAsync().ConfigureAwait(false);
        return await CompareAsync(service, accessMarkdown, services).ConfigureAwait(false);
    }

    /// <summary>Compares the service's rows in <paramref name="accessMarkdown"/> with the app's endpoints.</summary>
    /// <param name="service">The Service column of the rows, e.g. <c>BookingService</c>.</param>
    /// <param name="accessMarkdown">The text of <c>docs/domain/ACCESS.md</c>.</param>
    /// <param name="services">The app's services, which hold its endpoints and authorization policies.</param>
    /// <returns>One line per difference; empty when the rows match the endpoints.</returns>
    public static Task<IReadOnlyList<string>> CompareAsync(string service, string accessMarkdown, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return CompareAsync(
            service,
            accessMarkdown,
            services.GetRequiredService<EndpointDataSource>().Endpoints,
            services.GetRequiredService<IAuthorizationPolicyProvider>());
    }

    /// <summary>Compares the service's rows in <paramref name="accessMarkdown"/> with <paramref name="endpoints"/>.</summary>
    /// <param name="service">The Service column of the rows, e.g. <c>BookingService</c>.</param>
    /// <param name="accessMarkdown">The text of <c>docs/domain/ACCESS.md</c>.</param>
    /// <param name="endpoints">The app's endpoints.</param>
    /// <param name="policies">The app's authorization policies, which give the roles behind a policy name.</param>
    /// <returns>One line per difference; empty when the rows match the endpoints and no row leaves Admin out.</returns>
    public static async Task<IReadOnlyList<string>> CompareAsync(
        string service, string accessMarkdown, IEnumerable<Endpoint> endpoints, IAuthorizationPolicyProvider policies)
    {
        ArgumentNullException.ThrowIfNull(accessMarkdown);
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(policies);

        List<Row> rows = [.. RowsOf(service, accessMarkdown)];
        Dictionary<string, string> actualEndpoints = await ReadEndpointsAsync(endpoints, policies).ConfigureAwait(false);
        List<string> differences = [.. RowsWithoutAdmin(accessMarkdown)];

        foreach (Row row in rows.Where(row => !row.Planned))
        {
            if (!actualEndpoints.TryGetValue(row.Endpoint, out string? actual))
            {
                differences.Add($"{row.Endpoint}: ACCESS.md has a row, but {service} has no such endpoint. Mark the row (planned) or remove it");
            }
            else if (!string.Equals(row.Cells, actual, StringComparison.Ordinal))
            {
                differences.Add($"{row.Endpoint}: ACCESS.md says Open | Medlem | Træner | Admin = {row.Cells}, the endpoint metadata says {actual}");
            }
        }

        HashSet<string> builtRows = [.. rows.Where(row => !row.Planned).Select(row => row.Endpoint)];
        HashSet<string> plannedRows = [.. rows.Where(row => row.Planned).Select(row => row.Endpoint)];
        foreach (string endpoint in actualEndpoints.Keys.Where(endpoint => !builtRows.Contains(endpoint)).Order(StringComparer.Ordinal))
        {
            differences.Add(plannedRows.Contains(endpoint)
                ? $"{endpoint}: the endpoint exists, but its row in ACCESS.md is still marked (planned)"
                : $"{endpoint}: {service} has this endpoint, but ACCESS.md has no row for it");
        }

        return differences;
    }

    /// <summary>
    /// The refusals the service's rows give that its OpenAPI contract doesn't list (#784): 401 for an operation that needs
    /// a token, and 403 too when a role cell shuts a role out. Rows marked "(planned)" and the shared paths are skipped.
    /// </summary>
    /// <param name="service">The Service column of the rows, e.g. <c>BookingService</c>.</param>
    /// <param name="accessMarkdown">The text of <c>docs/domain/ACCESS.md</c>.</param>
    /// <param name="openApiJson">The text of the service's contract in <c>contracts/openapi/</c>.</param>
    /// <returns>One line per missing response, with service, method and path; empty when the contract lists them all.</returns>
    public static IReadOnlyList<string> UndocumentedRefusals(string service, string accessMarkdown, string openApiJson)
    {
        ArgumentNullException.ThrowIfNull(accessMarkdown);
        ArgumentNullException.ThrowIfNull(openApiJson);

        Dictionary<string, HashSet<string>> operations = ReadResponses(openApiJson);
        List<string> missing = [];
        foreach (Row row in RowsOf(service, accessMarkdown).Where(row => !row.Planned))
        {
            string[] cells = row.Cells.Split(" | ");
            if (string.Equals(cells[0], Yes, StringComparison.Ordinal))
            {
                continue;
            }

            // A row without its operation is reported too, so a path that doesn't match can't pass unchecked
            if (!operations.TryGetValue(row.Endpoint, out HashSet<string>? documented))
            {
                missing.Add($"{service} {row.Endpoint}: needs a token, but the contract has no such operation");
                continue;
            }

            // The first cell is Open; the rest are the role cells
            List<string> needed = ["401"];
            if (cells.Skip(1).Contains(No, StringComparer.Ordinal))
            {
                needed.Add("403");
            }

            missing.AddRange(needed.Where(status => !documented.Contains(status))
                .Select(status => $"{service} {row.Endpoint}: the contract doesn't list {status}"));
        }

        return missing;
    }

    /// <summary>
    /// The refusals the service's rows in the repo's <c>docs/domain/ACCESS.md</c> give that the running service's OpenAPI
    /// document doesn't list (#784), so the check follows the code and not the committed contract.
    /// </summary>
    /// <param name="service">The Service column of the rows, e.g. <c>BookingService</c>.</param>
    /// <param name="client">A client of the service in Development, where <c>/openapi/v1.json</c> exists.</param>
    /// <returns>One line per missing response, with service, method and path; empty when the document lists them all.</returns>
    public static async Task<IReadOnlyList<string>> UndocumentedRefusalsAsync(string service, HttpClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        string accessMarkdown = await ReadAccessMarkdownAsync().ConfigureAwait(false);
        string document = await client.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative)).ConfigureAwait(false);
        return UndocumentedRefusals(service, accessMarkdown, document);
    }

    private static Task<string> ReadAccessMarkdownAsync()
    {
        return File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "docs", "domain", "ACCESS.md"));
    }

    private static IEnumerable<Row> RowsOf(string service, string accessMarkdown)
    {
        return ReadRows(accessMarkdown).Where(row => string.Equals(row.Service, service, StringComparison.Ordinal) && !IsSharedPath(row.Endpoint[(row.Endpoint.IndexOf(' ', StringComparison.Ordinal) + 1)..]));
    }

    /// <summary>The response codes of each operation in an OpenAPI document, by "METHOD /path" as the rows are keyed.</summary>
    private static Dictionary<string, HashSet<string>> ReadResponses(string openApiJson)
    {
        using var contract = JsonDocument.Parse(openApiJson);
        Dictionary<string, HashSet<string>> operations = new(StringComparer.Ordinal);
        foreach (JsonProperty path in contract.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (JsonProperty method in path.Value.EnumerateObject())
            {
                if (method.Value.TryGetProperty("responses", out JsonElement responses))
                {
                    operations[$"{method.Name.ToUpperInvariant()} {NormalisePath(path.Name)}"] =
                        [.. responses.EnumerateObject().Select(response => response.Name)];
                }
            }
        }

        return operations;
    }

    /// <summary>
    /// <c>/health</c>, the OpenAPI document and Scalar: skipped on both sides, so a service's own row such as
    /// <c>GET /health/live</c> (#697) doesn't count as a row without an endpoint.
    /// </summary>
    private static bool IsSharedPath(string path)
    {
        return SharedRowPaths.Any(shared => path.StartsWith(shared, StringComparison.Ordinal));
    }

    /// <summary>
    /// Admin may do everything Træner may (ADR 009). Reads every row, also pages, <c>/mcp</c> and "(planned)" ones.
    /// </summary>
    private static IEnumerable<string> RowsWithoutAdmin(string accessMarkdown)
    {
        return ReadCells(accessMarkdown)
            .Where(cells => string.Equals(cells[4], Yes, StringComparison.Ordinal) && !string.Equals(cells[5], Yes, StringComparison.Ordinal))
            .Select(cells => $"{cells[0]}: ACCESS.md says Træner = {Yes} but Admin = {cells[5]}. Admin may do everything Træner may, so allow both");
    }

    /// <summary>The cells of each table line: endpoint, service, Open, Medlem, Træner, Admin and issue.</summary>
    private static IEnumerable<string[]> ReadCells(string accessMarkdown)
    {
        return accessMarkdown.Split('\n')
            .Select(line => line.Trim().Trim('|').Split('|').Select(cell => cell.Trim()).ToArray())
            .Where(cells => cells.Length >= 6);
    }

    private static IEnumerable<Row> ReadRows(string accessMarkdown)
    {
        foreach (string[] cells in ReadCells(accessMarkdown))
        {
            Match endpoint = EndpointCell().Match(cells[0]);
            if (!endpoint.Success)
            {
                continue;
            }

            yield return new Row(
                $"{endpoint.Groups["method"].Value} {NormalisePath(endpoint.Groups["path"].Value)}",
                cells[1],
                endpoint.Groups["rest"].Value.Contains("(planned)", StringComparison.Ordinal),
                string.Join(" | ", cells[2..6]));
        }
    }

    private static async Task<Dictionary<string, string>> ReadEndpointsAsync(IEnumerable<Endpoint> endpoints, IAuthorizationPolicyProvider policies)
    {
        Dictionary<string, string> actualEndpoints = new(StringComparer.Ordinal);

        foreach (RouteEndpoint endpoint in endpoints.OfType<RouteEndpoint>())
        {
            IHttpMethodMetadata? methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>();
            string path = NormalisePath(endpoint.RoutePattern.RawText ?? string.Empty);
            if (methods is null || IsSharedPath(path))
            {
                continue;
            }

            string cells = await CellsAsync(endpoint, policies).ConfigureAwait(false);
            foreach (string method in methods.HttpMethods)
            {
                actualEndpoints[$"{method} {path}"] = cells;
            }
        }

        return actualEndpoints;
    }

    /// <summary>The Open, Medlem, Træner and Admin cells the endpoint's metadata gives, as ACCESS.md writes them.</summary>
    private static async Task<string> CellsAsync(Endpoint endpoint, IAuthorizationPolicyProvider policies)
    {
        if (endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
        {
            return string.Join(" | ", Yes, Yes, Yes, Yes);
        }

        AuthorizationPolicy? policy = await AuthorizationPolicy.CombineAsync(
            policies,
            endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(),
            endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>()).ConfigureAwait(false)
            ?? await policies.GetFallbackPolicyAsync().ConfigureAwait(false);
        if (policy is null)
        {
            return string.Join(" | ", Yes, Yes, Yes, Yes);
        }

        IEnumerable<string> allowed = Roles;
        foreach (RolesAuthorizationRequirement roles in policy.Requirements.OfType<RolesAuthorizationRequirement>())
        {
            allowed = allowed.Intersect(roles.AllowedRoles, StringComparer.Ordinal);
        }

        HashSet<string> allowedRoles = [.. allowed];
        return string.Join(" | ", [No, .. Roles.Select(role => allowedRoles.Contains(role) ? Yes : No)]);
    }

    /// <summary><c>class-sessions/{id:guid}/</c> and <c>/class-sessions/{id}</c> are the same path.</summary>
    private static string NormalisePath(string path)
    {
        string withoutQuery = path.Split('?')[0];
        return "/" + RouteConstraint().Replace(withoutQuery, "{${name}}").Trim('/');
    }

    [GeneratedRegex(@"^`(?<method>GET|POST|PUT|PATCH|DELETE) (?<path>[^`]+)`(?<rest>.*)$", RegexOptions.None, 1000)]
    private static partial Regex EndpointCell();

    [GeneratedRegex(@"\{(?<name>[^}:?=]+)[^}]*\}", RegexOptions.None, 1000)]
    private static partial Regex RouteConstraint();

    private sealed record Row(string Endpoint, string Service, bool Planned, string Cells);
}
