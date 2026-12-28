using System.Collections.ObjectModel;

namespace Doroti.DartToCSharp;

/// <summary>Immutable, compilation-wide symbol index shared by all lowering workers.</summary>
internal sealed class FrameworkSemanticIndex
{
    private readonly IReadOnlyDictionary<
        string,
        CoreResolvedDeclaration
    > _declarationsByCanonicalId;
    private readonly IReadOnlyDictionary<string, CoreResolvedMember> _membersByCanonicalId;
    private readonly IReadOnlyDictionary<
        string,
        CoreResolvedDeclaration
    > _memberOwnersByCanonicalId;
    private readonly IReadOnlyDictionary<
        (string Library, string Name),
        CoreResolvedDeclaration
    > _declarationsByLibraryAndName;
    private readonly IReadOnlyDictionary<
        string,
        CoreResolvedDeclaration[]
    > _declarationsByEmittedName;
    private readonly IReadOnlyDictionary<string, CoreResolvedDeclaration[]> _declarationsByLibrary;
    private readonly IReadOnlyDictionary<string, CoreResolvedDeclaration[]> _typeUsersBySimpleName;
    private readonly IReadOnlyDictionary<
        string,
        CoreResolvedDeclaration[]
    > _descendantsBySimpleName;
    private readonly IReadOnlyDictionary<
        string,
        CoreResolvedDeclaration[]
    > _signatureUsersBySimpleName;
    private readonly HashSet<string> _enumGetterIds;
    private readonly HashSet<string> _extensionGetterIds;
    private readonly HashSet<string> _extensionSetterIds;
    private readonly HashSet<string> _enumValueIds;
    private readonly Dictionary<string, string> _libraryStems = new(StringComparer.Ordinal);

