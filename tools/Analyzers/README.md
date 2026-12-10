# TEAM analyzers

The project's own Roslyn rules (`docs/TECHNICAL_REFERENCE.md` section 4). Each rule is a compiler error with a message in the form "Found X. Do Y in Z.", so an agent reads the fix along with the error.

| Folder | What |
|---|---|
| `Team.Analyzers/` | The analyzers (`netstandard2.0`, the target the compiler loads) |
| `Team.Analyzers.Tests/` | NUnit tests: for each rule, snippets that must raise the diagnostic and snippets that must not |

## Rules

| ID | Rule | Analyzer |
|---|---|---|
| TEAM001 | Types from `MongoDB.Driver` (and its sub-namespaces) are used only in a namespace whose last segment is `Repositories`. `MongoDB.Bson` attributes on models are allowed. | `MongoOnlyInRepositoriesAnalyzer` |
| TEAM002 | No NLog API (`LogManager`, `NLog.Logger`, `NLog.ILogger`) outside `Program.cs`. Classes inject `ILogger<T>`. | `NlogOnlyInProgramAnalyzer` |
| TEAM003 | An `ILogger` call (`Log`, `LogInformation`, …, `BeginScope`) whose template placeholders or arguments have a name containing `password`, `token`, `secret`, `connectionString`, `jwt` or `cpr` (any case). Log an id or a masked value instead. | `NoSecretsInLogsAnalyzer` |
| TEAM004 | `#pragma warning disable` and `#nullable disable` end with `// #<issue>: <reason>` on the same line. `[SuppressMessage]` and `[UnconditionalSuppressMessage]` have `Justification = "#<issue>: <reason>"`. | `JustifiedSuppressionAnalyzer` |
| TEAM005 | No `dynamic`, no `goto` (also `goto case`/`goto default`), no LINQ query syntax, no conditional expression inside another one, and no lambda or anonymous method nested more than one level deep (a lambda inside a lambda is fine). | `ReadabilityLimitsAnalyzer` |
| TEAM006 | Every NUnit test (`[Test]`, `[TestCase]`, `[TestCaseSource]`) calls an NUnit assert class (`Assert`, `ClassicAssert`, `StringAssert`, …) or a Moq `Verify*` in its own body. `Assert.Pass`/`Ignore`/`Inconclusive`/`Warn` don't count. | `TestHasAssertionAnalyzer` |
| TEAM007 | No `Thread.Sleep` and no `Task.Delay` in test projects (assembly name `*.Tests` or `*.IntegrationTests`). Advance a `FakeTimeProvider` instead. `Task.Delay` with a `TimeProvider` argument is allowed. | `NoWaitInTestsAnalyzer` |
| TEAM008 | Every public, non-nested type in a `*.Models` or `*.Domain` namespace, or in `FitLife.Messaging.Events`, is named in the **In code** column of `GLOSSARY.md` (in backticks), which the build passes in as an AdditionalFile. Test assemblies are skipped. Types that are not domain words are exempt: names ending in `Result`, `Outcome` or `Exception`, `I*Repository` interfaces, the abstract `DomainEvent` base (as TEAM013 skips it) and the operation-outcome enums `PaymentDeadlineCheck`, `PaymentStart` and `RoleChange` (#1085). | `ModelTypesInGlossaryAnalyzer` |
| TEAM009 | Every controller action (a public instance method of a `ControllerBase` subclass, not `[NonAction]`) has an `[HttpGet]`/`[HttpPost]`/… attribute and returns `ActionResult<T>` or a typed result from `Microsoft.AspNetCore.Http.HttpResults`, also inside `Task<>`/`ValueTask<>`. | `ControllerActionContractAnalyzer` |
| TEAM010 | No string literal (plain, verbatim, raw or the text of an interpolated string) containing `http://`, `https://`, `mongodb://` or `amqp://` in a file under the repo's own `src/`: the folder right after the repo root (`RepoRoot` from `Directory.Build.props`) decides, so a clone in a folder named `src` doesn't put `libs/` under it (#533). Read the address from configuration. | `NoHardCodedUrlsAnalyzer` |
| TEAM011 | No public `set` accessor on a property of a type in a namespace whose last segment is `Domain` (METHODOLOGY 11.2 rule 4). `private`, `protected` and `internal set` are allowed, and so is `init` (positional records and value objects can be set only while created). Change state through a method on the aggregate root. | `NoPublicSettersInDomainAnalyzer` |
| TEAM012 | No conditional expression (`?:`) as a return value, an assigned value or a variable initializer. Write `if`/`return`, or `if`/`else` with an assignment in each branch. Elsewhere, for example as an argument, it is allowed. | `ConditionalExpressionAnalyzer` |
| TEAM013 | Type names follow their kind (METHODOLOGY 11.2 rule 6). A type ending in `Query` is `Get<Noun>Query`. A type ending in `Command` starts with an imperative verb from the analyzer's `ImperativeVerbs` list (the verbs of the commands on `develop`: `Cancel`, `Change`, `Create`, `End`, `Give`, `Join`, `Log`, `Pause`, `Pay`, `Reserve`, `Reset`, `Schedule`, `Take`, `Withdraw`); a command with a new verb adds it there in the same PR. An event (a type implementing `FitLife.Messaging.IIntegrationEvent`, or deriving from a type named `DomainEvent`) ends in a past-tense word: one ending in `ed`, or `Made`, `Paid`, `Given`, `Taken` or `Withdrawn`. Interfaces and abstract event base types are skipped. | `TypeNamesFollowKindAnalyzer` |

The other rules in section 4 come one PR at a time (issue #9 and its sub-issues).

### TEAM004 in practice

```csharp
#pragma warning disable CA1822 // #42: the method is part of the generated client's contract
#nullable disable // #42: the generated client has no nullable annotations yet

[SuppressMessage("Style", "IDE0060", Justification = "#42: the parameter is required by the interface")]
```

- The issue reference is a GitHub issue in this repo, a colon, and the reason. A comment on the line above doesn't count.
- `#pragma warning restore`, `#nullable enable` and `#nullable restore` need no comment.
- Generated code (`// <auto-generated/>`, `*.g.cs`) is skipped. In Razor output (`*_razor.g.cs`) only the generator's own directives are skipped: a `#pragma warning disable` or `#nullable disable` written in a `.razor` file needs the comment too.
- TEAM004 can't switch itself off. `#pragma warning disable TEAM004`, `[SuppressMessage(..., "TEAM004")]` and `dotnet_diagnostic.TEAM004.severity = none` in an `.editorconfig` or `.globalconfig` are all ignored. The descriptor is tagged `NotConfigurable` (pragmas and severity settings) and `Compiler` (Roslyn ignores `[SuppressMessage]` for compiler diagnostics). The only way to make the error go away is the issue reference.

## Adding a rule

1. Open (or pick) the issue for the rule. One rule per PR.
2. **Test first.** Add `<Name>AnalyzerTests.cs` in `Team.Analyzers.Tests/` with snippets in markup: `{|TEAM00X:code|}` marks where the diagnostic must be reported, and every unmarked diagnostic fails the test. Cover both: snippets that raise the rule and snippets that don't. Run the tests and see them fail.
3. Add `<Name>Analyzer.cs` in `Team.Analyzers/`:
   - severity `Error`, enabled by default
   - a message of the form "Found X. Do Y in Z."
   - `context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None)` and `context.EnableConcurrentExecution()`
4. Add the rule to `Team.Analyzers/AnalyzerReleases.Unshipped.md` (release tracking, RS2008 fails the build otherwise) and to the table above.
5. `dotnet test -c Release` from the repo root.

Tests compile the snippets against the .NET 10 reference assemblies (`ReferenceAssemblies.Net.Net100`). The test framework downloads them from NuGet the first time, so the first run needs network access.

## Versions

Package versions are in the root `Directory.Packages.props`. `Microsoft.CodeAnalysis.CSharp` must not be newer than the Roslyn version of the SDK floor in `global.json`: a compiler doesn't load an analyzer built against a newer Roslyn than itself (warning CS8032, an error here). Raise both together.

## How the analyzers reach the services

The root `Directory.Build.props` (code-owned) wires them into every project except `Team.Analyzers` and `Team.Analyzers.Tests` (#48). It references `Team.Analyzers/Team.Analyzers.csproj` with `OutputItemType="Analyzer"` and `ReferenceOutputAssembly="false"`, so the rules run in the compiler and the services don't load the analyzer assembly. A TEAM rule is an error, so it fails the build of any service, library or test project. The same `ItemGroup` passes `GLOSSARY.md` in as an AdditionalFile, which TEAM008 reads (#76). The XML is in `Directory.Build.props`.
