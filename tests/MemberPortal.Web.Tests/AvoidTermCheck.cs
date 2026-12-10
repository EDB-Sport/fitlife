using System.Text;
using System.Text.RegularExpressions;

namespace MemberPortal.Web.Tests;

/// <summary>
/// Finds terms from the glossary's Avoid column in the portal's UI text (#732). The column is read from
/// <c>GLOSSARY.md</c>, so there is no second list. In a <c>.razor</c> file only the text a member sees counts: the text
/// between tags and the values of <c>Label</c>, <c>Text</c>, <c>Title</c>, <c>placeholder</c>, <c>title</c>,
/// <c>aria-label</c> and <c>alt</c>, also on a line that starts with code, and the strings a Razor expression gives (#879),
/// so markup and code may keep their English names. In a code sample in <c>&lt;pre&gt;</c> or <c>&lt;code&gt;</c> only
/// the paths and file names are skipped, since they can't be renamed (#717); its other words count (#1020). In a <c>*Texts.cs</c> file the string literals count,
/// verbatim ones too.
/// </summary>
internal static partial class AvoidTermCheck
{
    /// <summary>The repository root: the first directory above the tests that holds <c>GLOSSARY.md</c>.</summary>
    /// <returns>Its full path.</returns>
    public static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "GLOSSARY.md")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new FileNotFoundException("Found no GLOSSARY.md above the test directory.");
    }

    /// <summary>
    /// The terms in the Avoid column of the glossary's Terms table. A term with a remark in brackets, or the row's own
    /// Term (Booking), is about names in code (the glossary's "How to use it"), so it is left out.
    /// </summary>
    /// <param name="glossary">The text of <c>GLOSSARY.md</c>.</param>
    /// <returns>Each term once.</returns>
    public static IReadOnlyList<string> AvoidTerms(string glossary)
    {
        var terms = new List<string>();
        bool inTerms = false;
        foreach (string line in glossary.Split('\n'))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                inTerms = string.Equals(line.TrimEnd(), "## Terms", StringComparison.Ordinal);
                continue;
            }

            string[] cells = line.Split('|');
            if (!inTerms || cells.Length < 9 || string.Equals(cells[1].Trim(), "Term", StringComparison.Ordinal) || cells[1].TrimStart().StartsWith('-'))
            {
                continue;
            }

            string term = cells[1].Trim();
            terms.AddRange(cells[7].Split(',')
                .Select(avoid => avoid.Trim())
                .Where(avoid => avoid.Length > 0 && !avoid.Contains('(', StringComparison.Ordinal) && !string.Equals(avoid, term, StringComparison.OrdinalIgnoreCase)));
        }

        return [.. terms.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The Term column of the glossary's Terms table.</summary>
    /// <param name="glossary">The text of <c>GLOSSARY.md</c>.</param>
    /// <returns>Each term once.</returns>
    public static IReadOnlyList<string> GlossaryTerms(string glossary)
    {
        var terms = new List<string>();
        bool inTerms = false;
        foreach (string line in glossary.Split('\n'))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                inTerms = string.Equals(line.TrimEnd(), "## Terms", StringComparison.Ordinal);
                continue;
            }

            string[] cells = line.Split('|');
            if (inTerms && cells.Length >= 9 && !string.Equals(cells[1].Trim(), "Term", StringComparison.Ordinal) && !cells[1].TrimStart().StartsWith('-'))
            {
                terms.Add(cells[1].Trim());
            }
        }

        return [.. terms.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The Avoid terms in one file's UI text, as whole words in any case.</summary>
    /// <param name="path">The file's path, as the finding names it.</param>
    /// <param name="content">The file's text.</param>
    /// <param name="terms">The Avoid terms.</param>
    /// <param name="glossaryTerms">The glossary's own terms, such as "PT-forløb", whose words are no finding.</param>
    /// <returns>One <c>path:line: "term"</c> per term and line.</returns>
    public static IReadOnlyList<string> Findings(string path, string content, IReadOnlyList<string> terms, IReadOnlyList<string>? glossaryTerms = null)
    {
        string text;
        if (path.EndsWith(".razor", StringComparison.Ordinal))
        {
            text = RazorText(content);
        }
        else
        {
            text = StringLiterals(content);
        }

        // A glossary term is the word to use, so the Avoid terms inside it, such as "PT" in "PT-forløb", are no finding; it may
        // have a Danish ending, as in "PT-forløbet" (#1331)
        foreach (string glossaryTerm in glossaryTerms ?? [])
        {
            text = Regex.Replace(text, $@"(?<![\p{{L}}\d_]){Regex.Escape(glossaryTerm)}\p{{L}}*", match => new string(' ', match.Length), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        }

        string[] lines = text.Split('\n');
        var findings = new List<string>();
        for (int index = 0; index < lines.Length; index++)
        {
            findings.AddRange(terms
                .Where(term => Regex.IsMatch(lines[index], WholeWord(term), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
                .Select(term => $"{path}:{index + 1}: \"{term}\""));
        }

        return findings;
    }

    private static string WholeWord(string term)
    {
        return $@"(?<![\p{{L}}\d_]){Regex.Escape(term)}(?![\p{{L}}\d_])";
    }

    /// <summary>The Avoid terms in every <c>.razor</c> and <c>*Texts.cs</c> under <c>src/MemberPortal.Web</c>.</summary>
    /// <returns>One <c>path:line: "term"</c> per finding, with the path from the repository root.</returns>
    public static IReadOnlyList<string> PortalFindings()
    {
        string root = RepositoryRoot();
        string glossary = File.ReadAllText(Path.Combine(root, "GLOSSARY.md"));
        IReadOnlyList<string> terms = AvoidTerms(glossary);
        IReadOnlyList<string> glossaryTerms = GlossaryTerms(glossary);
        string portal = Path.Combine(root, "src", "MemberPortal.Web");
        IEnumerable<string> files = Directory.EnumerateFiles(portal, "*.razor", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(portal, "*Texts.cs", SearchOption.AllDirectories))
            .Where(file => !IsBuildOutput(Path.GetRelativePath(portal, file)));
        return [.. files.Order(StringComparer.Ordinal).SelectMany(file => Findings(Path.GetRelativePath(root, file).Replace('\\', '/'), File.ReadAllText(file), terms, glossaryTerms))];
    }

    private static bool IsBuildOutput(string relativePath)
    {
        string first = relativePath.Replace('\\', '/').Split('/')[0];
        return first is "bin" or "obj";
    }

    // The text a member sees, with everything else blanked out; line breaks are kept, so line numbers stay right
    private static string RazorText(string razor)
    {
        string text = RazorComment().Replace(razor, Blank);
        text = BlankCodeBlocks(text);
        text = CodeElement().Replace(text, PathsBlanked);
        text = RazorLine().Replace(text, CodeLineText);
        text = Tag().Replace(text, TagText);
        return RazorExpression().Replace(text, ExpressionText);
    }

    // A line that starts with code: the code before its first tag and after its last one becomes blanks; the markup between
    // them stays, for the steps after (#879). A line without a tag is all code
    private static string CodeLineText(Match line)
    {
        MatchCollection tags = Tag().Matches(line.Value);
        if (tags.Count == 0)
        {
            return Blank(line);
        }

        int start = tags[0].Index;
        int end = tags[^1].Index + tags[^1].Length;
        return new string(' ', start) + line.Value[start..end] + new string(' ', line.Value.Length - end);
    }

    // An inline expression becomes blanks, except its string literals: the member sees the string it gives (#879)
    private static string ExpressionText(Match expression)
    {
        var text = new StringBuilder(Blank(expression));
        foreach (Match literal in StringLiteral().Matches(expression.Value))
        {
            text.Remove(literal.Index, literal.Length).Insert(literal.Index, literal.Value);
        }

        return text.ToString();
    }

    // A tag becomes blanks, except the values of the attributes a member sees
    private static string TagText(Match tag)
    {
        var text = new StringBuilder(Blank(tag));
        foreach (Match attribute in VisibleAttribute().Matches(tag.Value))
        {
            Group value = attribute.Groups["value"];
            text.Remove(value.Index, value.Length).Insert(value.Index, value.Value);
        }

        return text.ToString();
    }

    // @code { ... } holds C#, not text
    private static string BlankCodeBlocks(string razor)
    {
        var text = new StringBuilder(razor);
        foreach (Match code in CodeBlockStart().Matches(razor))
        {
            int end = ClosingBrace(razor, code.Index + code.Length - 1);
            for (int index = code.Index; index <= end; index++)
            {
                if (text[index] != '\n')
                {
                    text[index] = ' ';
                }
            }
        }

        return text.ToString();
    }

    // The index of the brace that closes the one at open, or the last index when it is never closed
    private static int ClosingBrace(string text, int open)
    {
        int depth = 0;
        for (int index = open; index < text.Length; index++)
        {
            depth += text[index] switch { '{' => 1, '}' => -1, _ => 0 };
            if (depth == 0)
            {
                return index;
            }
        }

        return text.Length - 1;
    }

    private static string StringLiterals(string code)
    {
        return string.Join('\n', code.Split('\n').Select(line => string.Join(' ', StringLiteral().Matches(line).Select(literal => literal.Value))));
    }

    // A code sample with its paths and file names blanked out; the rest of it, a comment or a sentence, is still read
    private static string PathsBlanked(Match codeElement)
    {
        return PathLike().Replace(codeElement.Value, Blank);
    }

    private static string Blank(Match match)
    {
        return Regex.Replace(match.Value, "[^\n]", " ", RegexOptions.None, TimeSpan.FromSeconds(1));
    }

    [GeneratedRegex(@"@\*.*?\*@", RegexOptions.Singleline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RazorComment();

    [GeneratedRegex(@"@code\s*\{", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CodeBlockStart();

    // A code sample: <pre> and <code>. Its paths and file names are skipped (PathLike), the rest is read (#717, #1020)
    [GeneratedRegex(@"<pre\b[^>]*>.*?</pre>|<code\b[^>]*>.*?</code>", RegexOptions.Singleline | RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CodeElement();

    // A path or a file name in a code sample, which can't be renamed (#1020): a run of characters without a blank or a tag
    // bracket that has a '/', '.' or '-' between two letters, such as tests/postman/ or account-registration.mock-tests.json
    [GeneratedRegex(@"[^\s<>]*\p{L}[/.\-]\p{L}[^\s<>]*", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PathLike();

    // A tag, whose quoted attribute values may hold a '>' (a lambda's =>)
    [GeneratedRegex("""<[A-Za-z/!][^>"]*(?:"[^"]*"[^>"]*)*>""", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Tag();

    [GeneratedRegex(@"\b(?:Label|Text|Title|placeholder|title|aria-label|alt)=""(?<value>[^""@]*)""", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VisibleAttribute();

    // A line of Razor code: a directive, @if, @foreach, else, and the braces around them. Not a line that starts with an
    // inline expression, @(...): that is text
    [GeneratedRegex(@"^[ \t]*(?:@(?!\()|\}|\{|else\b).*$", RegexOptions.Multiline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RazorLine();

    // An inline expression: @(...) or @Name.Member(...)
    [GeneratedRegex(@"@\([^)\n]*\)|@[A-Za-z_][\w.]*(?:\([^)\n]*\))?", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RazorExpression();

    // A string literal on one line: a verbatim one (@"...", $@"..." or @$"...", with "" for a quote), or a regular one
    [GeneratedRegex(@"\$?@\$?""(?:[^""\n]|"""")*""|(?<!@)""(?:[^""\\\n]|\\.)*""", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex StringLiteral();
}
