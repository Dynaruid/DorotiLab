using System.Reflection;
using Doroti.Runtime;

namespace Doroti.DartToCSharp;

internal sealed partial class FrameworkCSharpLowerer
{
    /// <summary>How Dart's <c>==</c> is written in C#.</summary>
    private enum EqualityForm
    {
        /// <summary><c>a == b</c>.</summary>
        Operator,

        /// <summary><c>EqualityComparer&lt;T&gt;.Default.Equals(a, b)</c>.</summary>
        Comparer,

        /// <summary><c>object.Equals(a, b)</c>, which boxes every value-type operand.</summary>
        Object,
    }

    private static readonly (string Namespace, Assembly Assembly)[] RuntimeLibraries =
    [
        ("Doroti.Ui.", typeof(global::Doroti.Ui.Color).Assembly),
        ("Doroti.Runtime.", typeof(DartRuntimePrimitives).Assembly),
    ];

    /// <summary>
    /// An operator is chosen only where it gives the same answer as <c>object.Equals</c> (or, for
    /// numbers, as Dart): both operands are the same enum, record struct or core value, nullable
    /// or not. Reference types keep the virtual <c>Equals</c>, and so does a type this compiler
    /// does not know.
    /// </summary>
    private EqualityForm SelectEqualityForm(string? leftDartType, string? rightDartType)
    {
        if (string.IsNullOrEmpty(leftDartType) || string.IsNullOrEmpty(rightDartType))
        {
            return EqualityForm.Object;
        }
        // A nullable T is a different C# type when T is constrained to a struct.
        if (
            leftDartType == rightDartType
            && _session.ActiveMethodTypeParameters.Contains(leftDartType)
        )
        {
            return EqualityForm.Comparer;
        }
        var left = MapType(leftDartType).TrimEnd('?');
        var right = MapType(rightDartType).TrimEnd('?');
        return
            left == right && HasValueOperator(left)
            || left is "long" or "double" && right is "long" or "double"
            ? EqualityForm.Operator
            : EqualityForm.Object;
    }

    private bool HasValueOperator(string mappedType) =>
        mappedType is "bool" or "long" or "double" or "string" or "DateTime"
        || IsEnumType(mappedType)
        || FindRuntimeType(mappedType) is { IsValueType: true } type
            && type.GetMethod("op_Equality", [type, type]) is not null;

    /// <summary>An enum, or a struct that answers Dart's <c>index</c> such as FontWeight.</summary>
    private bool HasEnumIndex(string type) =>
        IsEnumType(type)
        || FindRuntimeType(type.TrimEnd('?'))?.IsAssignableTo(typeof(IDartEnumIndex)) == true;

    private bool IsEnumType(string type)
    {
        var mappedType = type.TrimEnd('?');
        if (FindRuntimeType(mappedType) is { } runtimeType)
        {
            return runtimeType.IsEnum;
        }
        return FindGlobalDeclaration(mappedType) is { } declaration
            ? declaration.Ast.Kind == CoreNodeKind.EnumDeclaration
            : _semanticIndex.Enums.Contains(mappedType[(mappedType.LastIndexOf('.') + 1)..]);
    }

    /// <summary>
    /// Compares a switched value with a constant that C# does not accept as a pattern.
    /// </summary>
    private void EmitConstantComparison(
        CsSyntaxBuilder builder,
        string matchName,
        CoreAstNode constant,
        CoreResolvedDeclaration declaration,
        string package,
        string library,
        string inputPath,
        List<ConverterDiagnostic> diagnostics
    )
    {
        var isOperator =
            SelectEqualityForm(_session.SwitchedType, constant.StaticType) == EqualityForm.Operator;
        builder.Append(isOperator ? $"{matchName} == " : $"object.Equals({matchName}, ");
        LowerExpression(builder, constant, declaration, package, library, inputPath, diagnostics);
        if (!isOperator)
        {
            builder.Append(')');
        }
    }

    /// <summary>Whether the constants of a pattern are compared with the switched value itself.</summary>
    private static bool MatchesSwitchedValue(CoreAstNode? pattern) =>
        pattern?.Kind switch
        {
            CoreNodeKind.ConstantPattern => true,
            CoreNodeKind.GuardedPattern
            or CoreNodeKind.ParenthesizedPattern
            or CoreNodeKind.LogicalOrPattern => pattern
                .Children.Where(item => item.Category == "pattern")
                .All(MatchesSwitchedValue),
            _ => false,
        };

