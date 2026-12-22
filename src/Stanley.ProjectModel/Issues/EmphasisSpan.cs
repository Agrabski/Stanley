using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Stanley.ProjectModel.Issues;

/// <summary>
/// A stretch of a bubble's or a free text's words lettered differently from the rest - the
/// one word in bold italics that comics stress (docs/inline-text-editing.md §6). The text
/// itself stays a plain string; these sit beside it, and only where something is stressed,
/// so a comic that stresses nothing has no trace of them in its files.
/// <para>
/// <see cref="Start"/> and <see cref="Length"/> count the text's characters as C# does
/// (UTF-16 units, a line break is one). <see cref="Bold"/> and <see cref="Italic"/> say what
/// the stretch is, whatever the whole text is set to: null leaves that to the whole text's
/// own Bold / Italic. So a bold stretch in a bold bubble stays bold, and a stretch can be
/// the one upright word in an italic caption.
/// </para>
/// <para>
/// In a file a span is one short string - <c>"7,2 bold italic"</c>: where it starts, how
/// many characters, then <c>bold</c> or <c>regular</c> and <c>italic</c> or <c>upright</c> -
/// so a change to one is a one-line diff and it can be typed by hand. A span reaching past
/// the end of the text (the words were cut by hand) is trimmed when read, never an error.
/// </para>
/// </summary>
[JsonConverter(typeof(EmphasisSpanConverter))]
public readonly record struct EmphasisSpan(int Start, int Length, bool? Bold = null, bool? Italic = null)
{
    /// <summary>The index just past the stretch.</summary>
    public int End => Start + Length;

    /// <summary>The span as its file has it: <c>7,2 bold italic</c>.</summary>
    public override string ToString()
    {
        var text = string.Create(CultureInfo.InvariantCulture, $"{Start},{Length}");
        if (Bold is { } bold)
            text += bold ? " bold" : " regular";
        if (Italic is { } italic)
            text += italic ? " italic" : " upright";
        return text;
    }

    /// <summary>Reads what <see cref="ToString"/> writes; false when <paramref name="text"/> isn't one.</summary>
    public static bool TryParse(string? text, out EmphasisSpan span)
    {
        span = default;
        var words = (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0)
            return false;
        var range = words[0].Split(',');
        if (range.Length != 2
            || !int.TryParse(range[0], NumberStyles.None, CultureInfo.InvariantCulture, out var start)
            || !int.TryParse(range[1], NumberStyles.None, CultureInfo.InvariantCulture, out var length))
            return false;

        bool? bold = null, italic = null;
        foreach (var word in words[1..])
        {
            switch (word.ToLowerInvariant())
            {
                case "bold": bold = true; break;
                case "regular": bold = false; break;
                case "italic": italic = true; break;
                case "upright": italic = false; break;
                default: return false;
            }
        }
        span = new EmphasisSpan(start, length, bold, italic);
        return true;
    }
}

/// <summary>Writes an <see cref="EmphasisSpan"/> as its one-line string.</summary>
public sealed class EmphasisSpanConverter : JsonConverter<EmphasisSpan>
{
    public override EmphasisSpan Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var text = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
        return EmphasisSpan.TryParse(text, out var span)
            ? span
            : throw new JsonException($"\"{text}\" isn't a stretch of emphasis - expected something like \"7,2 bold italic\".");
    }

    public override void Write(Utf8JsonWriter writer, EmphasisSpan value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}

/// <summary>
/// The arithmetic on a text's <see cref="EmphasisSpan"/>s that drawing and editing share:
/// spread out to one answer per character (<see cref="Expand"/>), and gathered back into
/// the fewest spans that say the same (<see cref="Collapse"/>, <see cref="Normalize"/>).
/// None of it throws on spans that overlap, run off the end or say nothing.
/// </summary>
public static class EmphasisSpans
{
    /// <summary>What each of the text's characters is told to be: null where no span says. Where spans overlap, the later one in the list wins.</summary>
    public static (bool?[] Bold, bool?[] Italic) Expand(IReadOnlyList<EmphasisSpan>? spans, int textLength)
    {
        var bold = new bool?[Math.Max(textLength, 0)];
        var italic = new bool?[bold.Length];
        if (spans is null)
            return (bold, italic);
        foreach (var span in spans)
        {
            var start = Math.Clamp(span.Start, 0, bold.Length);
            var end = (int)Math.Clamp((long)span.Start + span.Length, start, bold.Length);
            for (var i = start; i < end; i++)
            {
                bold[i] = span.Bold ?? bold[i];
                italic[i] = span.Italic ?? italic[i];
            }
        }
        return (bold, italic);
    }

    /// <summary>The fewest spans, in order and not overlapping, that say what the two per-character lists do; null when they say nothing.</summary>
    public static IReadOnlyList<EmphasisSpan>? Collapse(IReadOnlyList<bool?> bold, IReadOnlyList<bool?> italic)
    {
        List<EmphasisSpan>? spans = null;
        var count = Math.Min(bold.Count, italic.Count);
        for (var i = 0; i < count;)
        {
            var start = i;
            var (b, it) = (bold[i], italic[i]);
            while (i < count && bold[i] == b && italic[i] == it)
                i++;
            if (b is not null || it is not null)
                (spans ??= []).Add(new EmphasisSpan(start, i - start, b, it));
        }
        return spans;
    }

    /// <summary><paramref name="spans"/> as they're stored: trimmed to the text, in order, merged, nothing that says nothing - null when that leaves none.</summary>
    public static IReadOnlyList<EmphasisSpan>? Normalize(IReadOnlyList<EmphasisSpan>? spans, int textLength)
    {
        if (spans is null || spans.Count == 0)
            return null;
        var (bold, italic) = Expand(spans, textLength);
        return Collapse(bold, italic);
    }

    /// <summary>True when the two say the same about every character of a text that long.</summary>
    public static bool Same(IReadOnlyList<EmphasisSpan>? a, IReadOnlyList<EmphasisSpan>? b, int textLength)
    {
        var (x, y) = (Normalize(a, textLength), Normalize(b, textLength));
        return x is null || y is null ? x is null && y is null : x.SequenceEqual(y);
    }
}