    public FrameworkSemanticIndex(
        IEnumerable<CoreResolvedDeclaration> declarations,
        IEnumerable<string> libraries,
        IEnumerable<string> enums,
        IEnumerable<(string Library, string Partition)>? outputLibraries
    )
    {
        Libraries = libraries.ToHashSet(StringComparer.Ordinal);
        Enums = enums.ToHashSet(StringComparer.Ordinal);
        AllDeclarations = declarations
            .OrderBy(item => item.Element.CanonicalId, StringComparer.Ordinal)
            .ToArray();
        DeclarationsBySimpleName = new ReadOnlyDictionary<string, CoreResolvedDeclaration[]>(
            AllDeclarations
                .GroupBy(item => item.Name, StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .ToDictionary(
                    group => group.Key,
                    group =>
                        group
                            .OrderBy(item => item.Element.CanonicalId, StringComparer.Ordinal)
                            .ToArray(),
                    StringComparer.Ordinal
                )
        );
        _declarationsByCanonicalId = new ReadOnlyDictionary<string, CoreResolvedDeclaration>(
            AllDeclarations
                .GroupBy(item => item.Element.CanonicalId, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal)
        );
        _declarationsByLibraryAndName = new ReadOnlyDictionary<
            (string Library, string Name),
            CoreResolvedDeclaration
        >(
            AllDeclarations
                .GroupBy(item => (Library(item.Element.CanonicalId), item.Name))
                .ToDictionary(group => group.Key, group => group.First())
        );
        _declarationsByLibrary = new ReadOnlyDictionary<string, CoreResolvedDeclaration[]>(
            AllDeclarations
                .GroupBy(item => Library(item.Element.CanonicalId), StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal)
        );
        AssignLibraryStems(outputLibraries ?? _declarationsByLibrary.Keys.Select(uri => (uri, "")));
        _declarationsByEmittedName = new ReadOnlyDictionary<string, CoreResolvedDeclaration[]>(
            AllDeclarations
                .GroupBy(
                    item => EmittedName(Library(item.Element.CanonicalId), item.Name),
                    StringComparer.Ordinal
                )
                .ToDictionary(
                    group => group.Key,
                    group =>
                        group
                            .OrderBy(item => item.Element.CanonicalId, StringComparer.Ordinal)
                            .ToArray(),
                    StringComparer.Ordinal
                )
        );

        var members = AllDeclarations
            .SelectMany(declaration =>
                declaration.Members.Select(member => (Declaration: declaration, Member: member))
            )
            .Where(item => !string.IsNullOrEmpty(item.Member.Element.CanonicalId))
            .ToArray();
        _membersByCanonicalId = new ReadOnlyDictionary<string, CoreResolvedMember>(
            members
                .GroupBy(item => item.Member.Element.CanonicalId, StringComparer.Ordinal)
                .ToDictionary(
                    group => group.Key,
                    group => group.First().Member,
                    StringComparer.Ordinal
                )
        );
        _memberOwnersByCanonicalId = new ReadOnlyDictionary<string, CoreResolvedDeclaration>(
            members
                .GroupBy(item => item.Member.Element.CanonicalId, StringComparer.Ordinal)
                .ToDictionary(
                    group => group.Key,
                    group => group.First().Declaration,
                    StringComparer.Ordinal
                )
        );
        _enumGetterIds = AllDeclarations
            .Where(item => item.Ast.Kind == CoreNodeKind.EnumDeclaration)
            .SelectMany(item => item.Members)
            .Where(item => !item.IsStatic && (item.IsGetter || item.Kind == "field"))
            .Select(item => item.Element.CanonicalId)
            .ToHashSet(StringComparer.Ordinal);
        var accessors = AllDeclarations
            .Where(item => item.Ast.Kind == CoreNodeKind.ExtensionDeclaration)
            .SelectMany(item => item.Members)
            .Where(item => !item.IsStatic && (item.IsGetter || item.IsSetter))
            .ToArray();
        _extensionGetterIds = accessors
            .Where(item => item.IsGetter)
            .Select(item => item.Element.CanonicalId)
            .ToHashSet(StringComparer.Ordinal);
        _extensionSetterIds = accessors
            .Where(item => item.IsSetter)
            .Select(item => item.Element.CanonicalId)
            .ToHashSet(StringComparer.Ordinal);
        _enumValueIds = AllDeclarations
            .Where(item => item.Ast.Kind == CoreNodeKind.EnumDeclaration)
            .SelectMany(item =>
                EnumConstants(item.Ast)
                    .Select(value => $"{item.Element.CanonicalId}.{value.Text(CoreProperty.name)}")
            )
            .ToHashSet(StringComparer.Ordinal);

        var typeUsers = new Dictionary<string, List<CoreResolvedDeclaration>>(
            StringComparer.Ordinal
        );
        foreach (var declaration in AllDeclarations)
        {
            foreach (
                var type in DirectReferencedTypes(declaration)
                    .SelectMany(TypeIdentifiers)
                    .Where(item => item.Length > 0)
                    .Distinct(StringComparer.Ordinal)
            )
            {
                if (!typeUsers.TryGetValue(type, out var users))
                {
                    typeUsers[type] = users = [];
                }

                users.Add(declaration);
            }
        }
        _typeUsersBySimpleName = new ReadOnlyDictionary<string, CoreResolvedDeclaration[]>(
            typeUsers.ToDictionary(
                item => item.Key,
                item =>
                    item.Value.Distinct()
                        .OrderBy(value => value.Element.CanonicalId, StringComparer.Ordinal)
                        .ToArray(),
                StringComparer.Ordinal
            )
        );
        _signatureUsersBySimpleName = new ReadOnlyDictionary<string, CoreResolvedDeclaration[]>(
            AllDeclarations
                .SelectMany(declaration =>
                    OwnSignatureTypes(declaration)
                        .SelectMany(TypeIdentifiers)
                        .Distinct(StringComparer.Ordinal)
                        .Select(type => (Type: type, Declaration: declaration))
                )
                .GroupBy(item => item.Type, StringComparer.Ordinal)
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(item => item.Declaration).ToArray(),
                    StringComparer.Ordinal
                )
        );
        var descendants = new Dictionary<string, CoreResolvedDeclaration[]>(StringComparer.Ordinal);
        foreach (var declaration in AllDeclarations)
        {
            var found = new Dictionary<string, CoreResolvedDeclaration>(StringComparer.Ordinal);
            var pending = new Queue<CoreResolvedDeclaration>(TypeUsers(declaration.Name));
            while (pending.Count > 0)
            {
                var candidate = pending.Dequeue();
                if (!found.TryAdd(candidate.Element.CanonicalId, candidate))
                {
                    continue;
                }

                foreach (var child in TypeUsers(candidate.Name))
                {
                    pending.Enqueue(child);
                }
            }
            descendants[declaration.Name] = found
                .Values.OrderBy(item => item.Element.CanonicalId, StringComparer.Ordinal)
                .ToArray();
        }
        _descendantsBySimpleName = new ReadOnlyDictionary<string, CoreResolvedDeclaration[]>(
            descendants
        );
        MixinDeclarations = AllDeclarations
            .Where(item => item.Ast.Kind == CoreNodeKind.MixinDeclaration)
            .ToArray();
    }

    public CoreResolvedDeclaration[] AllDeclarations { get; }
    public IReadOnlyDictionary<string, CoreResolvedDeclaration[]> DeclarationsBySimpleName { get; }
    public CoreResolvedDeclaration[] MixinDeclarations { get; }

    /// <summary>The selected libraries, those without a declaration too.</summary>
    public IReadOnlySet<string> Libraries { get; }

