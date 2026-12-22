namespace Doroti.DartToCSharp;

internal sealed partial class FrameworkCSharpLowerer
{
    /// <summary>Reports `implements C` where C becomes a C# class and there is no room for a
    /// second base class: `is C` and conversions to C then give another answer than in Dart.</summary>
    private void ReportLostContracts(
        CoreResolvedDeclaration declaration,
        string baseList,
        string package,
        string library,
        string inputPath,
        List<ConverterDiagnostic> diagnostics
    )
    {
        foreach (var type in declaration.Element.Interfaces ?? [])
        {
            var mapped = MapType(type);
            if (
                mapped.Length == 0
                || FindGlobalDeclaration(mapped) is not { } contract
                || contract.Ast.Kind == CoreNodeKind.MixinDeclaration
                || WillEmitAsInterface(contract)
                // Emitted under another name.
                || contract.Name is "MouseTrackerAnnotation" or "NetworkImage"
                || baseList
                    .TrimStart(' ', ':')
                    .Split(", ")
                    .Any(item => item.Split('<')[0] == mapped.Split('<')[0])
                || HasSuperclass(declaration, contract)
            )
            {
                continue;
            }
            diagnostics.Add(
                new ConverterDiagnostic(
                    "DOTCONV905",
                    "warning",
                    package,
                    library,
                    inputPath,
                    declaration.Ast.Offset,
                    declaration.Ast.Length,
                    declaration.Name,
                    $"{declaration.Name} implements {contract.Name}, which is a class in C#: the generated {declaration.Name} is not a {contract.Name}.",
                    "lost-implements",
                    "diagnostic-only",
                    $"Make {contract.Name} an interface, or test for {declaration.Name} as well where the code tests for {contract.Name}.",
                    declaration.Element.CanonicalId
                )
            );
        }
    }

    private bool HasSuperclass(CoreResolvedDeclaration declaration, CoreResolvedDeclaration ancestor)
    {
        var current = declaration;
        while (
            current.Element.Supertype is { } supertype
            && supertype != "Object"
            && FindGlobalDeclaration(MapType(supertype)) is { } next
            && !ReferenceEquals(next, current)
        )
        {
            if (next.Element.CanonicalId == ancestor.Element.CanonicalId)
            {
                return true;
            }
            current = next;
        }
        return false;
    }

    private void ValidateOverrideContract(
        CoreResolvedDeclaration declaration,
        CoreResolvedMember member,
        CoreResolvedMember? contract,
        bool isInterface,
        string package,
        string library,
        string inputPath,
        List<ConverterDiagnostic> diagnostics
    )
    {
        if (
            member.IsStatic
            || isInterface
            || contract is not null
            || !HasOverrideAnnotation(member.Ast)
            || member.Name is "toString" or "hashCode" or "=="
            || IsKnownExternalOverride(declaration, member)
            || FindDeclaringDeclaration(member)?.Element.CanonicalId
                != declaration.Element.CanonicalId
        )
        {
            return;
        }

        diagnostics.Add(
            new ConverterDiagnostic(
                "DOTCONV902",
                "error",
                package,
                library,
                inputPath,
                member.Offset,
                member.Length,
                member.Name,
                $"Cannot resolve the inherited contract for {declaration.Name}.{member.Name}; emitting a new virtual slot would lose Dart override dispatch.",
                "unresolved-override-contract",
                "diagnostic-only",
                "Include the declaring base library in the semantic selection (graph-only is sufficient for referenced bases).",
                member.Element.CanonicalId
            )
        );
    }
}
