using System.Reflection;
using System.Runtime.Loader;
using Doroti.DartToCSharp;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Run from the repository root: dotnet run --project tools/Doroti.DartToCSharp.Tests -c Release
var root = Directory.GetCurrentDirectory();
var fixtures = Path.Combine(root, "tools", "Doroti.DartToCSharp.Tests", "fixtures");
var output = Path.Combine(root, "Doroti", "artifacts", "dart-to-csharp-tests", "equality");
Require(Directory.Exists(fixtures), "Run this from the repository root.");

var report = new DartCompiler().Compile(Path.Combine(fixtures, "equality.json"), output);
var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp14);
var trees = Directory
    .GetFiles(Path.Combine(output, "projects"), "*.g.cs", SearchOption.AllDirectories)
    .Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), parseOptions, path))
    .ToArray();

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

using var checks = new StreamReader(
    Assembly.GetExecutingAssembly().GetManifestResourceStream("EqualityChecks.cs")!
);
var compilation = CSharpCompilation.Create(
    "EqualityFixture",
    [.. trees, CSharpSyntaxTree.ParseText(checks.ReadToEnd(), parseOptions)],
    ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator)
        .Select(path => MetadataReference.CreateFromFile(path)),
    new CSharpCompilationOptions(
        OutputKind.DynamicallyLinkedLibrary,
        optimizationLevel: OptimizationLevel.Release,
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
var run = AssemblyLoadContext
    .Default.LoadFromStream(image)
    .GetType("CompilerEqualityFixture.Framework.EqualityChecks", throwOnError: true)!
    .GetMethod("Run")!
    .CreateDelegate<Action<Action<bool, string>>>();
run(Require);
Console.WriteLine("PASS the generated comparisons give Dart's answers and do not box values");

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
