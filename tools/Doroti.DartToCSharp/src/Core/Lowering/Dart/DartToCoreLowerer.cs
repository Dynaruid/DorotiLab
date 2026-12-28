namespace Doroti.DartToCSharp;

internal static class DartToCoreLowerer
{
    public static CoreResolvedDeclaration[] Lower(
        IEnumerable<DartResolvedDeclaration> declarations,
        IReadOnlyDictionary<string, string[]> importPrefixes
    ) =>
        declarations
            .Select(declaration => new CoreResolvedDeclaration(
                declaration.Kind,
                declaration.Name,
                declaration.Offset,
                declaration.Length,
                LowerElement(declaration.Element, declaration.Ast, importPrefixes),
                LowerNode(declaration.Ast),
                declaration
                    .Members.Select(member => new CoreResolvedMember(
                        member.Kind,
                        member.Name,
                        member.Offset,
                        member.Length,
                        LowerElement(member.Element, member.Ast, importPrefixes),
                        LowerNode(member.Ast),
                        member.IsStatic,
                        member.IsFinal,
                        member.IsConst,
                        member.IsLate,
                        member.IsAbstract,
                        member.IsGetter,
                        member.IsSetter,
                        member.IsOperator,
                        member.IsFactory
                    ))
                    .ToArray()
            ))
            .ToArray();

    private static CoreResolvedElement LowerElement(
        DartResolvedElement element,
        DartAstNode ast,
        IReadOnlyDictionary<string, string[]> importPrefixes
    )
    {
        var written = WrittenParameters(ast);
        return new(
            element.Kind,
            element.Name,
            element.CanonicalId,
            element.Symbol,
            element.IsDeprecated,
            element.Type,
            LowerType(element.ResolvedType),
            element.Supertype,
            element.Mixins,
            element.Interfaces,
            element
                .TypeParameters?.Select(parameter => new CoreResolvedTypeParameter(
                    parameter.Name,
                    parameter.Bound,
                    LowerType(parameter.ResolvedBound)
                ))
                .ToArray(),
            element.ReturnType,
            LowerType(element.ResolvedReturnType),
            element
                .Parameters?.Select(
                    (parameter, index) =>
                        LowerParameter(
                            parameter,
                            written.Length == element.Parameters.Length ? written[index] : null,
                            importPrefixes
                        )
                )
                .ToArray(),
            element.IsAbstract,
            element.IsPrivate
        );
    }

    private static DartAstNode[] WrittenParameters(DartAstNode ast)
    {
        var owner =
            ast.Kind == "FunctionDeclaration"
                ? ast.Children.FirstOrDefault(child => child.Kind == "FunctionExpression")
                : ast;
        return owner
                ?.Children.FirstOrDefault(child => child.Kind == "FormalParameterList")
                ?.Children
            ?? [];
    }

    private static CoreResolvedParameter LowerParameter(
        DartResolvedParameter parameter,
        DartAstNode? written,
        IReadOnlyDictionary<string, string[]> importPrefixes
    )
    {
        var value = parameter.DefaultValue;
        // `super.x` without a default of its own has the text of another file.
        var expression = written is { Kind: "DefaultFormalParameter", Children: [_, .., var last] }
            ? last
            : null;
        return new(
            parameter.Name,
            parameter.Type,
            LowerType(parameter.ResolvedType)!,
            parameter.Kind,
            value is null || expression is null
                ? value
                : ImportedDefaults.WithoutPrefixes(value, importPrefixes),
            parameter.IsInitializingFormal,
            parameter.IsSuperFormal,
            value is null || expression is null
                ? null
                : new(value, ImportedDefaults.Names(expression, importPrefixes))
        );
    }

    private static CoreAstNode LowerNode(DartAstNode node)
    {
        var runtime = node.ResolvedElement is { } symbol
            ? RuntimeIntrinsicRegistry.Resolve(symbol, node.ResolvedType)?.Intrinsic
            : null;
        var flutter = node.ResolvedElement is { } flutterSymbol
            ? FlutterBindingRegistry.Resolve(flutterSymbol)
            : null;
        return new CoreAstNode(
            CoreNodeKindCatalog.Parse(node.Kind),
            node.Kind,
            node.AnalyzerKind,
            node.Category,
            node.Origin.Through("dart-to-core"),
            LowerType(node.ResolvedType),
            node.ResolvedElement,
            runtime,
            flutter,
            node.Properties,
            node.Children.Select(LowerNode).ToArray()
        )
        {
            StaticType = node.StaticType,
        };
    }

    private static CoreType? LowerType(DartType? type) =>
        type switch
        {
            null => null,
            DartDynamicType => new CoreDynamicType(),
            DartVoidType => new CoreVoidType(),
            DartNeverType => new CoreNeverType(),
            DartNullType => new CoreDynamicType(),
            DartFunctionType function => new CoreFunctionType(
                LowerType(function.ReturnType)!,
                function.Parameters.Select(parameter => LowerType(parameter.Type)!).ToArray(),
                function.Nullability != Nullability.NonNullable
            ),
            DartInterfaceType { Symbol.Name: "bool" } item => new CoreBooleanType(
                item.ValueNullability != Nullability.NonNullable
            ),
            DartInterfaceType { Symbol.Name: "int" } item => new CoreIntegerType(
                item.ValueNullability != Nullability.NonNullable
            ),
            DartInterfaceType { Symbol.Name: "double" or "num" } item => new CoreFloatingType(
                item.ValueNullability != Nullability.NonNullable
            ),
            DartInterfaceType { Symbol.Name: "String" or "string" } item => new CoreStringType(
                item.ValueNullability != Nullability.NonNullable
            ),
            DartInterfaceType item => new CoreNominalType(
                item.Symbol,
                item.TypeArguments.Select(argument => LowerType(argument)!).ToArray(),
                item.ValueNullability != Nullability.NonNullable
            ),
            DartTypeParameterType item => new CoreNominalType(
                item.Symbol,
                [],
                item.ValueNullability != Nullability.NonNullable
            ),
            DartRecordType item => new CoreNominalType(
                SymbolId.TypeName("Record"),
                item.Positional.Select(field => LowerType(field)!)
                    .Concat(item.Named.Values.Select(field => LowerType(field)!))
                    .ToArray(),
                item.ValueNullability != Nullability.NonNullable
            ),
            _ => throw new InvalidDataException(
                $"Unregistered Dart type lowering: {type.GetType().Name}"
            ),
        };
}
