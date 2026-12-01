namespace FitLife.OpenApi;

/// <summary>
/// The values of the problem details' <c>code</c> that an endpoint answers with one status (#785). <see cref="ProblemCodesTransformer"/>
/// writes them into the OpenAPI document, so a client sees which codes it can switch on. On a controller action as an attribute,
/// on a minimal API endpoint with <c>WithMetadata</c>; one per status.
/// </summary>
/// <param name="statusCode">The status the codes come with, e.g. 409.</param>
/// <param name="codes">Every code the endpoint answers with that status.</param>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class ProblemCodesAttribute(int statusCode, params string[] codes) : Attribute
{
    /// <summary>The status the codes come with.</summary>
    public int StatusCode { get; } = statusCode;

    /// <summary>Every code the endpoint answers with that status.</summary>
    public IReadOnlyList<string> Codes { get; } = codes;
}
