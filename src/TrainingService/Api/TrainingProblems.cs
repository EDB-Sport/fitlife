using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace TrainingService.Api;

/// <summary>The problem details every refusal carries: a status, a title for a person and a <c>code</c> a client switches on.</summary>
internal static class TrainingProblems
{
    /// <summary>The problem-details extension a client switches on.</summary>
    public const string CodeExtension = "code";

    /// <summary>The code of a save another request got in before.</summary>
    public const string ConcurrentChange = "ConcurrentChange";

    /// <summary>A problem with its status, title and code.</summary>
    /// <param name="controller">The controller that answers.</param>
    /// <param name="status">The status code.</param>
    /// <param name="title">What went wrong, for a person.</param>
    /// <param name="code">What went wrong, for a client.</param>
    /// <returns>The problem.</returns>
    public static ObjectResult Create(ControllerBase controller, int status, string title, string code)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ProblemDetails problem = controller.ProblemDetailsFactory.CreateProblemDetails(controller.HttpContext, status, title);
        problem.Extensions[CodeExtension] = code;
        return new ObjectResult(problem) { StatusCode = status };
    }

    /// <summary>A problem as a typed result, for an action that returns <c>Results&lt;...&gt;</c>.</summary>
    /// <param name="status">The status code.</param>
    /// <param name="title">What went wrong, for a person.</param>
    /// <param name="code">What went wrong, for a client.</param>
    /// <returns>The problem.</returns>
    public static ProblemHttpResult Typed(int status, string title, string code)
    {
        var extensions = new Dictionary<string, object?>(StringComparer.Ordinal) { [CodeExtension] = code };
        return TypedResults.Problem(statusCode: status, title: title, extensions: extensions);
    }
}
