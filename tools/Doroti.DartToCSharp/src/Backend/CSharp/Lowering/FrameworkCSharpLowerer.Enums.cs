using System.Text.RegularExpressions;

namespace Doroti.DartToCSharp;

/// <summary>
/// A C# enum is a list of names. What a Dart enum declares besides its values goes to a static class
/// next to it, <c>XMembers</c>: its static members as they are, its instance members as methods that
/// take the value. The fields of the values are kept in <c>XFields</c>, one object for each value.
/// An extension has such a class too, <c>XExtension</c>, and its static members are named in the
/// same ways.
/// </summary>
internal sealed partial class FrameworkCSharpLowerer
{
    private const string EnumValueFields = "__values";

    private static CoreResolvedMember[] EnumInstanceFields(CoreResolvedDeclaration declaration) =>
        declaration
            .Members.Where(member => member.Kind == "field" && !member.IsStatic)
            .OrderBy(member => member.Offset)
            .ToArray();

    /// <summary>
    /// The static fields of an enum or an extension. Dart creates one when it is first read; C#
    /// creates them from top to bottom, so a field comes after those that its initializer names.
    /// </summary>
    private CoreResolvedMember[] OrderedStaticFields(CoreResolvedDeclaration declaration)
    {
        var fields = declaration
            .Members.Where(member => member.Kind == "field" && member.IsStatic)
            .OrderBy(member => member.Offset)
            .ToArray();
        var ordered = new List<CoreResolvedMember>();
        var visited = new HashSet<CoreResolvedMember>(ReferenceEqualityComparer.Instance);
        foreach (var field in fields)
        {
            Visit(field);
        }
        return ordered.ToArray();

        void Visit(CoreResolvedMember field)
        {
            if (!visited.Add(field))
            {
                return;
            }
            var names = DescendantsAndSelf(field.Ast).Select(item => item.ElementId).ToHashSet();
            foreach (var other in fields.Where(other => names.Contains(other.Element.CanonicalId)))
            {
                Visit(other);
            }
            ordered.Add(field);
        }
    }

    /// <summary>
    /// The class that holds the fields of the values. It is the enum without what does not belong
    /// to a value, under another name, so the constructors are written like those of a class.
    /// </summary>
    private static CoreResolvedDeclaration EnumFieldsDeclaration(
        CoreResolvedDeclaration declaration
    ) =>
        declaration with
        {
            Name = declaration.Name + "Fields",
            Element = declaration.Element with
            {
                Supertype = null,
                Mixins = [],
                Interfaces = [],
                IsAbstract = false,
            },
            Members = declaration
                .Members.Where(member =>
                    (member.Kind == "field" && !member.IsStatic)
                    || (member.Kind == "constructor" && !member.IsFactory)
                )
                .ToArray(),
        };

    private void EmitEnumFieldsClass(
        CsSyntaxBuilder builder,
        CoreResolvedDeclaration declaration,
        string package,
        string library,
        string inputPath,
        List<ConverterDiagnostic> diagnostics
    )
    {
        var fieldsClass = EnumFieldsDeclaration(declaration);
        builder.AppendLine($"internal class {EmittedTypeName(library, fieldsClass.Name)}");
        builder.AppendLine("{");
        foreach (var field in EnumInstanceFields(fieldsClass))
        {
            var type = MapType(field.Element.Type ?? "object");
            builder.Append($"    internal readonly {type} {SafeIdentifier(field.Name)} = ");
            if (field.Ast.Child(CoreChildRole.initializerOffset) is { } initializer)
            {
                EmitFieldInitializer(
                    builder,
                    type,
                    initializer,
                    declaration,
                    package,
                    library,
                    inputPath,
                    diagnostics
                );
            }
            else
            {
                builder.Append(type.EndsWith('?') ? "default" : "default!");
            }
            builder.AppendLine(";");
        }
        builder.AppendLine();
        foreach (
            var constructor in fieldsClass
                .Members.Where(member => member.Kind == "constructor")
                .OrderBy(member => member.Offset)
        )
        {
            EmitConstructor(
                builder,
                fieldsClass,
                constructor,
                package,
                library,
                inputPath,
                diagnostics
            );
        }
        builder.AppendLine("}");
        builder.AppendLine();
    }