    /// <summary>The enums used by the inputs, those of libraries that are not selected too.</summary>
    public IReadOnlySet<string> Enums { get; }

    public CoreResolvedDeclaration? FindDeclarationByCanonicalId(string? canonicalId) =>
        canonicalId is not null
        && _declarationsByCanonicalId.TryGetValue(canonicalId, out var declaration)
            ? declaration
            : null;

    public CoreResolvedDeclaration? FindDeclaration(string? simpleName) =>
        simpleName is not null
        && DeclarationsBySimpleName.TryGetValue(SimpleTypeName(simpleName), out var matches)
        && matches.Length == 1
            ? matches[0]
            : null;

    public CoreResolvedDeclaration[] FindDeclarations(string? simpleName) =>
        simpleName is not null
        && DeclarationsBySimpleName.TryGetValue(SimpleTypeName(simpleName), out var matches)
            ? matches
            : [];

    public CoreResolvedMember? FindMember(string? canonicalId) =>
        canonicalId is not null && _membersByCanonicalId.TryGetValue(canonicalId, out var member)
            ? member
            : null;

    public CoreResolvedDeclaration? FindMemberOwner(CoreResolvedMember member) =>
        _memberOwnersByCanonicalId.TryGetValue(member.Element.CanonicalId, out var declaration)
            ? declaration
            : null;

    public CoreResolvedDeclaration? FindDeclaration(string library, string name) =>
        _declarationsByLibraryAndName.TryGetValue((library, name), out var declaration)
            ? declaration
            : null;

    /// <summary>The declarations of a library, those of all its files.</summary>
    public CoreResolvedDeclaration[] DeclarationsOf(string library) =>
        _declarationsByLibrary.TryGetValue(library, out var declarations) ? declarations : [];

    public bool HasDeclaration(string library, string name) =>
        _declarationsByLibraryAndName.ContainsKey((library, name));

    public CoreResolvedDeclaration? FindEmittedDeclaration(string emittedName) =>
        _declarationsByEmittedName.TryGetValue(emittedName, out var matches) ? matches[0] : null;

    /// <summary>A getter or a field of the values of an enum. C# has a method for both.</summary>
    public bool IsEnumGetter(string? memberId) =>
        memberId is not null && _enumGetterIds.Contains(memberId);

    public bool IsExtensionGetter(string? memberId) =>
        memberId is not null && _extensionGetterIds.Contains(memberId);

    public bool IsExtensionSetter(string? memberId) =>
        memberId is not null && _extensionSetterIds.Contains(memberId);

    public bool IsEnumValue(string? elementId) =>
        elementId is not null && _enumValueIds.Contains(elementId);

    private static IEnumerable<CoreAstNode> EnumConstants(CoreAstNode node) =>
        node.Children.SelectMany(child =>
            child.Kind == CoreNodeKind.EnumConstantDeclaration ? [child] : EnumConstants(child)
        );

    public CoreResolvedDeclaration[] TypeUsers(string typeName) =>
        _typeUsersBySimpleName.TryGetValue(SimpleTypeName(typeName), out var declarations)
            ? declarations
            : [];

    /// <summary>
    /// The declarations that name the type in what they say of themselves, not in their members:
    /// a top-level function or variable, a type alias, an extension on the type, and any
    /// declaration with the type as a bound.
    /// </summary>
    public CoreResolvedDeclaration[] SignatureUsers(string typeName) =>
        _signatureUsersBySimpleName.TryGetValue(SimpleTypeName(typeName), out var declarations)
            ? declarations
            : [];

    public CoreResolvedDeclaration[] Descendants(string typeName) =>
        _descendantsBySimpleName.TryGetValue(SimpleTypeName(typeName), out var declarations)
            ? declarations
            : [];

    internal static string SimpleTypeName(string value)
    {
        var result = value.Trim().TrimEnd('?');
        var generic = result.IndexOf('<');
        if (generic >= 0)
        {
            result = result[..generic];
        }

        var hash = result.LastIndexOf('#');
        if (hash >= 0)
        {
            result = result[(hash + 1)..];
        }

        var dot = result.LastIndexOf('.');
        if (dot >= 0)
        {
            result = result[(dot + 1)..];
        }

        return result;
    }

    private static IEnumerable<string> TypeIdentifiers(string value)
    {
        for (var index = 0; index < value.Length; )
        {
            if (!(char.IsLetter(value[index]) || value[index] == '_'))
            {
                index++;
                continue;
            }
            var start = index++;
            while (
                index < value.Length && (char.IsLetterOrDigit(value[index]) || value[index] == '_')
            )
            {
                index++;
            }

            yield return value[start..index];
        }
    }

