using System.Text.Json;
using McpServer.Booking;
using ModelContextProtocol.Protocol;

namespace McpServer.Tools;

/// <summary>
/// The tool errors of the member tools (#704, #705, #977): a <c>code</c> and one sentence, never an exception's text or a stack trace.
/// Whether the member may do it is Booking's to say (#369), and most of these only put its no into words; the <see cref="ScopeGate"/>'s
/// two come before Booking is asked.
/// </summary>
public static class MemberToolErrors
{
    /// <summary>Booking's 403: the account has no role Medlem, or no active membership (owner decision O14, X5).</summary>
    public const string NotAMember = "The account is not a member: only a FitLife member can use this tool.";

    /// <summary>No token, or Booking's 401 for one that is no longer valid.</summary>
    public const string LogIn = "Log in to FitLife first: the token is missing or no longer valid.";

    /// <summary>Booking answered a server error, an answer that can't be read, or nothing.</summary>
    public const string BookingUnavailable = "Booking can't be reached right now. Try again later.";

    /// <summary>Any other rejection: the code says which.</summary>
    public const string Rejected = "Booking said no. The code says why.";

    private const string MissingScopeCode = "MissingScope";

    private const int Unauthorized = 401;

    private const int Forbidden = 403;

    /// <summary>A rejection from Booking as a tool error.</summary>
    /// <typeparam name="T">The value an ok answer would have had.</typeparam>
    /// <param name="answer">Booking's rejection.</param>
    /// <returns>The tool error with Booking's code and the sentence for its status.</returns>
    public static CallToolResult For<T>(BookingAnswer<T> answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return Error(answer.Code, SentenceFor(answer.Status));
    }

    /// <summary>The tool error when Booking can't be reached; it has no code.</summary>
    /// <returns>The tool error.</returns>
    public static CallToolResult Unavailable()
    {
        return Error(string.Empty, BookingUnavailable);
    }

    /// <summary>The tool error when the request has no bearer token; it has no code.</summary>
    /// <returns>The tool error.</returns>
    public static CallToolResult NoToken()
    {
        return Error(string.Empty, LogIn);
    }

    /// <summary>The tool error when the caller's token lacks the tool's scope (#977).</summary>
    /// <param name="scope">The missing scope.</param>
    /// <returns>The tool error with the code <c>MissingScope</c> and a sentence that names the scope.</returns>
    public static CallToolResult MissingScope(string scope)
    {
        return Error(MissingScopeCode, $"The token lacks the scope {scope}, so nothing was done. Log in to FitLife again as a member: only a member's token has it.");
    }

    private static string SentenceFor(int status)
    {
        switch (status)
        {
            case Unauthorized:
                return LogIn;
            case Forbidden:
                return NotAMember;
            default:
                return Rejected;
        }
    }

    // Our own sentence as the tool error: the SDK would put its own words before an exception's message
    private static CallToolResult Error(string code, string message)
    {
        string text = JsonSerializer.Serialize(new ToolError(code, message), JsonSerializerOptions.Web);
        return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = text }] };
    }

    private sealed record ToolError(string Code, string Message);
}
