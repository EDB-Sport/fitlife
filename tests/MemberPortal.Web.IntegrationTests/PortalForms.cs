using System.Net;
using System.Text.RegularExpressions;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>
/// What a browser does with the portal's static forms: send back the hidden fields, read the field names the page
/// renders, and read the cookie and the redirect.
/// </summary>
internal static partial class PortalForms
{
    /// <summary>The name of the authentication cookie.</summary>
    public const string AuthenticationCookie = ".AspNetCore.Cookies";

    /// <summary>The hidden fields of a page, among them the antiforgery token.</summary>
    /// <param name="page">The page's HTML.</param>
    /// <returns>The fields by name.</returns>
    public static Dictionary<string, string> HiddenFields(string page)
    {
        // The antiforgery field can appear once per form; its value is the same in every form of one page
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match match in HiddenField().Matches(page))
        {
            fields.TryAdd(WebUtility.HtmlDecode(match.Groups["name"].Value), WebUtility.HtmlDecode(match.Groups["value"].Value));
        }

        return fields;
    }

    /// <summary>The name an input of one form posts under, read from the page (#951).</summary>
    /// <param name="page">The page's HTML.</param>
    /// <param name="formName">The form's name, as its <c>FormName</c> renders it.</param>
    /// <param name="id">The input's id.</param>
    /// <returns>The input's <c>name</c> attribute, HTML-decoded.</returns>
    public static string FieldName(string page, string formName, string id)
    {
        string form = FormHtml(page, formName);
        foreach (Match tag in InputTag().Matches(form))
        {
            if (!string.Equals(Attribute(tag.Value, "id"), id, StringComparison.Ordinal))
            {
                continue;
            }

            string? name = Attribute(tag.Value, "name");
            if (name is null)
            {
                throw new AssertionException($"The input with id {id} in the form {formName} has no name.");
            }

            return name;
        }

        throw new AssertionException($"The page's form {formName} has no input with id {id}.");
    }

    // The form's HTML: the _handler field names the form, and the form element is around it
    private static string FormHtml(string page, string formName)
    {
        Match? handler = null;
        foreach (Match field in HandlerField().Matches(page))
        {
            if (string.Equals(WebUtility.HtmlDecode(field.Groups["form"].Value), formName, StringComparison.Ordinal))
            {
                handler = field;
                break;
            }
        }

        if (handler is null)
        {
            throw new AssertionException($"The page has no form named {formName}.");
        }

        int start = page.LastIndexOf("<form", handler.Index, StringComparison.Ordinal);
        int end = page.IndexOf("</form>", handler.Index, StringComparison.Ordinal);
        if (start < 0 || start >= end)
        {
            throw new AssertionException($"The page's form {formName} is not a form element.");
        }

        return page[start..end];
    }

    // One attribute's value in a tag, HTML-decoded, or null when the tag has no such attribute
    private static string? Attribute(string tag, string attribute)
    {
        Match match = AttributeValue().Match(tag);
        while (match.Success && !string.Equals(match.Groups["attribute"].Value, attribute, StringComparison.Ordinal))
        {
            match = match.NextMatch();
        }

        if (!match.Success)
        {
            return null;
        }

        return WebUtility.HtmlDecode(match.Groups["value"].Value);
    }

    /// <summary>The <c>Set-Cookie</c> header of one cookie.</summary>
    /// <param name="response">The response.</param>
    /// <param name="name">The cookie's name.</param>
    /// <returns>The header, or <see langword="null"/> when the response sets no such cookie.</returns>
    public static string? SetCookie(HttpResponseMessage response, string name)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out IEnumerable<string>? cookies))
        {
            return null;
        }

        return cookies.FirstOrDefault(cookie => cookie.StartsWith(name + "=", StringComparison.Ordinal));
    }

    /// <summary>The path a redirect goes to, whether its Location is relative or absolute.</summary>
    /// <param name="client">The client that got the response.</param>
    /// <param name="response">The response.</param>
    /// <returns>The path, or <see langword="null"/> when the response is no redirect.</returns>
    public static string? RedirectPath(HttpClient client, HttpResponseMessage response)
    {
        if (response.Headers.Location is not Uri location || client.BaseAddress is not Uri baseAddress)
        {
            return null;
        }

        return new Uri(baseAddress, location).AbsolutePath;
    }

    [GeneratedRegex("""<input type="hidden" name="(?<name>[^"]+)" value="(?<value>[^"]*)" */?>""", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HiddenField();

    [GeneratedRegex("""<input type="hidden" name="_handler" value="(?<form>[^"]*)" */?>""", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HandlerField();

    [GeneratedRegex("""<(?:input|select|textarea)\b[^>]*>""", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex InputTag();

    [GeneratedRegex("""\b(?<attribute>[a-z-]+)="(?<value>[^"]*)"(?=\s|/?>)""", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AttributeValue();
}