    /// <summary>
    /// Dart compares values of any two types. When one is a value type and the other can never
    /// hold it, the result is fixed, which is almost always a mistake in the source: Flutter's
    /// two-dimensional viewport compares an Offset with a Size.
    /// </summary>
    private void ReportUnrelatedOperands(
        CoreAstNode node,
        CoreAstNode left,
        CoreAstNode right,
        CoreResolvedDeclaration declaration,
        string package,
        string library,
        string inputPath,
        List<ConverterDiagnostic> diagnostics
    )
    {
        var leftType = MapType(left.StaticType ?? string.Empty).TrimEnd('?');
        var rightType = MapType(right.StaticType ?? string.Empty).TrimEnd('?');
        if (
            leftType == rightType
            || !(
                HasValueOperator(leftType) && CannotHold(rightType, leftType)
                || HasValueOperator(rightType) && CannotHold(leftType, rightType)
            )
        )
        {
            return;
        }
        diagnostics.Add(
            new(
                "DOTCONV903",
                "warning",
                package,
                library,
                inputPath,
                node.Offset,
                node.Length,
                declaration.Name,
                $"{left.StaticType} and {right.StaticType} are unrelated: this comparison is equal only when both are null.",
                "unrelated-equality-operands",
                "generated",
                "Check which values the source meant to compare; the generated code keeps its result.",
                declaration.Element.CanonicalId
            )
        );
    }

    /// <summary>Whether a key of this map can be present with a null value. Then a missing
    /// key and `map[key] == null` are not the same.</summary>
    private bool HoldsNulls(string mapType)
    {
        var start = mapType.IndexOf('<') + 1;
        var value = SplitGenericArguments(mapType[start..mapType.LastIndexOf('>')])[^1].Trim();
        return value is "dynamic" or "Null" || value.EndsWith('?');
    }

    /// <summary>
    /// In C#, <c>T?</c> of a type parameter without a constraint is plain <c>T</c> when T is a
    /// value type. <c>Tween&lt;double&gt;(end: 1)</c> then begins at 0, and a test for null never
    /// succeeds. The generated code cannot express the Dart type, so it has to be looked at.
    /// </summary>
    private void ReportLostNull(
        CoreAstNode node,
        CoreAstNode operand,
        CoreResolvedDeclaration declaration,
        string package,
        string library,
        string inputPath,
        List<ConverterDiagnostic> diagnostics
    )
    {
        var type =
            operand.StaticType
            ?? AssignmentStorageType(
                _session.ActiveDonorDeclaration ?? declaration,
                operand.Text(CoreProperty.name) ?? string.Empty,
                null
            );
        if (type?.EndsWith('?') != true)
        {
            return;
        }
        var parameter = _session
            .ActiveMethodTypeParameterBounds.Concat(
                (_session.ActiveDonorDeclaration ?? declaration).Element.TypeParameters ?? []
            )
            .FirstOrDefault(item => item.Name == type.TrimEnd('?'));
        if (
            parameter is not { Bound: null or "dynamic" or "Object" or "Object?" }
            || diagnostics.Any(item =>
                item.Code == "DOTCONV904"
                && item.Offset == node.Offset
                && item.Source == inputPath
            )
        )
        {
            return;
        }
        diagnostics.Add(
            new(
                "DOTCONV904",
                "warning",
                package,
                library,
                inputPath,
                node.Offset,
                node.Length,
                declaration.Name,
                $"{type} cannot be null in C# when {parameter.Name} is a value type: this test for null then fails.",
                "nullable-type-parameter",
                "generated",
                "Keep whether a value is present separately, or make sure that no value type is used here.",
                declaration.Element.CanonicalId
            )
        );
    }

    /// <summary>Whether a variable of a class or value type can never hold a given value type.</summary>
    private bool CannotHold(string mappedType, string valueType)
    {
        if (HasValueOperator(mappedType))
        {
            return true;
        }
        if (FindRuntimeType(mappedType) is { } type)
        {
            return !type.IsInterface;
        }
        return FindGlobalDeclaration(mappedType)
                is { Ast.Kind: CoreNodeKind.ClassDeclaration } declaration
            // A Dart enum can implement a class.
            && !(
                FindGlobalDeclaration(valueType) is { } value && IsDescendantOf(value, declaration)
            );
    }

    /// <summary>
    /// The product type behind a mapped name. Its kind is read from the assembly instead of a
    /// list of names here, so it cannot disagree with the product. A selected declaration hides
    /// a product type of the same simple name.
    /// </summary>
    private Type? FindRuntimeType(string mappedType)
    {
        var name = mappedType.StartsWith("global::", StringComparison.Ordinal)
            ? mappedType["global::".Length..]
            : mappedType;
        if (name.Contains('<', StringComparison.Ordinal))
        {
            if (!TryGetGenericTypeArguments(name, out var arguments))
            {
                return null;
            }
            name = $"{name[..name.IndexOf('<')]}`{arguments.Length}";
        }
        if (name.Contains('.', StringComparison.Ordinal))
        {
            return RuntimeLibraries
                .Where(item => name.StartsWith(item.Namespace, StringComparison.Ordinal))
                .Select(item => item.Assembly.GetType(name))
                .FirstOrDefault();
        }
        return FindGlobalDeclaration(mappedType) is not null
            ? null
            : RuntimeLibraries
                .Select(item => item.Assembly.GetType(item.Namespace + name))
                .FirstOrDefault(type => type is not null);
    }
}
