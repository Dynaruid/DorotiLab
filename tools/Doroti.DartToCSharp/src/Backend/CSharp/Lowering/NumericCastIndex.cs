namespace Doroti.DartToCSharp;

/// <summary>
/// Dart num and double share one CLR type. Carry one extra bit only along paths from
/// a num argument to a cast to that type parameter. This includes forwarding calls
/// such as outer&lt;num&gt;() calling inner&lt;T&gt;(), even across libraries.
/// </summary>
internal sealed class NumericCastIndex
{
    private readonly record struct Slot(string Function, int Position);

    private readonly Dictionary<string, int[]> _positions;

    public NumericCastIndex(CoreResolvedDeclaration[] declarations, FrameworkAstIndex ast)
    {
        var numbers = new HashSet<Slot>();
        var casts = new HashSet<Slot>();
        var forwards = new List<(Slot From, Slot To)>();
        foreach (var declaration in declarations)
        {
            foreach (var node in ast.DescendantsAndSelf(declaration.Ast))
            {
                if (
                    node.Kind == CoreNodeKind.AsExpression
                    && node.Text(CoreProperty.castParameter) is { } parameter
                    && Parameter(declaration, node, parameter) is { } cast
                )
                {
                    casts.Add(cast);
                }
                if (
                    node.Kind != CoreNodeKind.MethodInvocation
                    || node.ElementId is not { } called
                    || node.Text(CoreProperty.castArguments) is not { } types
                )
                {
                    continue;
                }
                var arguments = types.Split("; ");
                for (var i = 0; i < arguments.Length; i++)
                {
                    var argument = arguments[i].TrimEnd('?');
                    var target = new Slot(called, i);
                    if (argument == "num")
                    {
                        numbers.Add(target);
                    }
                    else if (Parameter(declaration, node, argument) is { } source)
                    {
                        forwards.Add((source, target));
                    }
                }
            }
        }

        bool changed;
        do
        {
            changed = false;
            foreach (var (from, to) in forwards)
            {
                changed |= numbers.Contains(from) && numbers.Add(to);
                changed |= casts.Contains(to) && casts.Add(from);
            }
        } while (changed);
        numbers.IntersectWith(casts);
        _positions = numbers
            .GroupBy(slot => slot.Function)
            .ToDictionary(
                group => group.Key,
                group => group.Select(slot => slot.Position).Order().ToArray()
            );
    }

    public int[] Positions(string? id) =>
        id is not null && _positions.TryGetValue(id, out var positions) ? positions : [];

    public string? Flag(CoreResolvedDeclaration declaration, CoreAstNode node, string type) =>
        Parameter(declaration, node, type) is { } slot
        && Positions(slot.Function).Contains(slot.Position)
            ? FlagName(slot.Position)
            : null;

    public static string FlagName(int position) => $"__isNum{position}";

    private static Slot? Parameter(
        CoreResolvedDeclaration declaration,
        CoreAstNode node,
        string name
    )
    {
        var owner =
            declaration.Ast.Kind == CoreNodeKind.FunctionDeclaration
                ? declaration.Element
                : declaration
                    .Members.FirstOrDefault(member =>
                        member.Offset <= node.Offset && node.Offset < member.Offset + member.Length
                    )
                    ?.Element;
        if (owner is null)
        {
            return null;
        }
        // As in the analyzer, slots of the method come first. Its own type
        // parameters also shadow equally named parameters of the receiver.
        var parameters = owner.TypeParameters ?? [];
        var position = Array.FindIndex(parameters, item => item.Name == name);
        if (position >= 0)
        {
            return new Slot(owner.CanonicalId, position);
        }
        if (
            !ReferenceEquals(owner, declaration.Element)
            && declaration.Element.TypeParameters is { } receiver
        )
        {
            position = Array.FindIndex(receiver, item => item.Name == name);
            if (position >= 0)
            {
                return new Slot(owner.CanonicalId, parameters.Length + position);
            }
        }
        return null;
    }
}
