using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Doroti.Analyzers;

/// <summary>
/// Reports <c>object.Equals(a, b)</c> with a value-type operand. Dart's <c>==</c> was once ported
/// that way, and layout, paint and gesture code that runs every frame allocated two boxes per
/// comparison.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class BoxedEqualityAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Rule = new(
        "DORO001",
        "object.Equals boxes a value",
        "object.Equals boxes '{0}'; use ==, or EqualityComparer<T>.Default.Equals where == gives another answer",
        "Performance",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true
    );

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(Analyze, OperationKind.Invocation);
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        var call = (IInvocationOperation)context.Operation;
        if (
            call.TargetMethod
            is not {
                Name: nameof(Equals),
                IsStatic: true,
                ContainingType.SpecialType: SpecialType.System_Object,
            }
        )
        {
            return;
        }
        foreach (var argument in call.Arguments)
        {
            if (
                argument.Value is IConversionOperation { Operand.Type: { } operandType } conversion
                && conversion.GetConversion().IsBoxing
            )
            {
                context.ReportDiagnostic(
                    Diagnostic.Create(
                        Rule,
                        call.Syntax.GetLocation(),
                        operandType.ToMinimalDisplayString(
                            call.SemanticModel!,
                            call.Syntax.SpanStart
                        )
                    )
                );
                return;
            }
        }
    }
}
