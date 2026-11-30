using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace FitLife.OpenApi;

/// <summary>
/// Names the problem details' <c>code</c> in the OpenAPI document (#785): for each <see cref="ProblemCodesAttribute"/> on an
/// endpoint, that status's <c>application/problem+json</c> schema becomes <c>ProblemDetails</c> plus a string <c>code</c> that
/// lists the attribute's values. A status the endpoint doesn't document is left alone.
/// </summary>
public sealed class ProblemCodesTransformer : IOpenApiOperationTransformer
{
    private const string ProblemJson = "application/problem+json";

    /// <inheritdoc />
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(context);
        foreach (ProblemCodesAttribute problemCodes in context.Description.ActionDescriptor.EndpointMetadata.OfType<ProblemCodesAttribute>())
        {
            if (ProblemContent(operation, problemCodes.StatusCode) is OpenApiMediaType { Schema: IOpenApiSchema schema } problem)
            {
                problem.Schema = WithCode(schema, problemCodes.Codes);
            }
        }

        return Task.CompletedTask;
    }

    // The status's application/problem+json content, or null when the operation doesn't document it
    private static OpenApiMediaType? ProblemContent(OpenApiOperation operation, int statusCode)
    {
        string status = statusCode.ToString(CultureInfo.InvariantCulture);
        if (operation.Responses is null || !operation.Responses.TryGetValue(status, out IOpenApiResponse? response) || response.Content is null)
        {
            return null;
        }

        response.Content.TryGetValue(ProblemJson, out OpenApiMediaType? problem);
        return problem;
    }

    private static OpenApiSchema WithCode(IOpenApiSchema problemDetails, IReadOnlyList<string> codes)
    {
        var code = new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Description = "What went wrong, for a client to switch on. The title is for a person and may change.",
            Enum = [.. codes.Select(value => (JsonNode)JsonValue.Create(value))],
        };
        return new OpenApiSchema
        {
            AllOf = [problemDetails, new OpenApiSchema { Type = JsonSchemaType.Object, Properties = new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal) { ["code"] = code } }],
        };
    }
}
