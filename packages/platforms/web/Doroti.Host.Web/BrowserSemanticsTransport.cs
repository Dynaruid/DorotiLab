using System.Text;
using System.Text.Json;
using Doroti.Ui;

namespace Doroti.Host.Web;

/// <summary>Owner-local DOM transport. Framework updates remain unchanged.</summary>
internal sealed class BrowserSemanticsTransport
{
    private static long _nextStream;
    private readonly long _stream = Interlocked.Increment(ref _nextStream);
    private readonly Dictionary<int, SemanticsNodeUpdate> _nodes = [];
    private IReadOnlyList<SemanticsNodeUpdate>? _lastSnapshot;
    private long _revision;
    private long _generation;
    private int[] _roots = [];

    public string? Update(SemanticsUpdate update)
    {
        _generation = update.generation;
        var changes = new Dictionary<int, (SemanticsNodeUpdate Node, SemanticsNodeUpdate? Previous)>();
        var topology = _revision == 0;
        var candidates = update.snapshotChanges is { } projected && ReferenceEquals(_lastSnapshot, projected.previousNodes)
            ? projected.changedNodes : update.nodes;
        _lastSnapshot = update.nodes;
        foreach (var node in candidates)
        {
            _nodes.TryGetValue(node.id, out var previous);
            if (previous is not null && ContentEquals(previous, node)
                && previous.rect == node.rect && previous.children.SequenceEqual(node.children)
                && previous.indexInParent == node.indexInParent)
                continue;
            // Classify against the last delivered value even if a batch repeats an ID.
            if (changes.TryGetValue(node.id, out var already)) previous = already.Previous;
            changes[node.id] = (node, previous);
            topology |= previous is null || !previous.children.SequenceEqual(node.children)
                || previous.indexInParent != node.indexInParent;
            _nodes[node.id] = node;
        }

        var removed = topology ? PruneUnreachable() : [];
        foreach (var id in removed) changes.Remove(id);
        if (topology) _roots = FindRoots();
        if (_revision == 0) return CaptureSnapshot();
        if (changes.Count == 0 && removed.Count == 0) return null;
        return Encode(false, changes.Values, removed, topology);
    }

    public string CaptureSnapshot() => Encode(true,
        _nodes.Values.OrderBy(node => node.indexInParent ?? int.MaxValue).ThenBy(node => node.id)
            .Select(node => (node, (SemanticsNodeUpdate?)null)), [], true);

    public string Clear()
    {
        Reset();
        return CaptureSnapshot();
    }

    public void Reset()
    {
        _nodes.Clear();
        _lastSnapshot = null;
        _roots = [];
        _generation = 0;
    }