    /// <summary>
    /// The fields of every value, in the order of the values. They stand between the constants of
    /// the enum, which the constructor arguments may name, and its other static fields, which may
    /// read the fields of a value.
    /// </summary>
    private void EmitEnumValueFields(
        CsSyntaxBuilder builder,
        CoreResolvedDeclaration declaration,
        string package,
        string library,
        string inputPath,
        List<ConverterDiagnostic> diagnostics
    )
    {
        var fieldsClass = EnumFieldsDeclaration(declaration);
        var className = EmittedTypeName(library, fieldsClass.Name);
        var constructors = fieldsClass
            .Members.Where(member => member.Kind == "constructor")
            .OrderBy(member => member.Offset)
            .ToArray();
        builder.AppendLine($"    private static readonly {className}[] {EnumValueFields} =");
        builder.AppendLine("    {");
        foreach (
            var constant in DescendantsAndSelf(declaration.Ast)
                .Where(item => item.Kind == CoreNodeKind.EnumConstantDeclaration)
        )
        {
            var arguments = constant.Children.FirstOrDefault(item =>
                item.Kind == CoreNodeKind.EnumConstantArguments
            );
            var name =
                arguments
                    ?.Children.FirstOrDefault(item => item.Kind == CoreNodeKind.ConstructorSelector)
                    ?.Children.FirstOrDefault(item => item.Kind == CoreNodeKind.SimpleIdentifier)
                    ?.Text(CoreProperty.name)
                ?? "new";
            var parameters =
                constructors.FirstOrDefault(item => item.Name == name)?.Element.Parameters ?? [];
            builder
                .Append("        ")
                .Append(
                    name != "new"
                    && constructors.Length > 1
                    && PrimaryGenerativeConstructor(constructors)?.Name != name
                        ? $"{className}.{NamedConstructorMethodName(name)}("
                        : $"new {className}("
                );
            EmitArguments(
                builder,
                arguments?.Children.FirstOrDefault(item => item.Kind == CoreNodeKind.ArgumentList),
                declaration,
                package,
                library,
                inputPath,
                diagnostics,
                expectedParameters: parameters,
                expectedArgumentTypes: parameters.Select(item => MapType(item.Type)).ToArray()
            );
            builder.AppendLine("),");
        }
        builder.AppendLine("    };");
    }

    private void EmitEnumFieldGetter(
        CsSyntaxBuilder builder,
        CoreResolvedMember field,
        string enumName
    )
    {
        var visibility = IsDartPrivate(field) ? "internal" : "public";
        var name = SafeIdentifier(field.Name);
        builder.AppendLine(
            $"    {visibility} static {MapType(field.Element.Type ?? "object")} {name}(this {enumName} value) => {EnumValueFields}[(int)value].{name};"
        );
    }

    /// <summary>
    /// Writes a static field, getter, setter or method of an enum or an extension that is named,
    /// however it is named: alone, after its owner, after an import prefix or after a dot.
    /// </summary>
    private bool TryEmitCompanionStatic(
        CsSyntaxBuilder builder,
        CoreAstNode node,
        CoreResolvedDeclaration declaration
    )
    {
        if (
            node.Kind
                is not (
                    CoreNodeKind.SimpleIdentifier
                    or CoreNodeKind.PrefixedIdentifier
                    or CoreNodeKind.PropertyAccess
                    or CoreNodeKind.DotShorthandPropertyAccess
                )
            || (
                NamedElementId(node) is { } id
                    ? CompanionStatic(id)
                    : WrittenCompanionStatic(node, declaration)
            )
                is not { } member
        )
        {
            return false;
        }
        builder
            .Append(StaticOwnerName(FindDeclaringDeclaration(member)!, declaration))
            .Append('.')
            .Append(
                member.Kind == "field" || member.IsGetter || member.IsSetter
                    ? SafeIdentifier(member.Name)
                    : MapMethodDeclarationName(member)
            );
        return true;
    }

    private static string? NamedElementId(CoreAstNode node) =>
        node.ElementId
        ?? (
            node.Kind is CoreNodeKind.PropertyAccess or CoreNodeKind.DotShorthandPropertyAccess
                ? node
                    .Children.LastOrDefault(item => item.Kind == CoreNodeKind.SimpleIdentifier)
                    ?.ElementId
                : null
        );

    /// <summary>
    /// The static member of an enum or an extension that a name without an element means. The
    /// analyzer gives the target of an assignment none, so the owner before the name tells, or the
    /// one around it when the name stands alone and is no variable of the method.
    /// </summary>
    private CoreResolvedMember? WrittenCompanionStatic(
        CoreAstNode node,
        CoreResolvedDeclaration declaration
    )
    {
        var name = node.Text(CoreProperty.name);
        var owner =
            node.Kind == CoreNodeKind.SimpleIdentifier ? declaration
            : node.Children.FirstOrDefault()?.Text(CoreProperty.name) is { } prefix
            && node.Children[0].StaticType is null or "Type"
                ? FindGlobalDeclaration(prefix)
            : null;
        var written = HasCompanionClass(owner)
            ? owner!.Members.FirstOrDefault(member =>
                member is { IsStatic: true, Kind: "field" or "method" } && member.Name == name
            )
            : null;
        if (written is null || node.Kind != CoreNodeKind.SimpleIdentifier)
        {
            return written;
        }
        var isVariable = declaration
            .Members.Where(member => ContainsOffset(member.Ast, node.Offset))
            .SelectMany(member => DescendantsAndSelf(member.Ast))
            .Any(item =>
                (
                    item.Category == "parameter"
                    || item.Kind
                        is CoreNodeKind.VariableDeclaration
                            or CoreNodeKind.DeclaredIdentifier
                            or CoreNodeKind.DeclaredVariablePattern
                )
                && item.Text(CoreProperty.name) == name
            );
        return isVariable ? null : written;
    }

