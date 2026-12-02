using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

namespace Team.Analyzers.Tests;

/// <summary>
/// Runs TEAM008 over a snippet with <c>GLOSSARY.md</c> as an AdditionalFile, in a project with a given assembly name.
/// </summary>
internal static class ModelTypesInGlossaryVerifier
{
    // The shape of GLOSSARY.md on develop: the Terms table, then a second table whose column is "Names in code"
    internal const string Glossary = """
        # Glossary

        ## Terms

        | Term | Meaning | In code | schema.org | Context | Kind | Avoid |
        |---|---|---|---|---|---|---|
        | Class session | One scheduled run of a class | `ClassSession` | Event | Booking | Aggregate root | Session, Class |
        | Reservation | A member's seat in one class session | `Reservation`, `ReservationStatus` | Reservation | Booking | Entity | Booking |
        | Reservation made | A member got a seat | `ReservationMade` | – | Booking | Domain event | ReservationAdded |

        ## Words that mean different things in different contexts

        | Word | Meaning in context A | Meaning in context B | Names in code |
        |---|---|---|---|
        | Member | A paying customer | A person in a class | `Customer` |
        """;

    /// <summary>Compiles <paramref name="source"/> as the production assembly <c>BookingService</c>.</summary>
    internal static Task VerifyAsync(string source, string? glossary = Glossary, params DiagnosticResult[] expected)
    {
        return VerifyInAssemblyAsync("BookingService", source, glossary, expected);
    }

    /// <summary>Compiles <paramref name="source"/> as an assembly with <paramref name="assemblyName"/>.</summary>
    internal static Task VerifyInAssemblyAsync(string assemblyName, string source, string? glossary = Glossary, params DiagnosticResult[] expected)
    {
        var test = new CSharpAnalyzerTest<ModelTypesInGlossaryAnalyzer, DefaultVerifier>
        {
            TestCode = source,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        test.SolutionTransforms.Add((solution, projectId) => solution.WithProjectAssemblyName(projectId, assemblyName));
        if (glossary is not null)
        {
            test.TestState.AdditionalFiles.Add(("/repo/GLOSSARY.md", glossary));
        }

        test.ExpectedDiagnostics.AddRange(expected);
        return test.RunAsync();
    }
}
