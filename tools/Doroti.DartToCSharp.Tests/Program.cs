using System.Reflection;
using System.Runtime.Loader;
using Doroti.DartToCSharp;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Run from the repository root: dotnet run --project tools/Doroti.DartToCSharp.Tests -c Release
var root = Directory.GetCurrentDirectory();
var fixtures = Path.Combine(root, "tools", "Doroti.DartToCSharp.Tests", "fixtures");
Require(Directory.Exists(fixtures), "Run this from the repository root.");
var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp14);

// Each translation starts a Dart analyzer, so only some of them run at a time.
using var slots = new SemaphoreSlim(Math.Clamp(Environment.ProcessorCount / 2, 1, 6));
var equality = Translate("equality");
var controlFlow = Translate("control_flow");
var endOfBody = Translate("end_of_body");
var enumMembers = Translate("enum_members");
var enumFields = Translate("enum_fields");
var enumGeneric = Translate("enum_generic");
var hashCodes = Translate("hash_codes");
var coreCalls = Translate("core_calls");
var valueTypes = Translate("value_types");
var nullSemantics = Translate("null_semantics");
var modulo = Translate("modulo");
var interop = Translate("interop");
var lostValues = Translate("lost_values");
var nullText = Translate("null_text");
var extensionDefaults = Translate("extension_defaults");
var prefixedNames = Translate("prefixed_names");
var sameNames = Translate("same_names");
var extensionStatics = Translate("extension_statics");
var parts = Translate("parts");
var exposedTypes = Translate("exposed_types");
var extensionShapes = Translate("extension_shapes");
var resolvedCalls = Translate("resolved_calls");
var dispatch = Translate("dispatch");
var missingBase = Translate("dispatch_missing_base");
var semantics = Translate("semantics");
var (report, trees) = await equality;

// Each comparison is written in the cheapest form that keeps Dart's answer.
var expected = new Dictionary<string, string>();
Expect(
    "operator",
    "enums",
    "nullableEnums",
    "enhancedEnums",
    "enumConstant",
    "uiEnums",
    "uiEnumConstant",
    "ints",
    "doubles",
    "mixedNumbers",
    "strings",
    "offsets",
    "rects",
    "weights",
    "durations",
    "dates",
    "cascade",
    "button",
    "eitherButton",
    "weightName"
);
Expect("constant pattern", "lifecycle");
Expect("EqualityComparer", "generics");
Expect(
    "object.Equals",
    "nullableGenerics",
    "sizes",
    "colors",
    "items",
    "objects",
    "objectAndEnum",
    "records",
    "lists",
    "unrelated",
    "anyValue",
    "pair"
);
var forms = trees
    .SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>())
    .Single(type => type.Identifier.Text == "EqualityProbe")
    .Members.OfType<MethodDeclarationSyntax>()
    .ToDictionary(method => method.Identifier.Text, FormOf);
Require(
    forms.Keys.Order().SequenceEqual(expected.Keys.Order()),
    "The fixture and the expected forms list different methods."
);
var wrong = forms
    .Where(item => item.Value != expected[item.Key])
    .Select(item => $"{item.Key}: {item.Value}, expected {expected[item.Key]}");
Require(!wrong.Any(), "Comparison forms differ:\n  " + string.Join("\n  ", wrong));
Console.WriteLine($"PASS {forms.Count} comparisons use the expected C# form");

var warning = report.Diagnostics.Single();
Require(
    warning is { Code: "DOTCONV903", Severity: "warning" } && report.Success,
    "Only the unrelated comparison may be reported, as a warning."
);
var source = File.ReadAllText(Path.Combine(fixtures, "flutter", "lib", "equality.dart"))
    .ReplaceLineEndings("\n");
Require(
    warning.Offset > source.IndexOf("bool unrelated(", StringComparison.Ordinal)
        && warning.Offset < source.IndexOf("String button(", StringComparison.Ordinal),
    "The warning does not point at the unrelated comparison."
);
Console.WriteLine("PASS a comparison of unrelated types is reported and nothing else is");

