using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Team.Analyzers;

/// <summary>
/// TEAM013: type names follow their kind (METHODOLOGY 11.2 rule 6). A <c>*Query</c> is <c>Get&lt;Noun&gt;Query</c>, a
/// <c>*Command</c> starts with an imperative verb, and an event is in the past tense.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TypeNamesFollowKindAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The ID this analyzer reports.</summary>
    public const string DiagnosticId = "TEAM013";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "Type name doesn't follow its kind",
        messageFormat: "Found {0}. Do {1} (METHODOLOGY 11.2 rule 6).",
        category: "Naming",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Names follow their kind: domain events are in the past tense, commands are in the imperative, and queries are Get<Noun>Query (METHODOLOGY 11.2).",
        helpLinkUri: "https://github.com/EDB-Sport/fitlife/blob/develop/docs/METHODOLOGY.md#112-rules");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
    }
}
