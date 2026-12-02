using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Team.Analyzers;

/// <summary>
/// TEAM008: every public type in a <c>*.Models</c> or <c>*.Domain</c> namespace, or in
/// <c>FitLife.Messaging.Events</c>, is in the "In code" column of <c>GLOSSARY.md</c>. Test assemblies and the
/// types that are not domain words (results, outcomes, exceptions, repository interfaces, the abstract event
/// base and three operation-outcome enums) are exempt.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ModelTypesInGlossaryAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The ID this analyzer reports.</summary>
    public const string DiagnosticId = "TEAM008";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "Model type not in the glossary",
        messageFormat: "Found model type '{0}', {1}",
        category: "Naming",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Entity names come from schema.org, in English, and the code follows the ubiquitous language in GLOSSARY.md (course rules #5-6).",
        helpLinkUri: "https://github.com/EDB-Sport/fitlife/blob/develop/GLOSSARY.md");

    private const string GlossaryFile = "GLOSSARY.md";
    private const string InCodeColumn = "In code";
    private const string ModelsNamespace = "Models";
    private const string DomainNamespace = "Domain";
    private const string EventsNamespace = "FitLife.Messaging.Events";
    private const string DomainEvent = "DomainEvent";
    private const string ResultSuffix = "Result";
    private const string OutcomeSuffix = "Outcome";
    private const string ExceptionSuffix = "Exception";
    private const string RepositorySuffix = "Repository";

    // The operation-outcome enums whose names do not end in Result or Outcome (#1085, owner decision 2026-12-02)
    private static readonly ImmutableHashSet<string> OperationOutcomeNames = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "PaymentDeadlineCheck", "PaymentStart", "RoleChange");

    private const string NotInGlossary =
        "which is not in the 'In code' column of GLOSSARY.md. Do rename it to the glossary's name for the concept, or add a row for it to GLOSSARY.md, with its schema.org type, in the same PR.";

    private const string NoGlossary =
        "but GLOSSARY.md is not an AdditionalFile of this project. Do add <AdditionalFiles Include=\"GLOSSARY.md\" /> (the repo root's) in the root Directory.Build.props.";

    // `ClassSession`: the names in a cell are in backticks
    private static readonly Regex CodeName = new(
        "`(?<name>[^`]+)`",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture,
        TimeSpan.FromSeconds(1));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            // Public test classes live in namespaces like BookingService.Tests.Domain; they are not model types (#1085)
            if (IsTestProject(start.Compilation.AssemblyName))
            {
                return;
            }

            AdditionalText? glossary = start.Options.AdditionalFiles.FirstOrDefault(file =>
                string.Equals(Path.GetFileName(file.Path), GlossaryFile, StringComparison.OrdinalIgnoreCase));
            ImmutableHashSet<string>? names = null;
            if (glossary is not null)
            {
                names = ReadInCodeNames(glossary.GetText(start.CancellationToken)?.ToString() ?? string.Empty);
            }

            start.RegisterSymbolAction(symbolContext => AnalyzeType(symbolContext, names), SymbolKind.NamedType);
        });
    }

    // The same convention as tests/Directory.Build.props: tests/<Service>.Tests and tests/<Service>.IntegrationTests
    private static bool IsTestProject(string? assemblyName)
    {
        return assemblyName is not null
            && (assemblyName.EndsWith(".Tests", StringComparison.Ordinal)
                || assemblyName.EndsWith(".IntegrationTests", StringComparison.Ordinal));
    }

    private static void AnalyzeType(SymbolAnalysisContext context, ImmutableHashSet<string>? names)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.DeclaredAccessibility != Accessibility.Public
            || type.ContainingType is not null
            || !IsCheckedNamespace(type.ContainingNamespace)
            || IsNotADomainWord(type))
        {
            return;
        }

        if (names is not null && names.Contains(type.Name))
        {
            return;
        }

        string reason = NotInGlossary;
        if (names is null)
        {
            reason = NoGlossary;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rule, type.Locations[0], type.Name, reason));
    }

    private static bool IsCheckedNamespace(INamespaceSymbol? ns)
    {
        if (ns is null)
        {
            return false;
        }

        return string.Equals(ns.Name, ModelsNamespace, StringComparison.Ordinal)
            || string.Equals(ns.Name, DomainNamespace, StringComparison.Ordinal)
            || string.Equals(ns.ToDisplayString(), EventsNamespace, StringComparison.Ordinal);
    }

    // Types that are not domain words: a result, outcome or exception, a repository interface, or one of the
    // operation-outcome enums whose name carries no result suffix (#1085, owner decision 2026-12-02)
    private static bool IsNotADomainWord(INamedTypeSymbol type)
    {
        if (IsAbstractEventBase(type))
        {
            return true;
        }

        string name = type.Name;
        if (name.EndsWith(ResultSuffix, StringComparison.Ordinal)
            || name.EndsWith(OutcomeSuffix, StringComparison.Ordinal)
            || name.EndsWith(ExceptionSuffix, StringComparison.Ordinal))
        {
            return true;
        }

        return IsRepositoryInterface(name) || OperationOutcomeNames.Contains(name);
    }

    // TEAM013 skips abstract event base types; DomainEvent is the base, not a domain word (#1085)
    private static bool IsAbstractEventBase(INamedTypeSymbol type)
    {
        if (!type.IsAbstract)
        {
            return false;
        }

        for (INamedTypeSymbol? candidate = type; candidate is not null; candidate = candidate.BaseType)
        {
            if (string.Equals(candidate.Name, DomainEvent, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsRepositoryInterface(string name)
    {
        return name.StartsWith("I", StringComparison.Ordinal)
            && name.EndsWith(RepositorySuffix, StringComparison.Ordinal);
    }

    // Every backticked name in the "In code" column of every table in the file
    private static ImmutableHashSet<string> ReadInCodeNames(string markdown)
    {
        ImmutableHashSet<string>.Builder names = ImmutableHashSet.CreateBuilder<string>(StringComparer.Ordinal);
        int column = -1;
        foreach (string rawLine in markdown.Split('\n'))
        {
            string line = rawLine.Trim();
            if (!line.StartsWith("|", StringComparison.Ordinal))
            {
                column = -1;
                continue;
            }

            string[] cells = line.Trim('|').Split('|');
            int header = Array.FindIndex(cells, cell => string.Equals(cell.Trim(), InCodeColumn, StringComparison.Ordinal));
            if (header >= 0)
            {
                column = header;
                continue;
            }

            if (column >= 0 && column < cells.Length)
            {
                AddCodeNames(cells[column], names);
            }
        }

        return names.ToImmutable();
    }

    private static void AddCodeNames(string cell, ImmutableHashSet<string>.Builder names)
    {
        foreach (Match match in CodeName.Matches(cell))
        {
            names.Add(StripGenericArguments(match.Groups["name"].Value.Trim()));
        }
    }

    // `Reservation<TId>` in the glossary names the type Reservation
    private static string StripGenericArguments(string name)
    {
        int angle = name.IndexOf('<');
        if (angle < 0)
        {
            return name;
        }

        return name.Substring(0, angle);
    }
}
