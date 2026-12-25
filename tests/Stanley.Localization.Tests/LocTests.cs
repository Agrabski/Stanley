namespace Stanley.Localization.Tests;

/// <summary>The UI's language (docs/localisation.md): English is the key, a missing entry reads in English, and tests read English on any machine.</summary>
public sealed class LocTests
{
    private static readonly Catalogue Polish = Catalogue.FromJson("pl", """
        {
          "Delete": "Usuń",
          "Saved to {0}": "Zapisano w {0}",
          "verb::Open": "Otwórz",
          "state::Open": "Otwarty",
          "{0} page": ["{0} strona", "{0} strony", "{0} stron"],
          "{0:0.#} mm bleed": "spad {0:0.#} mm",
          "Too many {0} {1}": "Za dużo {0} {1} {2}"
        }
        """);

    [Fact]
    public void Nothing_set_means_English_whatever_the_machine_speaks()
    {
        Assert.Equal("en", Loc.Language);
        Assert.Equal("Delete", Loc.T("Delete"));
        Assert.Equal("Saved to /comics/a", Loc.T("Saved to {0}", "/comics/a"));
        Assert.Equal("1 page", Loc.Tn(1, "{0} page", "{0} pages"));
        Assert.Equal("3 pages", Loc.Tn(3, "{0} page", "{0} pages"));
        Assert.Equal("Open", Loc.Tc("verb", "Open"));
        Assert.Equal("share that", Loc.N("share that"));
    }

    [Fact]
    public void A_text_reads_in_the_language_and_one_without_an_entry_in_English()
    {
        using (Loc.Scope(Polish))
        {
            Assert.Equal("pl", Loc.Language);
            Assert.Equal("Usuń", Loc.T("Delete"));
            Assert.Equal("Zapisano w /komiksy/a", Loc.T("Saved to {0}", "/komiksy/a"));
            Assert.Equal("Not translated yet", Loc.T("Not translated yet"));
            Assert.Equal("Not {0} yet", Loc.T("Not {0} yet")); // no arguments: nothing to fill in, braces stay
        }
        Assert.Equal("Delete", Loc.T("Delete")); // the scope is over
    }

    [Fact]
    public void A_context_tells_two_uses_of_a_word_apart()
    {
        using var _ = Loc.Scope(Polish);

        Assert.Equal("Otwórz", Loc.Tc("verb", "Open"));
        Assert.Equal("Otwarty", Loc.Tc("state", "Open"));
        Assert.Equal("Open", Loc.T("Open")); // no entry without a context
        Assert.Equal("verb::Open", Catalogue.Key("Open", "verb"));
    }

    [Theory]
    [InlineData(0, "0 stron")]
    [InlineData(1, "1 strona")]
    [InlineData(2, "2 strony")]
    [InlineData(4, "4 strony")]
    [InlineData(5, "5 stron")]
    [InlineData(11, "11 stron")]
    [InlineData(12, "12 stron")]
    [InlineData(14, "14 stron")]
    [InlineData(21, "21 stron")]
    [InlineData(22, "22 strony")]
    [InlineData(25, "25 stron")]
    [InlineData(101, "101 stron")]
    [InlineData(112, "112 stron")]
    [InlineData(122, "122 strony")]
    public void Polish_counts_in_three_forms(int count, string expected)
    {
        using var _ = Loc.Scope(Polish);

        Assert.Equal(expected, Loc.Tn(count, "{0} page", "{0} pages"));
    }

    [Fact]
    public void A_counted_phrase_without_an_entry_counts_in_English()
    {
        using var _ = Loc.Scope(Polish);

        Assert.Equal("1 bubble", Loc.Tn(1, "{0} bubble", "{0} bubbles"));
        Assert.Equal("5 bubbles", Loc.Tn(5, "{0} bubble", "{0} bubbles"));
        Assert.Equal("5 bubbles in Ann", Loc.Tn(5, "{0} bubble in {1}", "{0} bubbles in {1}", "Ann"));
    }

    [Fact]
    public void Numbers_in_a_text_are_written_the_languages_way()
    {
        Assert.Equal("2.5 mm bleed", Loc.T("{0:0.#} mm bleed", 2.5));
        using var _ = Loc.Scope(Polish);
        Assert.Equal("spad 2,5 mm", Loc.T("{0:0.#} mm bleed", 2.5));
        Assert.Equal("23.12.2026 14:05", Loc.ShortDateTime(new DateTime(2026, 12, 23, 14, 5, 0)));
    }

