namespace MemberPortal.Web.Tests;

/// <summary>Finds terms from the glossary's Avoid column in the portal's UI text (#732).</summary>
internal static class AvoidTermCheck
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

    /// <summary>The terms in the Avoid column of the glossary's Terms table.</summary>
    /// <param name="glossary">The text of <c>GLOSSARY.md</c>.</param>
    /// <returns>Each term once.</returns>
    public static IReadOnlyList<string> AvoidTerms(string glossary)
    {
        return [];
    }

    /// <summary>The Avoid terms in one file's UI text.</summary>
    /// <param name="path">The file's path, as the finding names it.</param>
    /// <param name="content">The file's text.</param>
    /// <param name="terms">The Avoid terms.</param>
    /// <returns>One <c>path:line: "term"</c> per finding.</returns>
    public static IReadOnlyList<string> Findings(string path, string content, IReadOnlyList<string> terms)
    {
        return [];
    }

    /// <summary>The Avoid terms in every <c>.razor</c> and <c>*Texts.cs</c> under <c>src/MemberPortal.Web</c>.</summary>
    /// <returns>One <c>path:line: "term"</c> per finding.</returns>
    public static IReadOnlyList<string> PortalFindings()
    {
        return [];
    }
}