RunChecks("EqualityFixture", "EqualityChecks", trees);
Console.WriteLine("PASS the generated comparisons give Dart's answers and do not box values");

RunChecks("ControlFlowFixture", "ControlFlowChecks", Clean(await controlFlow));
Console.WriteLine("PASS null assertions compile and a switch without a match continues as in Dart");

var endOfBodyTrees = Clean(await endOfBody);
RunChecks("EndOfBodyFixture", "EndOfBodyChecks", endOfBodyTrees);
RequireNothingAfterReturn(endOfBodyTrees);
var needed = endOfBodyTrees
    .SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<ThrowStatementSyntax>())
    .Where(EndsBody)
    .Select(BodyName)
    .Order(StringComparer.Ordinal)
    .ToArray();
Require(
    needed.SequenceEqual([
        "asyncBranches",
        "callbackBranches",
        "enumBranches",
        "extensionBranches",
        "lambda in lambdaBranches",
        "localBranches",
        "methodBranches",
        "switchBranches",
        "topLevelBranches",
        "tryBranches",
    ]),
    "Other bodies than expected end in an exception:\n  " + string.Join("\n  ", needed)
);
Console.WriteLine("PASS nothing is added to a body that ends in a return, and the others keep their end");

RunChecks("EnumMembersFixture", "EnumMembersChecks", Clean(await enumMembers));
Console.WriteLine("PASS members of enums and extensions read this, values, getters and names as in Dart");

RunChecks("EnumFieldsFixture", "EnumFieldsChecks", Clean(await enumFields));
Console.WriteLine("PASS fields, static members and factories of enums give Dart's answers");
var (enumGenericReport, _) = await enumGeneric;
Require(
    !enumGenericReport.Success
        && enumGenericReport.Diagnostics.Single() is { Code: "DOTF0001", Symbol: "Typed" },
    "An enum with type parameters must be reported."
);
Console.WriteLine("PASS an enum with type parameters is reported");

RunChecks("HashCodesFixture", "HashCodesChecks", Clean(await hashCodes));
Console.WriteLine("PASS every form of a hash code compiles, keeps its number and never throws");

RunChecks("CoreCallsFixture", "CoreCallsChecks", Clean(await coreCalls));
Console.WriteLine("PASS setRange, null-aware futures and discarded results behave as in Dart");

RunChecks("ValueTypesFixture", "ValueTypesChecks", Clean(await valueTypes));
Console.WriteLine("PASS classes, structs and enums are told apart, also those of other libraries");

RunChecks("NullSemanticsFixture", "NullSemanticsChecks", Clean(await nullSemantics));
Console.WriteLine("PASS null assertions and default arguments give Dart's answers");

var moduloTrees = Clean(await modulo);
Require(
    !moduloTrees
        .SelectMany(tree => tree.GetRoot().DescendantNodes())
        .Any(node =>
            node.IsKind(SyntaxKind.ModuloExpression)
            || node.IsKind(SyntaxKind.ModuloAssignmentExpression)
        ),
    "C#'s % has the sign of the dividend and must not be generated."
);
RunChecks("ModuloFixture", "ModuloChecks", moduloTrees);
Console.WriteLine("PASS modulo gives Dart's answers and evaluates each operand once");

RunChecks("InteropFixture", "InteropChecks", Clean(await interop));
Console.WriteLine("PASS dart:math and dart:io calls run on .NET");

