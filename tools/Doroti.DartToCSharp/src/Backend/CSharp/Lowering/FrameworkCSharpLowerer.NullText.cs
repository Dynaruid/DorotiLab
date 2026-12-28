namespace Doroti.DartToCSharp;

/// <summary>
/// Dart writes null as the text <c>null</c>, C# as nothing or not at all. Where Dart turns a value
/// into text and the value can be null, the generated code asks for it. The other values are written
/// as they are.
/// </summary>
internal sealed partial class FrameworkCSharpLowerer
{
    private bool CanBeNull(string? dartType, CoreAstNode node, CoreResolvedDeclaration declaration)
    {
        if (string.IsNullOrEmpty(dartType))
        {
            return false;
        }
        if (dartType.EndsWith('?') || dartType is "dynamic" or "Null")
        {
            return true;
        }
        // Not `FutureOr<T> Function()`.
        if (dartType.StartsWith("FutureOr<", StringComparison.Ordinal) && dartType.EndsWith('>'))
        {
            return CanBeNull(ElementType(dartType), node, declaration);
        }
        var owner = _session.ActiveDonorDeclaration ?? declaration;
        var parameter = owner
            .Members.Where(member => ContainsOffset(member.Ast, node.Offset))
            .Select(member => member.Element)
            .Append(owner.Element)
            .SelectMany(element => element.TypeParameters ?? [])
            .FirstOrDefault(item => item.Name == dartType);
        return parameter is null
            // The type parameter of a local function.
            ? IsUnboundTypeParameterName(dartType)
            : parameter.Bound is null || CanBeNull(parameter.Bound, node, declaration);
    }

    /// <summary>The first type argument: what an <c>Iterable</c> holds.</summary>
    private string? ElementType(string? dartType) =>
        dartType?.IndexOf('<') is int start and >= 0
        && dartType.LastIndexOf('>') is var end
        && end > start
            ? SplitGenericArguments(dartType[(start + 1)..end]).FirstOrDefault()
            : null;

    /// <summary>The text of an interpolated value that can be null.</summary>
    private static CsSyntaxDocument NullableText(CsSyntaxDocument value, CoreAstNode expression)
    {
        var builder = new CsSyntaxBuilder();
        if (expression.StaticType != "String?")
        {
            return builder.Append("DartRuntimePrimitives.Text(").Append(value).Append(')').Build();
        }
        // An assignment binds weaker than `??`.
        return expression.Kind == CoreNodeKind.AssignmentExpression
            ? builder.Append('(').Append(value).Append(") ?? \"null\"").Build()
            : builder.Append(value).Append(" ?? \"null\"").Build();
    }

    /// <summary>
    /// Writes <c>v.toString()</c> for a value that can be null. <c>v?.toString()</c> is null for
    /// null, and so is <c>a?.b.toString()</c> when <c>a</c> is.
    /// </summary>
    private bool TryEmitNullableToString(
        CsSyntaxBuilder builder,
        CoreAstNode node,
        CoreAstNode? target,
        CoreResolvedDeclaration declaration,
        string package,
        string library,
        string inputPath,
        List<ConverterDiagnostic> diagnostics
    )
    {
        if (
            target is null
            || node.StaticType != "String"
            || !CanBeNull(target.StaticType, target, declaration)
        )
        {
            return false;
        }
        builder.Append("DartRuntimePrimitives.Text(");
        if (target.StaticType == "dynamic")
        {
            // Otherwise the call is dynamic, and so is its result.
            builder.Append("(object?)");
        }
        LowerExpression(builder, target, declaration, package, library, inputPath, diagnostics);
        builder.Append(')');
        return true;
    }
}
