using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Storage;

namespace Stanley.ProjectModel.Tests;

/// <summary>A comic's <c>fonts/</c> folder (docs/lettering-fonts.md §3) and finding which fonts a comic is lettered in.</summary>
public class ProjectFontsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("stanley-font-tests").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private ProjectRepository NewProject() => ProjectRepository.Initialize(_root, "My Comic", new PageTrim(new PageSize(210, 297), 3));

    [Fact]
    public void A_font_file_lands_in_a_folder_named_after_its_family_and_comes_back()
    {
        var repository = NewProject();
        Assert.Empty(repository.LoadFonts());
        Assert.Empty(repository.ListFontFamilies());

        repository.SaveFont(new ProjectFontFile("Wild Words", "Wild Words-Regular.ttf", [1, 2, 3]));
        repository.SaveFont(new ProjectFontFile("Wild Words", "Wild Words-Bold.otf", [4, 5]));
        repository.SaveFont(new ProjectFontFile("Anime Ace", "Anime Ace-Regular.ttc", [6]));

        Assert.True(File.Exists(Path.Combine(_root, "fonts", "Wild Words", "Wild Words-Regular.ttf")));
        Assert.Equal(["Anime Ace", "Wild Words"], repository.ListFontFamilies());
        var fonts = new ProjectRepository(_root).LoadFonts();
        Assert.Equal(["Anime Ace-Regular.ttc", "Wild Words-Bold.otf", "Wild Words-Regular.ttf"], fonts.Select(f => f.FileName));
        Assert.Equal(["Anime Ace", "Wild Words", "Wild Words"], fonts.Select(f => f.Family));
        Assert.Equal([1, 2, 3], fonts[2].Data);
    }

    [Fact]
    public void A_font_already_there_is_left_as_it_is()
    {
        var repository = NewProject();
        repository.SaveFont(new ProjectFontFile("Wild Words", "Wild Words-Regular.ttf", [1, 2, 3]));

        repository.SaveFont(new ProjectFontFile("Wild Words", "Wild Words-Regular.ttf", [9, 9]));

        Assert.Equal([1, 2, 3], Assert.Single(repository.LoadFonts()).Data);
    }

    [Fact]
    public void Only_font_files_in_a_familys_folder_count()
    {
        var repository = NewProject();
        var folder = Directory.CreateDirectory(Path.Combine(_root, "fonts", "Wild Words")).FullName;
        File.WriteAllText(Path.Combine(folder, "LICENSE.txt"), "Free for comics");
        File.WriteAllBytes(Path.Combine(_root, "fonts", "Loose.ttf"), [1]);
        Directory.CreateDirectory(Path.Combine(_root, "fonts", "Empty"));

        Assert.Empty(repository.LoadFonts());
        Assert.Empty(repository.ListFontFamilies());

        File.WriteAllBytes(Path.Combine(folder, "WildWords.TTF"), [1]);
        Assert.Equal("WildWords.TTF", Assert.Single(repository.LoadFonts()).FileName);
        Assert.Equal(["Wild Words"], repository.ListFontFamilies());
    }

    [Theory]
    [InlineData("Wild Words", "../escape.ttf")]
    [InlineData("Wild Words", "notes.txt")]
    [InlineData("../elsewhere", "font.ttf")]
    [InlineData("..", "font.ttf")]
    [InlineData("", "font.ttf")]
    public void A_font_cant_be_written_outside_its_folder_or_under_another_kind_of_name(string family, string fileName)
    {
        var repository = NewProject();

        Assert.Throws<ArgumentException>(() => repository.SaveFont(new ProjectFontFile(family, fileName, [1])));
    }

    [Fact]
    public void A_new_project_tells_git_that_fonts_are_binary_but_not_LFS()
    {
        NewProject();

        var attributes = File.ReadAllLines(Path.Combine(_root, ".gitattributes"));
        Assert.Contains("*.png filter=lfs diff=lfs merge=lfs -text", attributes);
        Assert.Contains("*.ttf binary", attributes);
        Assert.Contains("*.otf binary", attributes);
        Assert.Contains("*.ttc binary", attributes);
    }

    [Fact]
    public void The_fonts_a_panel_is_lettered_in_are_its_bubbles_and_its_texts_even_inside_groups()
    {
        var bubbleShape = new BubbleShape(PanelShapes.Rectangle(new Rect2D(0, 0, 10, 10)).Anchors);
        var black = ColorValue.FromHex("#000000");
        TextElement Text(string? family) => new(ElementId.New(), ElementLayer.Foreground, new Rect2D(0, 0, 10, 10), "Hi", new TextStyle(10, black, FontFamily: family));
        var panel = new Panel(PanelId.New(), PanelShapes.Rectangle(new Rect2D(0, 0, 50, 50)), null, [],
            [
                new Bubble(BubbleId.New(), bubbleShape, BubbleStylePreset.Speech, [], "Hello", FontFamily: "Bangers"),
                new Bubble(BubbleId.New(), bubbleShape, BubbleStylePreset.Speech, [], "Hello") // the default font has no name
            ],
            [
                Text("Wild Words"),
                Text(null),
                new GroupElement(ElementId.New(), ElementLayer.Foreground, [Text("Anime Ace"), new GroupElement(ElementId.New(), ElementLayer.Foreground, [Text(" bangers ")])])
            ]);

        Assert.Equal(["Bangers", "Wild Words", "Anime Ace", " bangers "], LetteringUse.Families(panel));
        Assert.Equal(["Anime Ace", "Bangers", "Wild Words"], LetteringUse.Distinct(LetteringUse.Families(panel)));
    }
}