var (lostValuesReport, lostValuesTrees) = await lostValues;
RunChecks("LostValuesFixture", "LostValuesChecks", lostValuesTrees);
Console.WriteLine("PASS nulls, fractions, defaults, bodies and texts are kept as in Dart");
Require(
    lostValuesReport.Success
        && lostValuesReport.Diagnostics.All(item => item.Severity == "warning")
        && lostValuesReport
            .Diagnostics.Select(item => $"{item.Code} {item.Symbol}")
            .Order()
            .SequenceEqual([
                "DOTCONV904 Held",
                "DOTCONV904 Held",
                "DOTCONV904 Held",
                "DOTCONV905 LabelledItem",
            ]),
    "Only the three tests of Held<T> for null and the second base may be reported, as warnings:\n  "
        + string.Join("\n  ", lostValuesReport.Diagnostics.Select(item => item.Message))
);
Console.WriteLine("PASS a null that a C# type parameter cannot hold and a second base class are reported");

var nullTextTrees = Clean(await nullText);
var asked = nullTextTrees
    .SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>())
    .Where(method => method.Identifier.Text.StartsWith("plain", StringComparison.Ordinal))
    .Select(method => method.ToString())
    .ToArray();
Require(
    asked.Length == 13 && !asked.Any(text => text.Contains(".Text(") || text.Contains("\"null\"")),
    "A value that cannot be null is asked for null:\n  " + string.Join("\n  ", asked)
);
RunChecks("NullTextFixture", "NullTextChecks", nullTextTrees);
Console.WriteLine("PASS null has a text, and values that cannot be null are written as they are");

RunChecks("ExtensionDefaultsFixture", "ExtensionDefaultsChecks", Clean(await extensionDefaults));
Console.WriteLine("PASS an extension method restores the defaults that C# cannot declare");

RunChecks("PrefixedNamesFixture", "PrefixedNamesChecks", Clean(await prefixedNames));
Console.WriteLine("PASS a name after an import prefix is the one that the import declares");

RunChecks("SameNamesFixture", "SameNamesChecks", Clean(await sameNames));
Console.WriteLine("PASS a name that several libraries or a class declare is the one in scope");

RunChecks("ExtensionStaticsFixture", "ExtensionStaticsChecks", Clean(await extensionStatics));
Console.WriteLine(
    "PASS the static members of an extension stand in its class, however they are named"
);

RunChecks("PartsFixture", "PartsChecks", Clean(await parts));
Console.WriteLine("PASS the files of a library use what the others declare, private names too");

// parts.dart and its part parts/parts.dart have the same file name.
var partsOutputs = (await parts).Report.Outputs.Select(item => item.Output).ToArray();
Require(
    partsOutputs.Length == 6
        && partsOutputs.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 6
        && partsOutputs.All(item => File.Exists(Path.Combine(OutputOf("parts"), item))),
    "Every input must have an output file of its own:\n  " + string.Join("\n  ", partsOutputs)
);
Console.WriteLine("PASS two inputs with the same file name have an output each");

RunChecks("ExposedTypesFixture", "ExposedTypesChecks", Clean(await exposedTypes));
Console.WriteLine("PASS a private type that a public declaration names can be named in C# too");

RunChecks("ExtensionShapesFixture", "ExtensionShapesChecks", Clean(await extensionShapes));
Console.WriteLine(
    "PASS extensions without a name, with type parameters and without this give Dart's answers"
);

RunChecks("ResolvedCallsFixture", "ResolvedCallsChecks", Clean(await resolvedCalls));
Console.WriteLine("PASS generic calls, extension writes and libraries with the same file name");

// This file has to compile without the suppressed warnings at its top.
var dispatchTrees = Clean(await dispatch)
    .Select(tree =>
        tree.FilePath.EndsWith("widget_inspector.g.cs", StringComparison.Ordinal)
            ? CSharpSyntaxTree.ParseText(
                string.Join(
                    '\n',
                    tree.ToString()
                        .Split('\n')
                        .Where(line =>
                            !line.StartsWith("#pragma warning disable", StringComparison.Ordinal)
                        )
                ),
                parseOptions,
                tree.FilePath
            )
            : tree
    )
    .ToArray();
