using System.Globalization;
using System.Text.Json;

namespace Stanley.Localization;

/// <summary>
/// One language's translations: the English text is the key (docs/localisation.md). A text with no
/// entry reads in English, so a missing translation can never break anything.
/// </summary>
public sealed class Catalogue
{
    /// <summary>What separates a context from its English in a key: <c>"verb::Open"</c>.</summary>
    public const string ContextSeparator = "::";

    private readonly Dictionary<string, string[]> _entries;

    private Catalogue(string language, Dictionary<string, string[]> entries)
    {
        Language = language;
        _entries = entries;
        Numbers = NumbersOf(language);
    }

    /// <summary>
    /// How a number put into a text is written: Polish has a decimal comma (2,5 mm). Stanley is built with
    /// invariant globalization, so this is all of a culture there is - and only texts get it, never anything parsed back.
    /// </summary>
    public IFormatProvider Numbers { get; }

    private static IFormatProvider NumbersOf(string language)
    {
        if (language != Languages.Polish)
            return CultureInfo.InvariantCulture;
        var numbers = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
        numbers.NumberDecimalSeparator = ",";
        numbers.NumberGroupSeparator = "\u00A0";
        return numbers;
    }

    /// <summary>The language's code: <c>en</c>, <c>pl</c>.</summary>
    public string Language { get; }

    /// <summary>English: no entries, every text reads as written.</summary>
    public static Catalogue English { get; } = new(Languages.English, []);

    /// <summary>How many texts it translates.</summary>
    public int Count => _entries.Count;

    /// <summary>Every key it has an entry for.</summary>
    public IEnumerable<string> Keys => _entries.Keys;

    /// <summary>The key of <paramref name="english"/> said in <paramref name="context"/>.</summary>
    public static string Key(string english, string? context) =>
        string.IsNullOrEmpty(context) ? english : context + ContextSeparator + english;

    /// <summary>Whether <paramref name="key"/> has an entry.</summary>
    public bool Has(string key) => _entries.ContainsKey(key);

    /// <summary>How many forms <paramref name="key"/>'s entry has (one, or one per plural form), 0 without one.</summary>
    public int Forms(string key) => _entries.TryGetValue(key, out var forms) ? forms.Length : 0;

    /// <summary><paramref name="english"/> in this language, or itself.</summary>
    public string Translate(string english, string? context = null) =>
        _entries.TryGetValue(Key(english, context), out var forms) ? forms[0] : english;

    /// <summary>
    /// The phrase for <paramref name="count"/> things, still holding its <c>{0}</c>: in English
    /// <paramref name="one"/> for 1 and <paramref name="other"/> otherwise; in another language the form
    /// its entry under <paramref name="one"/> has for that count.
    /// </summary>
    public string Plural(long count, string one, string other)
    {
        if (_entries.TryGetValue(one, out var forms))
            return forms[Math.Min(PluralRules.Form(Language, count), forms.Length - 1)];
        return count == 1 ? one : other;
    }

    /// <summary>
    /// The catalogue built into Stanley for <paramref name="language"/>: every
    /// <c>Languages/&lt;language&gt;/*.json</c> merged. English, or a language there's nothing for, is <see cref="English"/>.
    /// </summary>
    public static Catalogue Load(string language)
    {
        if (language == Languages.English)
            return English;

        var assembly = typeof(Catalogue).Assembly;
        var prefix = $"Stanley.Languages/{language}/";
        var entries = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.Replace('\\', '/').StartsWith(prefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            using var reader = new StreamReader(stream);
            foreach (var (key, forms) in Parse(reader.ReadToEnd()))
                entries[key] = forms;
        }
        return entries.Count == 0 ? English : new Catalogue(language, entries);
    }

    /// <summary>A catalogue from JSON text (tests, tools).</summary>
    public static Catalogue FromJson(string language, params string[] json)
    {
        var entries = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var text in json)
        {
            foreach (var (key, forms) in Parse(text))
                entries[key] = forms;
        }
        return new Catalogue(language, entries);
    }

    /// <summary>
    /// A catalogue file's entries: an object of English to its translation - a string, or for a counted
    /// phrase an array with one string per plural form. An entry that's neither, or empty, is skipped (so it reads in English).
    /// </summary>
    public static IEnumerable<KeyValuePair<string, string[]>> Parse(string json)
    {
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            yield break;

        foreach (var property in document.RootElement.EnumerateObject())
        {
            string[]? forms = property.Value.ValueKind switch
            {
                JsonValueKind.String => [property.Value.GetString()!],
                JsonValueKind.Array when property.Value.EnumerateArray().All(v => v.ValueKind == JsonValueKind.String) =>
                    [.. property.Value.EnumerateArray().Select(v => v.GetString()!)],
                _ => null
            };
            if (forms is { Length: > 0 } && forms.All(f => f.Length > 0))
                yield return new(property.Name, forms);
        }
    }
}