    private string Encode(bool full,
        IEnumerable<(SemanticsNodeUpdate Node, SemanticsNodeUpdate? Previous)> changes,
        IReadOnlyList<int> removed, bool topology)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", 1);
            writer.WriteString("kind", full ? "full" : "delta");
            writer.WriteNumber("stream", _stream);
            writer.WriteNumber("baseRevision", full ? 0 : _revision);
            writer.WriteNumber("revision", ++_revision);
            writer.WriteNumber("generation", _generation);
            writer.WriteStartArray("nodes");
            foreach (var (node, previous) in changes)
            {
                if (!full && previous is not null && ContentFieldsEqual(previous, node))
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("id", node.id);
                    writer.WriteBoolean("contentUnchanged", true);
                    if (previous.rect != node.rect) WriteRect(writer, node);
                    if (previous.scrollPosition != node.scrollPosition) WriteScroll(writer, "scrollPosition", node.scrollPosition);
                    if (previous.scrollExtentMin != node.scrollExtentMin) WriteScroll(writer, "scrollExtentMin", node.scrollExtentMin);
                    if (previous.scrollExtentMax != node.scrollExtentMax) WriteScroll(writer, "scrollExtentMax", node.scrollExtentMax);
                    if (!previous.children.SequenceEqual(node.children))
                    {
                        writer.WritePropertyName("children");
                        WriteIds(writer, node.children);
                    }
                    writer.WriteEndObject();
                }
                else WriteNode(writer, node);
                FrameworkWorkCounters.Add(FrameworkWork.SemanticsJsonSerializedNode);
            }
            writer.WriteEndArray();
            writer.WritePropertyName("removed");
            WriteIds(writer, removed);
            if (topology)
            {
                writer.WritePropertyName("roots");
                WriteIds(writer, _roots);
            }
            writer.WriteEndObject();
        }
        FrameworkWorkCounters.Add(FrameworkWork.SemanticsPayloadBytes, stream.Length);
        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, checked((int)stream.Length));
    }

    private static bool ContentEquals(SemanticsNodeUpdate previous, SemanticsNodeUpdate node) =>
        ReferenceEquals(previous, node) || (ContentFieldsEqual(previous, node)
            && Nullable.Equals(previous.scrollPosition, node.scrollPosition)
            && Nullable.Equals(previous.scrollExtentMax, node.scrollExtentMax)
            && Nullable.Equals(previous.scrollExtentMin, node.scrollExtentMin));

    private static bool ContentFieldsEqual(SemanticsNodeUpdate previous, SemanticsNodeUpdate node) =>
        // A record `with` expression copies every field, even for unchanged
        // nodes. This comparison runs over the retained tree on every scroll
        // frame (and again when encoding changes), so compare the wire content
        // directly. Geometry and child order are compared separately above.
        ReferenceEquals(previous, node) || (
            previous.id == node.id && previous.label == node.label && previous.value == node.value
            && previous.actions == node.actions && Equals(previous.flags, node.flags)
            && previous.role == node.role && previous.textSelectionBase == node.textSelectionBase
            && previous.textSelectionExtent == node.textSelectionExtent
            && previous.identifier == node.identifier
            && previous.hint == node.hint && previous.tooltip == node.tooltip
            && previous.increasedValue == node.increasedValue && previous.decreasedValue == node.decreasedValue
            && previous.headingLevel == node.headingLevel && previous.linkUrl == node.linkUrl
            && previous.validationResult == node.validationResult && previous.hitTestBehavior == node.hitTestBehavior
            && previous.inputType == node.inputType && previous.minValue == node.minValue
            && previous.maxValue == node.maxValue && previous.maxValueLength == node.maxValueLength
            && previous.currentValueLength == node.currentValueLength && previous.scrollChildCount == node.scrollChildCount
            && previous.scrollIndex == node.scrollIndex && Nullable.Equals(previous.locale, node.locale)
            && previous.textDirection == node.textDirection
            && (previous.controlsNodes ?? []).SequenceEqual(node.controlsNodes ?? []));

    private List<int> PruneUnreachable()
    {
        var removed = new List<int>();
        // Preserve the legacy forest contract when no framework root is present.
        if (!_nodes.ContainsKey(0)) return removed;
        var reachable = new HashSet<int>();
        var pending = new Stack<int>();
        pending.Push(0);
        while (pending.TryPop(out var id))
        {
            if (!reachable.Add(id) || !_nodes.TryGetValue(id, out var node)) continue;
            foreach (var child in node.children) pending.Push(child);
        }
        foreach (var id in _nodes.Keys.Where(id => !reachable.Contains(id)).ToArray())
        {
            _nodes.Remove(id);
            removed.Add(id);
        }
        return removed;
    }

    private int[] FindRoots()
    {
        var children = _nodes.Values.SelectMany(node => node.children).ToHashSet();
        return _nodes.Values.Where(node => !children.Contains(node.id))
            .OrderBy(node => node.indexInParent ?? int.MaxValue).ThenBy(node => node.id)
            .Select(node => node.id).ToArray();
    }

    private static void WriteRect(Utf8JsonWriter writer, SemanticsNodeUpdate node)
    {
        writer.WriteStartArray("rect");
        writer.WriteNumberValue(node.rect.left);
        writer.WriteNumberValue(node.rect.top);
        writer.WriteNumberValue(node.rect.right);
        writer.WriteNumberValue(node.rect.bottom);
        writer.WriteEndArray();
    }

    private static void WriteScroll(Utf8JsonWriter writer, string name, double? value)
    {
        if (value is { } number) writer.WriteNumber(name, number);
        else writer.WriteNull(name);
    }

    // A whole node. Members without a value are left out, as the DOM side expects.
    private static void WriteNode(Utf8JsonWriter writer, SemanticsNodeUpdate node)
    {
        writer.WriteStartObject();
        writer.WriteNumber("id", node.id);
        WriteText(writer, "label", node.label);
        WriteText(writer, "value", node.value);
        writer.WriteString("role", node.role.ToString());
        writer.WriteNumber("actions", (long)node.actions);
        writer.WritePropertyName("children");
        WriteIds(writer, node.children);
        WriteText(writer, "identifier", node.identifier);
        WriteText(writer, "hint", node.hint);
        WriteText(writer, "tooltip", node.tooltip);
        WriteText(writer, "increasedValue", node.increasedValue);
        WriteText(writer, "decreasedValue", node.decreasedValue);
        WriteCount(writer, "headingLevel", node.headingLevel);
        WriteText(writer, "linkUrl", node.linkUrl);
        writer.WriteString("validationResult", node.validationResult.ToString());
        writer.WriteString("hitTestBehavior", node.hitTestBehavior.ToString());
        writer.WriteString("inputType", node.inputType.ToString());
        WriteText(writer, "minValue", node.minValue);
        WriteText(writer, "maxValue", node.maxValue);
        WriteCount(writer, "maxValueLength", node.maxValueLength);
        WriteCount(writer, "currentValueLength", node.currentValueLength);
        if (node.scrollPosition is { } scrollPosition) writer.WriteNumber("scrollPosition", scrollPosition);
        if (node.scrollExtentMin is { } scrollExtentMin) writer.WriteNumber("scrollExtentMin", scrollExtentMin);
        if (node.scrollExtentMax is { } scrollExtentMax) writer.WriteNumber("scrollExtentMax", scrollExtentMax);
        WriteCount(writer, "scrollChildCount", node.scrollChildCount);
        WriteCount(writer, "scrollIndex", node.scrollIndex);
        if (node.controlsNodes is { } controlsNodes)
        {
            writer.WriteStartArray("controlsNodes");
            foreach (var controlled in controlsNodes) writer.WriteStringValue(controlled);
            writer.WriteEndArray();
        }
        WriteText(writer, "locale", node.locale?.toLanguageTag());
        WriteText(
            writer,
            "direction",
            node.textDirection switch { TextDirection.rtl => "rtl", TextDirection.ltr => "ltr", _ => null }
        );
        if (node.flags is { } flags)
        {
            writer.WriteStartObject("flags");
            writer.WriteString("checked", flags.isChecked.ToString());
            WriteState(writer, "selected", flags.isSelected);
            WriteState(writer, "enabled", flags.isEnabled);
            WriteState(writer, "toggled", flags.isToggled);
            WriteState(writer, "expanded", flags.isExpanded);
            WriteState(writer, "required", flags.isRequired);
            WriteState(writer, "focused", flags.isFocused);
            writer.WriteBoolean("button", flags.isButton);
            writer.WriteBoolean("textField", flags.isTextField);
            writer.WriteBoolean("header", flags.isHeader);
            writer.WriteBoolean("hidden", flags.isHidden);
            writer.WriteBoolean("image", flags.isImage);
            writer.WriteBoolean("liveRegion", flags.isLiveRegion);
            writer.WriteBoolean("multiline", flags.isMultiline);
            writer.WriteBoolean("readOnly", flags.isReadOnly);
            writer.WriteBoolean("link", flags.isLink);
            writer.WriteBoolean("slider", flags.isSlider);
            writer.WriteBoolean("focusable", flags.isFocused != Tristate.none);
            writer.WriteBoolean("obscured", flags.isObscured);
            writer.WriteBoolean("mutuallyExclusive", flags.isInMutuallyExclusiveGroup);
            writer.WriteBoolean("keyboardKey", flags.isKeyboardKey);
            writer.WriteEndObject();
        }
        writer.WriteNumber("textSelectionBase", node.textSelectionBase);
        writer.WriteNumber("textSelectionExtent", node.textSelectionExtent);
        WriteRect(writer, node);
        writer.WriteEndObject();
    }

    // Written here, not shared: a test project compiles this file on its own.
    private static void WriteIds(Utf8JsonWriter writer, IEnumerable<int> ids)
    {
        writer.WriteStartArray();
        foreach (var id in ids) writer.WriteNumberValue(id);
        writer.WriteEndArray();
    }

    private static void WriteText(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null) writer.WriteString(name, value);
    }

    private static void WriteCount(Utf8JsonWriter writer, string name, long? value)
    {
        if (value is { } number) writer.WriteNumber(name, number);
    }

    private static void WriteState(Utf8JsonWriter writer, string name, Tristate value)
    {
        if (value.toBoolOrNull() is { } state) writer.WriteBoolean(name, state);
    }
}