RunChecks(
    "DispatchFixture",
    "DispatchChecks",
    dispatchTrees,
    "CS0693",
    "CS8600",
    "CS8601",
    "CS8603",
    "CS8604",
    "CS8981"
);
Require(
    !dispatchTrees
        .SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>())
        .Any(type => type.Identifier.Text == "Action"),
    "Flutter's Action<T> must not hide System.Action<T>."
);
Console.WriteLine("PASS overrides are reached through base classes, mixins and external bases");

var (missingBaseReport, _) = await missingBase;
Require(
    !missingBaseReport.Success
        && missingBaseReport.Diagnostics.Any(item => item.Code == "DOTCONV902"),
    "An override whose base is not selected must be reported."
);
Clean(await Translate("dispatch", serial: true));
var parallelOutput = OutputOf("dispatch");
var serialOutput = OutputOf("dispatch", serial: true);
var compared = Directory
    .GetFiles(Path.Combine(parallelOutput, "projects"), "*.g.cs", SearchOption.AllDirectories)
    .Append(Path.Combine(parallelOutput, "source-map.json"))
    .Select(path => Path.GetRelativePath(parallelOutput, path));
foreach (var path in compared)
{
    Require(
        File.ReadAllText(Path.Combine(parallelOutput, path))
            == File.ReadAllText(Path.Combine(serialOutput, path)),
        $"Serial and parallel translation differ: {path}"
    );
}
Console.WriteLine("PASS a missing base is reported and the output does not depend on parallelism");

// The mixin's name is qualified because foundation is translated together with semantics.
var (_, semanticsTrees) = await semantics;
Require(
    semanticsTrees
        .SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>())
        .Single(type => type.Identifier.Text == "SemanticsNode")
        .BaseList!.Types.Single()
        .ToString() == "global::Doroti.Framework.Foundation.DiagnosticableTreeMixin",
    "SemanticsNode must keep the qualified mixin."
);
Console.WriteLine("PASS SemanticsNode translates together with foundation");

foreach (
    var translation in new[]
    {
        equality,
        controlFlow,
        enumMembers,
        enumFields,
        coreCalls,
        valueTypes,
        nullSemantics,
        modulo,
        interop,
        lostValues,
        nullText,
        extensionDefaults,
        prefixedNames,
        extensionStatics,
        parts,
        exposedTypes,
        extensionShapes,
        resolvedCalls,
        dispatch,
        semantics,
    }
)
{
    RequireNothingAfterReturn((await translation).Trees);
}
Console.WriteLine("PASS no other fixture has a statement right after a return");

string OutputOf(string name, bool serial = false) =>
    Path.Combine(
        root,
        "Doroti",
        "artifacts",
        "dart-to-csharp-tests",
        serial ? name + "-serial" : name
    );

async Task<(ConverterReport Report, SyntaxTree[] Trees)> Translate(string name, bool serial = false)
{
    await slots.WaitAsync();
    try
    {
        return await Task.Run(() =>
        {
            var output = OutputOf(name, serial);
            var report = new DartCompiler().Compile(
                Path.Combine(fixtures, name + ".json"),
                output,
                // Keyed by the analyzer and the sources; only the C# side runs again.
                cacheDirectory: OutputOf("analysis-cache"),
                maxDegreeOfParallelism: serial ? 1 : null
            );
            var trees = Directory
                .GetFiles(Path.Combine(output, "projects"), "*.g.cs", SearchOption.AllDirectories)
                .Select(path =>
                    CSharpSyntaxTree.ParseText(File.ReadAllText(path), parseOptions, path)
                )
                .ToArray();
            return (report, trees);
        });
    }
    finally
    {
        slots.Release();
    }
}

