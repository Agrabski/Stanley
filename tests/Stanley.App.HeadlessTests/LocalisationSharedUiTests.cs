using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.App.Documents;
using Stanley.Editors;
using Stanley.Localization;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Objects;

namespace Stanley.App.HeadlessTests;

/// <summary>
/// What the editors share reads in Polish (docs/localisation.md; the <c>editors-shared</c> catalogue): the
/// shortcut names in File › Options, My Assets' own words, export's messages and the untitled comic's name -
/// which stays "Untitled comic" in what's saved.
/// </summary>
[Collection("Page Editor Tests")]
public sealed class LocalisationSharedUiTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "stanley-polish-shared-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    private static List<string> Texts(Control root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();

    private static void Snapshot(MainWindow window, string name)
    {
        if (Environment.GetEnvironmentVariable("STANLEY_SNAPSHOTS") is not { Length: > 0 } folder)
            return;
        Dispatcher.UIThread.RunJobs();
        Directory.CreateDirectory(folder);
        using var frame = window.CaptureRenderedFrame();
        frame?.Save(Path.Combine(folder, name + ".png"));
    }

    [Fact]
    public void Options_lists_the_keyboard_shortcuts_under_their_Polish_names()
    {
        using var polish = Loc.Scope(Languages.Polish);
        var window = CanvasLayoutHarness.Open(layout: InterfaceLayout.Ribbon);
        window.ViewModel.ShowBackstage(BackstagePage.Options);
        Dispatcher.UIThread.RunJobs();

        var groups = window.ViewModel.Shortcuts.Groups;
        Assert.Equal(["Komiks", "Edycja", "Rozmieszczanie", "Liternictwo", "Narzędzia", "Zaznaczona postać", "Powiększenie", "Klawiatura"], groups.Select(g => g.Name));
        var names = groups.SelectMany(g => g.Rows).Select(r => r.Name).ToList();
        Assert.Contains("Nowy komiks", names);
        Assert.Contains("Wyrównaj do lewej", names);
        Assert.Contains("Widok z boku", names);
        Assert.DoesNotContain("Align left", names);
        Assert.Equal("Save", KeyboardShortcuts.Current["Save"].Name); // the table itself, and the ids settings are saved under, stay English

        var backstage = window.GetVisualDescendants().OfType<Backstage>().Single();
        backstage.GetVisualDescendants().OfType<Expander>().Single(e => e.Name == "ShortcutsExpander").IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        var shown = Texts(backstage);
        Snapshot(window, "pl-file-options-shortcuts");
        Assert.Contains("Rozmieszczanie", shown);
        Assert.Contains("Wyrównaj do lewej", shown);

        // Why a key can't be had is said in Polish too, naming the shortcut as the list does.
        var problem = KeyboardShortcuts.ProblemWith(KeyboardShortcuts.Current["Save"], new Avalonia.Input.KeyGesture(Avalonia.Input.Key.S));
        Assert.Equal("Polecenie „Zapisz” działa także podczas pisania, więc wymaga klawisza Ctrl, Alt albo klawisza funkcyjnego.", problem);
        window.Close();
    }

    [Fact]
    public void A_comic_nobody_has_named_is_shown_in_Polish_and_saved_as_Untitled_comic()
    {
        using var polish = Loc.Scope(Languages.Polish);
        var window = CanvasLayoutHarness.Open(layout: InterfaceLayout.Ribbon);

        Assert.StartsWith("Komiks bez tytułu – ", window.ViewModel.DocumentCaption);
        Assert.StartsWith("Komiks bez tytułu", window.ViewModel.WindowTitle);
        Assert.Equal(ComicProject.UntitledTitle, window.ViewModel.DocumentTitle); // what's saved, and what the code compares against
        window.Close();
    }

    [Fact]
    public void Exports_qualities_and_page_range_problems_read_in_Polish()
    {
        using (Loc.Scope(Languages.Polish))
        {
            var window = CanvasLayoutHarness.Open(layout: InterfaceLayout.Ribbon);
            window.ViewModel.ShowBackstage(BackstagePage.Export);
            Dispatcher.UIThread.RunJobs();

            var print = window.ViewModel.ExportQualities.Single(q => q.Dpi == 300);
            Assert.Equal("Druk (300 dpi)", print.Name);
            Assert.Equal("tego wymagają drukarnie", print.Hint);
            Assert.False(PageRanges.TryParse("9", 2, out _, out var problem));
            Assert.Equal("Nie ma strony 9: komiks ma 2 strony.", problem);
            Assert.False(PageRanges.TryParse("x", 2, out _, out problem));
            Assert.Equal("„x” to nie numer strony. Podaj strony w postaci 1-3,7.", problem);
            window.Close();
        }

        // The command line never sets a language, so it reads what it always did.
        Assert.Equal("Print (300 dpi)", ExportQuality.Print.ToString());
        Assert.False(PageRanges.TryParse("9", 2, out _, out var english));
        Assert.Equal("There's no page 9: the comic has 2 pages.", english);
    }

    [Fact]
    public void The_font_boxs_headings_are_translated_when_read_so_the_kept_list_serves_any_language()
    {
        var heading = LetteringFonts.BoxItems.OfType<FontHeading>().First();
        Assert.Equal("Comes with Stanley", heading.Title);

        using (Loc.Scope(Languages.Polish))
        {
            Assert.Equal("Dołączone do Stanleya", heading.Title);
            Assert.Equal("Wyglądają tak samo na każdym komputerze", heading.Tip);
            Assert.Equal("domyślna", LetteringFonts.Choices.First(c => c.IsDefault).Note);
            Assert.Equal("Prostopadłościan", SolidChoices.Name(Stanley.ProjectModel.Geometry.SolidKind.Box));
        }
        Assert.Equal("Comes with Stanley", heading.Title);
    }

    [Fact]
    public void My_Assets_counts_kinds_and_asks_in_Polish()
    {
        using var polish = Loc.Scope(Languages.Polish);
        var library = new MyAssetsLibrary(_folder);
        library.KeepCharacter(CharacterDefinition.Create("Ala"));
        library.KeepObjectGroup(new ObjectGroup(ObjectGroupId.New(), "Drzewko", []));
        var window = CanvasLayoutHarness.Open(library, InterfaceLayout.Ribbon);
        window.ViewModel.ShowBackstage(BackstagePage.MyAssets);
        Dispatcher.UIThread.RunJobs();
        var page = window.ViewModel.MyAssetsPage!;

        Assert.Equal("Wszystkie (2)", page.AllText);
        Assert.Equal("Postacie (1)", page.CharactersText);
        Assert.Equal("Grupy obiektów (1)", page.ObjectGroupsText);
        Assert.StartsWith("Klikaj elementy", page.PickHint);
        Assert.Equal("Grupa obiektów", AssetPreview.TextOf(AssetKind.ObjectGroup));
        Assert.Equal("Nowy zestaw", library.NextPackName(Loc.T("New pack")));

        page.RemoveCommand.Execute(page.Tiles.First(t => t.IsCharacter));
        Assert.Equal("Usunąć postać „Ala” z Moich zasobów? Komiksy, które jej używają, zachowają własną kopię.", page.RemovalQuestion);
        Assert.Equal("Usuń", page.ConfirmRemoveText);
        Snapshot(window, "pl-file-myassets-kept");
        window.Close();
    }
}