    [Fact]
    public void A_translation_with_a_placeholder_too_many_shows_raw_rather_than_failing()
    {
        using var _ = Loc.Scope(Polish);

        Assert.Equal("Za dużo {0} {1} {2}", Loc.T("Too many {0} {1}", "a", "b"));
    }

    [Fact]
    public void A_scope_is_this_tests_own_and_the_tests_beside_it_stay_in_English()
    {
        using var _ = Loc.Scope(Polish);
        var elsewhere = "";
        var thread = new Thread(() => elsewhere = Loc.T("Delete"));
        using (ExecutionContext.SuppressFlow()) // a thread that isn't this test's doing, like another test's
            thread.Start();
        thread.Join();

        Assert.Equal("Usuń", Loc.T("Delete"));
        Assert.Equal("Delete", elsewhere);
    }

    [Fact]
    public void The_built_in_Polish_loads_and_an_unknown_language_is_English()
    {
        var polish = Catalogue.Load("pl");

        Assert.Equal("pl", polish.Language);
        Assert.True(polish.Count > 100);
        Assert.Equal("Anuluj", polish.Translate("Cancel"));
        Assert.Same(Catalogue.English, Catalogue.Load("en"));
        Assert.Same(Catalogue.English, Catalogue.Load("tlh"));
    }

    [Fact]
    public void A_catalogue_entry_that_isnt_text_is_skipped()
    {
        var catalogue = Catalogue.FromJson("pl", """{ "A": "", "B": 3, "C": ["x", ""], "D": [], "E": "e" }""");

        Assert.Equal(["E"], catalogue.Keys);
    }

    [Theory]
    [InlineData(null, "pl", "pl")] // System default on a Polish system
    [InlineData(null, "de", "en")] // a language Stanley doesn't have
    [InlineData(null, null, "en")]
    [InlineData("en", "pl", "en")] // chosen beats the system
    [InlineData("pl", "en", "pl")]
    [InlineData("xx", "pl", "pl")] // a setting from a version with more languages
    public void The_chosen_language_wins_then_the_systems_then_English(string? chosen, string? system, string expected) =>
        Assert.Equal(expected, Languages.Resolve(chosen, system));

    [Theory]
    [InlineData("pl_PL.UTF-8", "pl")]
    [InlineData("pl-PL", "pl")]
    [InlineData("pl", "pl")]
    [InlineData("en_GB.utf8@euro", "en")]
    [InlineData("C", null)]
    [InlineData("POSIX", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void A_locale_name_gives_its_language(string? locale, string? expected) =>
        Assert.Equal(expected, SystemLanguage.FromLocaleName(locale));

    [Fact]
    public void The_locale_environment_is_read_in_gettexts_order()
    {
        static Func<string, string?> Env(params (string Name, string Value)[] set) => name => set.FirstOrDefault(s => s.Name == name).Value;

        Assert.Equal("pl", SystemLanguage.FromEnvironment(Env(("LANG", "pl_PL.UTF-8"))));
        Assert.Equal("en", SystemLanguage.FromEnvironment(Env(("LANG", "pl_PL.UTF-8"), ("LC_ALL", "en_US.UTF-8"))));
        Assert.Equal("pl", SystemLanguage.FromEnvironment(Env(("LANGUAGE", "pl:en"), ("LANG", "en_US.UTF-8"))));
        Assert.Equal("pl", SystemLanguage.FromEnvironment(Env(("LC_ALL", "C"), ("LANG", "pl_PL"))));
        Assert.Null(SystemLanguage.FromEnvironment(Env()));
    }

    [Fact]
    public void Windows_and_macOS_answers_are_read_too()
    {
        Assert.Equal("pl", SystemLanguage.FromWindowsLanguageId(0x0415));
        Assert.Equal("en", SystemLanguage.FromWindowsLanguageId(0x0809));
        Assert.Null(SystemLanguage.FromWindowsLanguageId(0x0407));
        Assert.Equal("pl", SystemLanguage.FromMacLanguages("(\n    \"pl-PL\",\n    \"en-GB\"\n)\n"));
        Assert.Null(SystemLanguage.FromMacLanguages(""));
    }
}