static SyntaxTree[] Clean((ConverterReport Report, SyntaxTree[] Trees) translation)
{
    Require(
        translation.Report.Success && translation.Report.Diagnostics.Length == 0,
        "A fixture must translate without a diagnostic:\n  "
            + string.Join("\n  ", translation.Report.Diagnostics.Select(item => item.Message))
    );
    return translation.Trees;
}

// Compiles a translation together with fixtures/<checks>.cs and runs the checks.
void RunChecks(
    string assemblyName,
    string checks,
    SyntaxTree[] trees,
    params string[] warningsAsErrors
)
{
    using var source = new StreamReader(
        Assembly.GetExecutingAssembly().GetManifestResourceStream(checks + ".cs")!
    );
    var compilation = CSharpCompilation.Create(
        assemblyName,
        [.. trees, CSharpSyntaxTree.ParseText(source.ReadToEnd(), parseOptions)],
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path)),
        new CSharpCompilationOptions(
            OutputKind.DynamicallyLinkedLibrary,
            optimizationLevel: OptimizationLevel.Release,
            specificDiagnosticOptions: warningsAsErrors.Select(code =>
                KeyValuePair.Create(code, ReportDiagnostic.Error)
            ),
            nullableContextOptions: NullableContextOptions.Enable
        )
    );
    using var image = new MemoryStream();
    var emitted = compilation.Emit(image);
    Require(
        emitted.Success,
        "The generated code does not compile:\n  "
            + string.Join(
                "\n  ",
                emitted.Diagnostics.Where(item => item.Severity == DiagnosticSeverity.Error)
            )
    );
    image.Position = 0;
    AssemblyLoadContext
        .Default.LoadFromStream(image)
        .GetType($"Compiler{assemblyName}.Framework.{checks}", throwOnError: true)!
        .GetMethod("Run")!
        .CreateDelegate<Action<Action<bool, string>>>()(Require);
}

// The exception that the translator puts at the end of a body.
static bool EndsBody(ThrowStatementSyntax statement) =>
    statement.Expression is ObjectCreationExpressionSyntax { ArgumentList.Arguments: [var argument] }
    && argument.Expression is LiteralExpressionSyntax literal
    && literal.Token.ValueText.EndsWith(
        " completed without returning a value.",
        StringComparison.Ordinal
    );

static string BodyName(SyntaxNode node) =>
    node.Parent switch
    {
        null => "?",
        MethodDeclarationSyntax method => method.Identifier.Text,
        PropertyDeclarationSyntax property => property.Identifier.Text,
        IndexerDeclarationSyntax => "[]",
        LocalFunctionStatementSyntax function => function.Identifier.Text,
        AnonymousFunctionExpressionSyntax lambda => "lambda in " + BodyName(lambda),
        var parent => BodyName(parent),
    };

static void RequireNothingAfterReturn(SyntaxTree[] trees)
{
    var dead = trees
        .SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<BlockSyntax>())
        .SelectMany(block => block.Statements.SkipWhile(item => item is not ReturnStatementSyntax).Skip(1))
        .Select(statement => $"{BodyName(statement)}: {statement}")
        .ToArray();
    Require(dead.Length == 0, "A statement follows a return in\n  " + string.Join("\n  ", dead));
}

void Expect(string form, params string[] methods)
{
    foreach (var method in methods)
    {
        expected.Add(method, form);
    }
}

static string FormOf(MethodDeclarationSyntax method)
{
    var calls = method
        .DescendantNodes()
        .OfType<InvocationExpressionSyntax>()
        .Select(call => call.Expression.ToString())
        .ToArray();
    return calls.Contains("object.Equals") ? "object.Equals"
        : calls.Any(call => call.StartsWith("EqualityComparer<", StringComparison.Ordinal))
            ? "EqualityComparer"
        : method
            .DescendantNodes()
            .Any(node =>
                node.IsKind(SyntaxKind.EqualsExpression)
                || node.IsKind(SyntaxKind.NotEqualsExpression)
            )
            ? "operator"
        : "constant pattern";
}

static void Require(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
