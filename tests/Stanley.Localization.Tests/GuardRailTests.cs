using System.Text.RegularExpressions;

namespace Stanley.Localization.Tests;

/// <summary>
/// What keeps the UI translated (docs/localisation.md §6): every text a user reads goes through
/// <c>T</c> / <c>{l:T}</c>, and every text that does has its Polish. Read from the source and the
/// catalogue files, so a string added without either fails here rather than showing up in English
/// in a Polish window.
/// </summary>
public sealed partial class GuardRailTests
{
    /// <summary>The XAML files not converted yet, one path a line. It only ever shrinks: convert a file, take its line out.</summary>
    private static string BaselinePath => Path.Combine(SourceStrings.Root, "tests", "Stanley.Localization.Tests", "untranslated-xaml.txt");

    private static HashSet<string> Baseline() =>
        [.. File.ReadAllLines(BaselinePath).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#'))];

    [Fact]
    public void Xaml_texts_go_through_the_markup_extension()
    {
        var baseline = Baseline();
        var problems = new List<string>();
        foreach (var file in SourceStrings.Files("src", ".axaml"))
        {
            var relative = SourceStrings.Relative(file);
            if (baseline.Contains(relative))
                continue;
            var source = File.ReadAllText(file);
            problems.AddRange(SourceStrings.LiteralsInXaml(source).Select(literal => $"{relative}: {literal}"));
            if (SourceStrings.UnreadableExtensions(source) > 0)
                problems.Add($"{relative}: an {{l:T}} not written as {{l:T 'text'}} or {{l:T 'text', Context=word}}, which is the only way the catalogues' checks can read it");
        }

        Assert.True(problems.Count == 0,
            "These texts are written straight into XAML. Put each through the UI's language - Content=\"{l:T 'Delete'}\" - and add its Polish " +
            "to the area's catalogue (docs/localisation.md §3):\n  " + string.Join("\n  ", problems));
    }

    [Fact]
    public void The_baseline_lists_only_files_that_still_need_converting()
    {
        var done = Baseline()
            .Where(relative => !File.Exists(Path.Combine(SourceStrings.Root, relative))
                || SourceStrings.LiteralsInXaml(File.ReadAllText(Path.Combine(SourceStrings.Root, relative))).Count == 0)
            .Order().ToList();

        Assert.True(done.Count == 0,
            "These files have no untranslated text left (or are gone): take their lines out of tests/Stanley.Localization.Tests/untranslated-xaml.txt, " +
            "so that nothing written straight into them later slips through:\n  " + string.Join("\n  ", done));
    }

    [Theory]
    [MemberData(nameof(Areas.Names), MemberType = typeof(Areas))]
    public void Every_text_an_area_shows_has_its_Polish(string areaName)
    {
        var area = Areas.Named(areaName);
        var polish = CatalogueFiles.All("pl");

        var missing = Areas.Strings(area).Where(s => !polish.ContainsKey(s.Key))
            .GroupBy(s => s.Key).Select(g => $"{Quote(g.Key)}  ({g.First().File})").Order().ToList();

        Assert.True(missing.Count == 0,
            $"No Polish for these texts of the {area.Name} area: add them to src/Stanley.Localization/Languages/pl/{area.Catalogue} " +
            "(STANLEY_UNTRANSLATED=1 writes them out ready to paste - docs/localisation.md §6):\n  " + string.Join("\n  ", missing));
    }

    [Fact]
    public void Counted_phrases_have_every_plural_form_and_plain_texts_one()
    {
        var used = SourceStrings.In("src");
        var problems = new List<string>();
        foreach (var language in CatalogueFiles.Languages)
        {
            var entries = CatalogueFiles.All(language);
            var plural = used.Where(s => s.IsPlural).Select(s => s.Key).ToHashSet();
            var plain = used.Where(s => !s.IsPlural).Select(s => s.Key).ToHashSet();
            foreach (var (key, forms) in entries)
            {
                if (plural.Contains(key) && forms.Length != PluralRules.Count(language))
                    problems.Add($"{language}: {Quote(key)} is counted (Tn) and needs {PluralRules.Count(language)} forms in an array, not {forms.Length}");
                if (plain.Contains(key) && !plural.Contains(key) && forms.Length != 1)
                    problems.Add($"{language}: {Quote(key)} isn't counted, so it has one form, not an array of {forms.Length}");
            }
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void A_translation_keeps_its_texts_placeholders_and_edges()
    {
        var problems = new List<string>();
        foreach (var language in CatalogueFiles.Languages)
        {
            foreach (var file in CatalogueFiles.Files(language))
            {
                foreach (var (key, forms) in CatalogueFiles.Read(file))
                {
                    var english = key.Contains(Catalogue.ContextSeparator, StringComparison.Ordinal) ? key[(key.IndexOf(Catalogue.ContextSeparator, StringComparison.Ordinal) + 2)..] : key;
                    foreach (var form in forms)
                    {
                        var where = $"{SourceStrings.Relative(file)}: {Quote(key)}";
                        if (form.Length == 0)
                            problems.Add($"{where} is empty");
                        // A counted phrase always has {0}, its count, to use or leave out ("The one page").
                        bool Counts(string p) => forms.Length == 1 || p != "0";
                        var extra = Placeholders(form).Except(Placeholders(english)).Where(Counts).ToList();
                        var lost = Placeholders(english).Except(Placeholders(form)).Where(Counts).ToList();
                        if (extra.Count > 0 || lost.Count > 0)
                            problems.Add($"{where} -> {Quote(form)}: placeholders differ ({string.Join(", ", extra.Select(p => "+{" + p + "}").Concat(lost.Select(p => "-{" + p + "}")))})");
                        if (Edge(english, start: true) != Edge(form, start: true) || Edge(english, start: false) != Edge(form, start: false))
                            problems.Add($"{where} -> {Quote(form)}: the spaces or line breaks at its ends differ");
                        if (english.EndsWith('…') != form.EndsWith('…') && !english.EndsWith("...", StringComparison.Ordinal))
                            problems.Add($"{where} -> {Quote(form)}: one ends with … and the other doesn't (… on a button says a dialog follows)");
                    }
                }
            }
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void Catalogues_are_sorted_and_agree_with_each_other()
    {
        var problems = new List<string>();
        foreach (var language in CatalogueFiles.Languages)
        {
            var seen = new Dictionary<string, (string File, string[] Forms)>(StringComparer.Ordinal);
            foreach (var file in CatalogueFiles.Files(language))
            {
                var relative = SourceStrings.Relative(file);
                var entries = CatalogueFiles.Read(file);
                var keys = entries.Select(e => e.Key).ToList();
                if (!keys.SequenceEqual(keys.Order(StringComparer.Ordinal)))
                    problems.Add($"{relative}: keys aren't in order (ordinal, as `sort` with LC_ALL=C gives) - the first out of place is {Quote(keys.Zip(keys.Order(StringComparer.Ordinal)).First(p => p.First != p.Second).First)}");
                if (keys.Distinct(StringComparer.Ordinal).Count() != keys.Count)
                    problems.Add($"{relative}: {Quote(keys.GroupBy(k => k).First(g => g.Count() > 1).Key)} is there twice");
                foreach (var (key, forms) in entries)
                {
                    if (seen.TryGetValue(key, out var other) && !other.Forms.SequenceEqual(forms))
                        problems.Add($"{Quote(key)} is {Quote(forms[0])} in {relative} but {Quote(other.Forms[0])} in {other.File}: one text, one translation - use a context (Tc) if they really differ");
                    seen[key] = (relative, forms);
                }
            }
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void Every_catalogue_entry_is_a_text_the_source_still_shows()
    {
        var used = SourceStrings.In("src").Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
        var stale = CatalogueFiles.Languages.SelectMany(CatalogueFiles.Files)
            .SelectMany(file => CatalogueFiles.Read(file).Where(e => !used.Contains(e.Key)).Select(e => $"{SourceStrings.Relative(file)}: {Quote(e.Key)}"))
            .ToList();

        Assert.True(stale.Count == 0,
            "These entries translate texts nothing shows any more (reworded or removed in the source - the English is the key):\n  " + string.Join("\n  ", stale));
    }

    [Fact]
    public void No_static_translates_when_its_type_loads()
    {
        var found = SourceStrings.Files("src", ".cs")
            .SelectMany(file => SourceStrings.TranslatedStatics(File.ReadAllText(file)).Select(line => $"{SourceStrings.Relative(file)}: {line}"))
            .ToList();

        Assert.True(found.Count == 0,
            "A static initializer runs once, whenever its type is first touched - before the language is set, or inside one test's language for all the rest. " +
            "Keep the English there, marked N(\"...\"), and translate where it's shown with T(name) (docs/localisation.md §3):\n  " + string.Join("\n  ", found));
    }

    /// <summary>
    /// Not a check: with <c>STANLEY_UNTRANSLATED=1</c> set, writes every text without Polish to
    /// <c>untranslated-&lt;area&gt;.json</c> beside the test binaries, as catalogue entries ready to fill in.
    /// </summary>
    [Fact]
    public void Untranslated_texts_can_be_written_out()
    {
        if (Environment.GetEnvironmentVariable("STANLEY_UNTRANSLATED") is not { Length: > 0 })
            return;

        var polish = CatalogueFiles.All("pl");
        foreach (var area in Areas.All)
        {
            var missing = Areas.Strings(area).Where(s => !polish.ContainsKey(s.Key)).GroupBy(s => s.Key).OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
            var lines = missing.Select(g => g.Any(s => s.IsPlural)
                ? $"  {Json(g.Key)}: [\"\", \"\", \"\"]"
                : $"  {Json(g.Key)}: \"\"");
            var path = Path.Combine(AppContext.BaseDirectory, $"untranslated-{area.Name}.json");
            File.WriteAllText(path, "{\n" + string.Join(",\n", lines) + "\n}\n");
            TestContext.Current.TestOutputHelper?.WriteLine($"{missing.Count} without Polish in {area.Name}: {path}");
        }
    }

    private static string Json(string text) => "\"" + System.Text.Json.JsonEncodedText.Encode(text, System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping) + "\"";

    private static string Quote(string text) => "\"" + text.Replace("\n", "\\n") + "\"";

    private static IEnumerable<string> Placeholders(string text) =>
        Placeholder().Matches(text.Replace("{{", "").Replace("}}", "")).Select(m => m.Groups[1].Value).Distinct().Order();

    private static string Edge(string text, bool start)
    {
        var trimmed = start ? text.TrimStart() : text.TrimEnd();
        return start ? text[..(text.Length - trimmed.Length)] : text[trimmed.Length..];
    }

    [GeneratedRegex(@"\{(\d+)(?:[,:][^}]*)?\}")]
    private static partial Regex Placeholder();
}
