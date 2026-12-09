using System.Collections.Immutable;
using System.Linq;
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

    private const string QuerySuffix = "Query";
    private const string CommandSuffix = "Command";
    private const string QueryPrefix = "Get";
    private const string IntegrationEvent = "FitLife.Messaging.IIntegrationEvent";
    private const string DomainEvent = "DomainEvent";

    // The verbs the commands on develop start with (#661). A command with a new verb adds it here, in the same PR
    private static readonly ImmutableHashSet<string> ImperativeVerbs = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "Cancel", "Change", "Create", "End", "Give", "Join", "Leave", "Log", "Pause", "Pay", "Reserve", "Reset", "Schedule", "Take", "Withdraw");

    // Past tense is a last word ending in "ed", or one of these irregular forms: the existing events' "Made", and the past
    // participles of the commands' irregular verbs
    private static readonly ImmutableHashSet<string> IrregularPastForms = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "Made", "Paid", "Given", "Taken", "Withdrawn");

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(AnalyzeType, SymbolKind.NamedType);
    }

    private static void AnalyzeType(SymbolAnalysisContext context)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.TypeKind == TypeKind.Interface || type.Locations.IsEmpty || !type.Locations[0].IsInSource)
        {
            return;
        }

        if (IsLongerSuffixed(type.Name, QuerySuffix))
        {
            AnalyzeQuery(context, type);
        }
        else if (IsLongerSuffixed(type.Name, CommandSuffix))
        {
            AnalyzeCommand(context, type);
        }
        else if (!type.IsAbstract && IsEvent(type))
        {
            AnalyzeEvent(context, type);
        }
    }

    private static void AnalyzeQuery(SymbolAnalysisContext context, INamedTypeSymbol type)
    {
        string name = type.Name;
        if (StartsWithWord(name, QueryPrefix) && name.Length > QueryPrefix.Length + QuerySuffix.Length)
        {
            return;
        }

        Report(context, type, $"the query '{name}'", "name it Get<Noun>Query, for example GetClassSessionsQuery");
    }

    private static void AnalyzeCommand(SymbolAnalysisContext context, INamedTypeSymbol type)
    {
        string verb = FirstWord(type.Name);
        if (ImperativeVerbs.Contains(verb))
        {
            return;
        }

        Report(
            context,
            type,
            $"the command '{type.Name}', whose first word '{verb}' isn't one of TEAM013's imperative verbs",
            "name it <Verb><Noun>Command with an imperative verb, for example ReserveSeatCommand, or add a new imperative verb to ImperativeVerbs in tools/Analyzers/Team.Analyzers/TypeNamesFollowKindAnalyzer.cs");
    }

    private static void AnalyzeEvent(SymbolAnalysisContext context, INamedTypeSymbol type)
    {
        string last = LastWord(type.Name);
        if (last.EndsWith("ed", StringComparison.Ordinal) || IrregularPastForms.Contains(last))
        {
            return;
        }

        Report(
            context,
            type,
            $"the event '{type.Name}', whose last word '{last}' neither ends in 'ed' nor is one of TEAM013's irregular past forms",
            "name it <Noun><PastTenseVerb>, for example ReservationMade, or add an irregular past form to IrregularPastForms in tools/Analyzers/Team.Analyzers/TypeNamesFollowKindAnalyzer.cs");
    }

    private static void Report(SymbolAnalysisContext context, INamedTypeSymbol type, string found, string fix)
    {
        context.ReportDiagnostic(Diagnostic.Create(Rule, type.Locations[0], found, fix));
    }

    // "XQuery" or "XCommand" with at least one character before the suffix
    private static bool IsLongerSuffixed(string name, string suffix)
    {
        return name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.Ordinal);
    }

    // The name starts with the whole word: "GetAccounts" does, "Getaway" doesn't
    private static bool StartsWithWord(string name, string word)
    {
        return name.StartsWith(word, StringComparison.Ordinal)
            && name.Length > word.Length
            && char.IsUpper(name[word.Length]);
    }

    private static string FirstWord(string name)
    {
        int end = 1;
        while (end < name.Length && !char.IsUpper(name[end]))
        {
            end++;
        }

        return name.Substring(0, end);
    }

    private static string LastWord(string name)
    {
        int start = name.Length - 1;
        while (start > 0 && !char.IsUpper(name[start]))
        {
            start--;
        }

        return name.Substring(start);
    }

    // How the repo marks an event: FitLife.Messaging's IIntegrationEvent, or a base type named DomainEvent (Booking's domain)
    private static bool IsEvent(INamedTypeSymbol type)
    {
        if (type.AllInterfaces.Any(implemented => string.Equals(implemented.ToDisplayString(), IntegrationEvent, StringComparison.Ordinal)))
        {
            return true;
        }

        for (INamedTypeSymbol? baseType = type.BaseType; baseType is not null; baseType = baseType.BaseType)
        {
            if (string.Equals(baseType.Name, DomainEvent, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
