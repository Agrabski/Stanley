using Stanley.EditorFramework;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.Rendering;

namespace Stanley.Editors.Tests;

/// <summary>
/// Fonts travel with the comic (docs/lettering-fonts.md §3): saving copies a font the comic is
/// lettered in into its <c>fonts/</c> folder when the font allows it, and says so - or why not;
/// opening reads that folder, and names the fonts that are nowhere to be had. These change which
/// fonts there are for the whole process, so they keep to family names nothing else uses.
/// </summary>
[Collection("Lettering fonts")]
public sealed class ComicFontsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("stanley-comic-fonts").FullName;

    public void Dispose()
    {
        ComicFonts.Use(null);
        Directory.Delete(_root, recursive: true);
    }

    /// <summary>A real font's bytes, standing in for one installed on the computer.</summary>
    private static byte[] FontBytes => Stanley.Rendering.BundledFonts.Faces().First(f => f.Family.Name == "Patrick Hand").Data;

    private static InstalledFont Font(FontEmbedding permission = FontEmbedding.Allowed) =>
        new([new FontFile("font-Regular.ttf", FontBytes)], permission);

    /// <summary>A new comic with one bubble lettered in <paramref name="family"/>, ready to save.</summary>
    private static (ComicProject Project, IReadOnlyList<(PageId, PageDocument)> Pages) Lettered(string family, Func<string, InstalledFont?> installed)
    {
        var project = ComicProject.CreateNew();
        project.Fonts.Installed = installed;
        var page = project.Pages[0];
        var editor = new PageEditorViewModel(new EditorHistory(), page.Bounds, page.Document);
        var panel = editor.Working.PanelOrder[0];
        var bounds = editor.PanelBounds(panel);
        var index = editor.CreateBubble(panel, new Point2D(bounds.MidX, bounds.MidY));
        editor.SetBubbleText(panel, index, "Zażółć gęślą jaźń");
        editor.SetBubbleFont(panel, index, family);
        Assert.Equal(family, editor.Working.Panels[panel].Bubbles[index].FontFamily);
        return (project, [(page.Id, editor.Working)]);
    }

    private string FontsDir(string saved, string family) => Path.Combine(saved, "fonts", family);

    [Fact]
    public void Saving_copies_an_installed_font_into_the_comic_and_says_so_once()
    {
        const string family = "Stanley Test Hand a41";
        var asked = 0;
        var (project, pages) = Lettered(family, f =>
        {
            asked++;
            return f == family ? Font() : null;
        });

        var saved = project.SaveAs(_root, pages);

        var file = Assert.Single(Directory.GetFiles(FontsDir(saved, family)));
        Assert.Equal("font-Regular.ttf", Path.GetFileName(file));
        Assert.Equal(FontBytes, File.ReadAllBytes(file));
        var note = Assert.Single(project.Fonts.TakeNotes());
        Assert.False(note.IsProblem);
        Assert.Contains($"\"{family}\" is now kept with the comic", note.Message, StringComparison.Ordinal);

        project.Save(pages); // every AutoSave after that
        project.Save(pages);
        Assert.Empty(project.Fonts.TakeNotes());
        Assert.Equal(1, asked);
    }

    [Theory]
    [InlineData(FontEmbedding.Restricted, "Stanley Test Restricted b52", "doesn't allow copies")]
    [InlineData(FontEmbedding.ViewOnly, "Stanley Test ViewOnly c63", "finished documents")]
    [InlineData(FontEmbedding.BitmapOnly, "Stanley Test Bitmap d74", "bitmaps")]
    public void A_font_that_may_not_be_copied_stays_on_the_computer_and_the_user_is_told_why_once(FontEmbedding permission, string family, string why)
    {
        var (project, pages) = Lettered(family, _ => Font(permission));

        var saved = project.SaveAs(_root, pages);

        Assert.False(Directory.Exists(Path.Combine(saved, "fonts")));
        var note = Assert.Single(project.Fonts.TakeNotes());
        Assert.True(note.IsProblem);
        Assert.Contains($"\"{family}\" isn't kept with the comic", note.Message, StringComparison.Ordinal);
        Assert.Contains(why, note.Message, StringComparison.Ordinal);

        project.Save(pages);
        Assert.Empty(project.Fonts.TakeNotes());

        // Nor again for the next issue, or the comic opened again, this session.
        var again = ComicProject.Open(saved);
        again.Fonts.Installed = _ => Font(permission);
        again.Save(pages);
        Assert.Empty(again.Fonts.TakeNotes());
        Assert.False(Directory.Exists(Path.Combine(saved, "fonts")));
    }

    [Fact]
    public void A_font_whose_file_cant_be_read_is_a_problem_too()
    {
        const string family = "Stanley Test Unreadable e85";
        var (project, pages) = Lettered(family, _ => new InstalledFont([], FontEmbedding.Allowed));

        project.SaveAs(_root, pages);

        var note = Assert.Single(project.Fonts.TakeNotes());
        Assert.True(note.IsProblem);
        Assert.Contains("couldn't be copied", note.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Fonts_that_come_with_Stanley_and_fonts_nobody_has_are_never_copied()
    {
        var (project, pages) = Lettered("Bangers", _ => throw new InvalidOperationException("a bundled font isn't looked for on the computer"));
        var saved = project.SaveAs(Path.Combine(_root, "bundled"), pages);
        Assert.False(Directory.Exists(Path.Combine(saved, "fonts")));
        Assert.Empty(project.Fonts.TakeNotes());

        (project, pages) = Lettered("Stanley Test Nowhere f96", _ => null);
        saved = project.SaveAs(Path.Combine(_root, "missing"), pages);
        Assert.False(Directory.Exists(Path.Combine(saved, "fonts")));
        Assert.Empty(project.Fonts.TakeNotes()); // said when the comic is opened, not at every save
    }

    [Fact]
    public void A_cloned_comic_letters_in_its_own_copy_of_a_font_this_computer_lacks()
    {
        const string family = "Stanley Test Travelling 0a7";
        var (project, pages) = Lettered(family, _ => Font());
        var saved = project.SaveAs(_root, pages);
        Assert.False(Lettering.IsAvailable(family));
        Assert.Equal(LetteringFonts.Inter, Lettering.Typeface(family).FamilyName);

        // "Another computer": the font isn't installed, but the comic's folder has it.
        var opened = ComicProject.Open(saved);
        var missing = ComicFonts.Use(opened);

        Assert.Empty(missing);
        Assert.True(Lettering.IsAvailable(family));
        Assert.True(Lettering.IsFromComic(family));
        Assert.Equal("Patrick Hand", Lettering.Typeface(family).FamilyName); // the file's own face, not the default
        Assert.Null(ComicFonts.MissingNote(missing));

        // The font box offers it under its own heading, between Stanley's and the computer's.
        var choice = LetteringFonts.Find(family);
        Assert.NotNull(choice);
        Assert.Equal(FontSource.Comic, choice.Source);
        var headings = LetteringFonts.BoxItems.OfType<FontHeading>().Select(h => h.Title).ToList();
        Assert.Equal(["Comes with Stanley", "In this comic", "On this computer"], headings);
        var items = LetteringFonts.BoxItems.ToList();
        Assert.True(items.IndexOf(choice) > items.FindIndex(i => i is FontHeading { Title: "In this comic" }));
        Assert.True(items.IndexOf(choice) < items.FindIndex(i => i is FontHeading { Title: "On this computer" }));

        // Saving it there doesn't look for the font on the computer or copy it again.
        opened.Fonts.Installed = _ => throw new InvalidOperationException("already kept with the comic");
        opened.Save(pages);
        Assert.Empty(opened.Fonts.TakeNotes());

        // The next comic doesn't have it.
        ComicFonts.Use(ComicProject.CreateNew());
        Assert.False(Lettering.IsAvailable(family));
        Assert.Null(LetteringFonts.Find(family));
        Assert.DoesNotContain("In this comic", LetteringFonts.BoxItems.OfType<FontHeading>().Select(h => h.Title));
    }

    [Fact]
    public void Opening_a_comic_names_the_fonts_that_are_nowhere_to_be_had()
    {
        const string family = "Stanley Test Lost 1b8";
        var (project, pages) = Lettered(family, _ => null);
        var saved = project.SaveAs(_root, pages);

        var missing = ComicFonts.Use(ComicProject.Open(saved));

        Assert.Equal([family], missing);
        var note = ComicFonts.MissingNote(missing);
        Assert.NotNull(note);
        Assert.Contains($"\"{family}\"", note, StringComparison.Ordinal);
        Assert.Contains("isn't on this computer or kept with the comic", note, StringComparison.Ordinal);
        Assert.Contains("Inter", note, StringComparison.Ordinal);
        Assert.StartsWith("Missing font: ", note, StringComparison.Ordinal); // what's wrong and which, first: the title bar is short
        Assert.StartsWith("Missing fonts: \"Lost A\", \"Lost B\" aren't", ComicFonts.MissingNote(["Lost A", "Lost B"]), StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_in_the_fonts_folder_that_isnt_a_font_leaves_its_font_missing()
    {
        const string family = "Stanley Test Pointer 2c9";
        var (project, pages) = Lettered(family, _ => null);
        var saved = project.SaveAs(_root, pages);
        Directory.CreateDirectory(FontsDir(saved, family));
        File.WriteAllText(Path.Combine(FontsDir(saved, family), "font-Regular.ttf"), "version https://git-lfs.github.com/spec/v1\n");

        var missing = ComicFonts.Use(ComicProject.Open(saved));

        Assert.Equal([family], missing);
        Assert.False(Lettering.IsAvailable(family));
    }

    [Fact]
    public void Save_As_takes_the_comics_fonts_along()
    {
        const string family = "Stanley Test Moving 3da";
        var (project, pages) = Lettered(family, _ => Font());
        project.SaveAs(Path.Combine(_root, "first"), pages);
        project.Fonts.Installed = _ => null; // gone from the computer since

        var second = project.SaveAs(Path.Combine(_root, "second"), pages);

        Assert.Single(Directory.GetFiles(FontsDir(second, family)));
    }

    [Fact]
    public void The_fonts_Stanley_ships_are_offered_first_each_with_what_its_for()
    {
        var first = LetteringFonts.BoxItems[0];
        Assert.True(first.IsHeading);
        Assert.Equal("Comes with Stanley", Assert.IsType<FontHeading>(first).Title);

        var bundled = LetteringFonts.Choices.TakeWhile(c => c.IsBundled).ToList();
        Assert.Equal([LetteringFonts.Inter, .. Stanley.Rendering.BundledFonts.Families.Select(f => f.Name)], bundled.Select(c => c.Name));
        Assert.Equal("dialogue", LetteringFonts.Find("Comic Neue")!.Note);
        Assert.Equal("shouting", LetteringFonts.Find("Bangers")!.Note);
        Assert.Equal("Bangers", LetteringFonts.AvaloniaFamily("Bangers").Name);
        Assert.Equal("Bangers", Lettering.Typeface("bangers").FamilyName);
        Assert.All(LetteringFonts.BoxItems.OfType<FontChoice>(), c => Assert.False(c.IsHeading));
    }
}