    private CoreResolvedMember? CompanionStatic(string? elementId) =>
        FindGlobalMember(elementId)
            is { IsStatic: true, Kind: "field" or "method" } member
        && HasCompanionClass(FindDeclaringDeclaration(member))
            ? member
            : null;

    /// <summary>Whether the static members stand in a C# class of another name.</summary>
    private static bool HasCompanionClass(CoreResolvedDeclaration? declaration) =>
        declaration?.Ast.Kind is CoreNodeKind.EnumDeclaration or CoreNodeKind.ExtensionDeclaration;

    /// <summary>
    /// What follows the name of a type to name the C# class with its static members and factory
    /// constructors.
    /// </summary>
    private static string StaticSuffix(CoreResolvedDeclaration? declaration) =>
        declaration?.Ast.Kind == CoreNodeKind.EnumDeclaration ? "Members" : string.Empty;

    /// <summary>The C# class with the static members of a type or an extension.</summary>
    private string StaticOwnerName(
        CoreResolvedDeclaration owner,
        CoreResolvedDeclaration declaration
    ) =>
        owner.Ast.Kind == CoreNodeKind.ExtensionDeclaration
            ? ExtensionClassName(owner)
            : MapStaticOwnerType(owner.Name, declaration) + StaticSuffix(owner);

    /// <summary>
    /// The C# class of an extension. An extension is no type, so the name is not mapped like one.
    /// </summary>
    private string ExtensionClassName(CoreResolvedDeclaration extension)
    {
        var library = LibraryUriFromElementId(extension.Element.CanonicalId);
        var name = EmittedTypeName(library, extension.Name) + "Extension";
        var declared = FrameworkNamespaceForLibrary(library);
        return
            declared is not null
            && declared
                != FrameworkNamespaceForLibrary(_session.ActiveSourceLibrary ?? _currentLibrary)
            ? $"global::Doroti.Framework.{declared}.{name}"
            : name;
    }

    /// <summary>
    /// C# accepts only constants as parameter defaults: the others arrive as null and are put back
    /// at the start of the body.
    /// </summary>
    private CsSyntaxDocument WithRestoredDefaults(
        CsSyntaxDocument body,
        CoreResolvedParameter[] parameters,
        string library
    )
    {
        var restored = new CsSyntaxBuilder();
        foreach (var parameter in parameters.Where(NeedsRuntimeDefaultRestore))
        {
            var name = SafeIdentifier(parameter.Name);
            var local = SyntheticIdentifier(parameter.Name);
            restored.AppendLine(
                $"        {MapType(parameter.Type)} {local} = {name} ?? {MapParameterRuntimeDefault(parameter, library)};"
            );
            body = body.RenameIdentifier(name, local);
        }
        restored.Append(body);
        return restored.Build();
    }

    /// <summary>
    /// The static constant of an enum or an extension that a parameter default names. A default is
    /// only text: <c>Size.normal</c>, <c>.normal</c>, or <c>normal</c> in the enum itself.
    /// </summary>
    private CoreResolvedMember? CompanionConstantInDefault(string? value, string dartType)
    {
        if (
            value is null
            || !Regex.IsMatch(
                value,
                @"^(?:(?:[A-Za-z_]\w*\.)?[A-Za-z_]\w*)?\.?[A-Za-z_]\w*$",
                RegexOptions.CultureInvariant
            )
        )
        {
            return null;
        }
        var dot = value.LastIndexOf('.');
        var owner =
            dot < 0 ? _session.ActiveDeclaration
            : dot == 0 ? FindGlobalDeclaration(MapType(dartType))
            : FindGlobalDeclaration(value[..dot]);
        return HasCompanionClass(owner)
            ? CompanionStatic($"{owner!.Element.CanonicalId}.{value[(dot + 1)..]}")
            : null;
    }

    private string CompanionConstantName(CoreResolvedMember constant)
    {
        var owner = FindDeclaringDeclaration(constant)!;
        return (
                owner.Ast.Kind == CoreNodeKind.ExtensionDeclaration
                    ? ExtensionClassName(owner)
                    : MapType(owner.Name).TrimEnd('?') + "Members"
            )
            + "."
            + SafeIdentifier(constant.Name);
    }

    /// <summary>
    /// Whether a static field of an enum or an extension can be a C# constant, which `case` labels
    /// and parameter defaults need: a literal, a value of an enum, or the name of another such
    /// field.
    /// </summary>
    private bool IsCSharpConstant(CoreResolvedMember companionStatic)
    {
        if (
            !companionStatic.IsConst
            || companionStatic.Ast.Child(CoreChildRole.initializerOffset) is not { } initializer
        )
        {
            return false;
        }
        var type = MapType(companionStatic.Element.Type ?? "object");
        if (type is not ("long" or "double" or "bool" or "string") && !IsEnumType(type))
        {
            return false;
        }
        return IsCSharpConstant(initializer)
            || _semanticIndex.IsEnumValue(NamedElementId(initializer))
            || (
                CompanionStatic(NamedElementId(initializer)) is { } other && IsCSharpConstant(other)
            );
    }
}