    private static IEnumerable<string> OwnSignatureTypes(CoreResolvedDeclaration declaration)
    {
        var element = declaration.Element;
        // The type of a class is the class itself; that of the others is what they give or take.
        var type = declaration.Ast.Kind
            is CoreNodeKind.FunctionDeclaration
                or CoreNodeKind.TopLevelVariableDeclaration
                or CoreNodeKind.GenericTypeAlias
                or CoreNodeKind.ExtensionDeclaration
            ? element.Type
            : null;
        return new[] { type, element.ReturnType }
            .Concat((element.Parameters ?? []).Select(parameter => parameter.Type))
            .Concat(
                (element.TypeParameters ?? [])
                    .Concat(
                        declaration.Members.SelectMany(member =>
                            member.Element.TypeParameters ?? []
                        )
                    )
                    .Select(parameter => parameter.Bound)
            )
            .Where(item => !string.IsNullOrWhiteSpace(item))!
            .Cast<string>();
    }

    private static IEnumerable<string> DirectReferencedTypes(CoreResolvedDeclaration declaration) =>
        new[] { declaration.Element.Supertype }
            .Concat(declaration.Element.Mixins ?? [])
            .Concat(declaration.Element.Interfaces ?? [])
            .Concat(
                declaration.Members.SelectMany(member =>
                    new[] { member.Element.Type, member.Element.ReturnType }.Concat(
                        (member.Element.Parameters ?? []).Select(parameter => parameter.Type)
                    )
                )
            )
            .Where(item => !string.IsNullOrWhiteSpace(item))!
            .Cast<string>();

    private static string Library(string canonicalId)
    {
        var marker = canonicalId.IndexOf('#');
        return marker < 0 ? string.Empty : canonicalId[..marker];
    }

    // A library and its parts share a stem. Reserve every original name before numbering
    // duplicates, so a real x__lib2.dart never collides with the second x.dart.
    private void AssignLibraryStems(IEnumerable<(string Library, string Partition)> outputs)
    {
        foreach (var partition in outputs.Distinct().GroupBy(item => item.Partition))
        {
            var groups = partition
                .Select(item => item.Library)
                .Order(StringComparer.Ordinal)
                .GroupBy(uri => ContainerName(DefaultStem(uri)), StringComparer.Ordinal)
                .ToArray();
            var used = groups.Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
            foreach (var group in groups)
            {
                var number = 2;
                foreach (var uri in group.Skip(1))
                {
                    var stem = DefaultStem(uri);
                    string candidate;
                    do
                    {
                        // A bare __<number> is removed by the local-name normalizer.
                        candidate = $"{stem}__lib{number++}";
                    } while (!used.Add(ContainerName(candidate)));
                    _libraryStems[uri] = candidate;
                }
            }
        }
    }

    private static string DefaultStem(string uri)
    {
        var file = uri[(uri.LastIndexOf('/') + 1)..];
        var stem = file.EndsWith(".dart", StringComparison.Ordinal) ? file[..^5] : file;
        return stem.Length == 0 ? "Global" : SafeIdentifier(stem).TrimStart('@');
    }

    private static string ContainerName(string stem) =>
        stem == "memory_allocations" ? "MemoryAllocationsLibrary"
        : char.ToUpperInvariant(stem[0]) + stem[1..] + "Library";

    private string LibraryStem(string uri) => _libraryStems.TryGetValue(uri, out var stem)
        ? stem
        : DefaultStem(uri);

    public string LibraryContainer(string uri) => ContainerName(LibraryStem(uri));

    public string PrivateTypeName(string uri, string name)
    {
        var suffix = "__" + LibraryStem(uri);
        return name.EndsWith(suffix, StringComparison.Ordinal) ? name : name + suffix;
    }

    private string EmittedName(string library, string name)
    {
        var safe = SafeIdentifier(name);
        if (safe.StartsWith('_'))
        {
            return PrivateTypeName(library, safe);
        }
        var fileName = library[(library.LastIndexOf('/') + 1)..];
        return
            fileName.StartsWith('_')
            && !library.EndsWith(
                "/_background_isolate_binary_messenger_io.dart",
                StringComparison.Ordinal
            )
            ? safe + "Io"
            : safe;
    }

    private static string SafeIdentifier(string value)
    {
        var builder = new System.Text.StringBuilder(value.Length + 1);
        if (value.Length == 0 || !(char.IsLetter(value[0]) || value[0] == '_'))
        {
            builder.Append('_');
        }

        foreach (var character in value)
        {
            builder.Append(char.IsLetterOrDigit(character) || character == '_' ? character : '_');
        }

        var identifier = builder.ToString();
        return
            Microsoft.CodeAnalysis.CSharp.SyntaxFacts.GetKeywordKind(identifier)
            == Microsoft.CodeAnalysis.CSharp.SyntaxKind.None
            ? identifier
            : "@" + identifier;
    }
}
