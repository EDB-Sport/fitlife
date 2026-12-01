using System.Text.Json;

namespace MemberPortal.Web.Clients;

/// <summary>
/// The one place the portal parses a service's problem details (#730): it reads the <c>code</c> a client switches on, never the
/// title, which is for a person and may change. The values are in each service's contract (<c>contracts/openapi/*.json</c>).
/// </summary>
public static class ProblemDetailsReader
{
    private const string CodeProperty = "code";

    /// <summary>The <c>code</c> of a problem answer.</summary>
    /// <param name="response">The service's answer.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The code, or empty when the body is empty, isn't JSON, or has no string <c>code</c>.</returns>
    public static async Task<string> ReadCodeAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(response);
        try
        {
            Stream content = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using JsonDocument problem = await JsonDocument.ParseAsync(content, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (problem.RootElement.ValueKind == JsonValueKind.Object
                && problem.RootElement.TryGetProperty(CodeProperty, out JsonElement code)
                && code.ValueKind == JsonValueKind.String)
            {
                return code.GetString() ?? string.Empty;
            }

            return string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }
}
