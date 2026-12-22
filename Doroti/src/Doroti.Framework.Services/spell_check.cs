// <doroti-reviewed-framework-source />
// Flutter 56b8e1a8: packages/flutter/lib/src/services/spell_check.dart
using Doroti.Runtime;
using Doroti.Ui;

namespace Doroti.Framework.Services;

public class SuggestionSpan
{
    public virtual TextRange range { get; private set; } = default!;
    public virtual List<string> suggestions { get; private set; } = default!;

    public SuggestionSpan(TextRange range, List<string> suggestions)
    {
        this.range = range;
        this.suggestions = suggestions;
    }

    public override bool Equals(object? other)
    {
        var __other = other as SuggestionSpan;
        if (__other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, __other))
        {
            return true;
        }
        return (__other is SuggestionSpan)
            && (__other.range.start == range.start)
            && (__other.range.end == range.end)
            && CollectionsLibrary.listEquals(__other.suggestions, suggestions);
    }

    public override int GetHashCode() =>
        FoundationRuntimePorts.ObjectHash(
            range.start,
            range.end,
            FoundationRuntimePorts.ObjectHashAll(suggestions)
        );

    public override string ToString()
    {
        return $"SuggestionSpan(range: {range}, suggestions: {suggestions})";
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }
}

public class SpellCheckResults
{
    public virtual string spellCheckedText { get; private set; } = default!;
    public virtual List<SuggestionSpan> suggestionSpans { get; private set; } = default!;

    public SpellCheckResults(string spellCheckedText, List<SuggestionSpan> suggestionSpans)
    {
        this.spellCheckedText = spellCheckedText;
        this.suggestionSpans = suggestionSpans;
    }

    public override bool Equals(object? other)
    {
        var __other = other as SpellCheckResults;
        if (__other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, __other))
        {
            return true;
        }
        return (__other is SpellCheckResults)
            && (__other.spellCheckedText == spellCheckedText)
            && CollectionsLibrary.listEquals(__other.suggestionSpans, suggestionSpans);
    }

    public override int GetHashCode() =>
        FoundationRuntimePorts.ObjectHash(
            spellCheckedText,
            FoundationRuntimePorts.ObjectHashAll(suggestionSpans)
        );

    public override string ToString()
    {
        return $"SpellCheckResults(spellCheckText: {spellCheckedText}, suggestionSpans: {suggestionSpans})";
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }
}

public interface SpellCheckService
{
    public Future<List<SuggestionSpan>?> fetchSpellCheckSuggestions(Locale locale, string text);
}

public class DefaultSpellCheckService : SpellCheckService
{
    public virtual SpellCheckResults? lastSavedResults { get; set; } = default;
    public virtual MethodChannel spellCheckChannel { get; set; } = default!;

    public DefaultSpellCheckService()
    {
        spellCheckChannel = SystemChannels.spellCheck;
    }

    public static List<SuggestionSpan> mergeResults(
        List<SuggestionSpan> oldResults,
        List<SuggestionSpan> newResults
    )
    {
        var mergedResults = new List<SuggestionSpan>();
        SuggestionSpan oldSpan = default!;
        SuggestionSpan newSpan = default!;
        var oldSpanPointer = 0L;
        var newSpanPointer = 0L;
        while ((oldSpanPointer < oldResults.Count) && (newSpanPointer < newResults.Count))
        {
            oldSpan = oldResults[(int)oldSpanPointer];
            newSpan = newResults[(int)newSpanPointer];
            if (oldSpan.range.start == newSpan.range.start)
            {
                mergedResults.Add(oldSpan);
                oldSpanPointer++;
                newSpanPointer++;
            }
            else
            {
                if (oldSpan.range.start < newSpan.range.start)
                {
                    mergedResults.Add(oldSpan);
                    oldSpanPointer++;
                }
                else
                {
                    mergedResults.Add(newSpan);
                    newSpanPointer++;
                }
            }
        }
        mergedResults.AddRange(oldResults.Skip(checked((int)oldSpanPointer)).ToList());
        mergedResults.AddRange(newResults.Skip(checked((int)newSpanPointer)).ToList());
        return mergedResults;
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public virtual async Future<List<SuggestionSpan>?> fetchSpellCheckSuggestions(
        Locale locale,
        string text
    )
    {
        System.Collections.IList rawResults = default!;
        string languageTag = locale.toLanguageTag();
        try
        {
            rawResults = (
                (System.Collections.IList?)
                    await spellCheckChannel.invokeMethod<object>(
                        "SpellCheck.initiateSpellCheck",
                        new List<string> { languageTag, text }
                    )
            )!;
        }
        catch (Exception)
        {
            return null;
        }
        var suggestionSpans = new List<SuggestionSpan>();
        foreach (System.Collections.IDictionary result in rawResults)
        {
            suggestionSpans.Add(
                new SuggestionSpan(
                    new TextRange(
                        start: Convert.ToInt64(result["startIndex"]),
                        end: Convert.ToInt64(result["endIndex"])
                    ),
                    ((System.Collections.IEnumerable)result["suggestions"]!)
                        .Cast<string>()
                        .ToList()
                )
            );
        }
        if (lastSavedResults is not null)
        {
            var textHasNotChanged = lastSavedResults!.spellCheckedText == text;
            bool spansHaveChanged = CollectionsLibrary.listEquals(
                lastSavedResults!.suggestionSpans,
                suggestionSpans
            );
            if (textHasNotChanged && spansHaveChanged)
            {
                suggestionSpans = mergeResults(lastSavedResults!.suggestionSpans, suggestionSpans);
            }
        }
        lastSavedResults = new SpellCheckResults(text, suggestionSpans);
        return suggestionSpans;
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }
}
