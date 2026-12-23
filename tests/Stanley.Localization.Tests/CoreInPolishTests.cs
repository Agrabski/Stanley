using Stanley.Editing;
using Stanley.ProjectModel;
using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Sharing;
using Stanley.StickerLibrary;
using Library = Stanley.StickerLibrary.StickerLibrary;

namespace Stanley.Localization.Tests;

/// <summary>
/// What the projects under the UI say in Polish (docs/localisation.md §3): why an edit was refused, what the
/// galleries call a style or a shape, the names in the library's data - and what stays as it's written
/// because it's saved, compared, or the user's own.
/// </summary>
public sealed class CoreInPolishTests
{
    [Fact]
    public void A_refused_edit_says_why_in_Polish_with_its_numbers_in()
    {
        var bubble = BubbleEditing.Create(new Rect2D(10, 10, 40, 20), BubbleStylePreset.Speech).Value;
        Assert.StartsWith("A bubble must be at least ", BubbleEditing.Resize(bubble, new Rect2D(10, 10, 1, 1)).Error);

        using var polish = Loc.Scope(Languages.Polish);

        var refused = BubbleEditing.Resize(bubble, new Rect2D(10, 10, 1, 1));
        Assert.False(refused.IsValid);
        Assert.StartsWith("Dymek musi mieć co najmniej ", refused.Error);
        Assert.DoesNotContain("{0}", refused.Error);
        Assert.Equal("Rozmiar czcionki musi mieścić się między 1 a 1638 pkt.", TextEditing.SizeRangeError);
    }

    [Fact]
    public void Names_made_where_they_are_asked_for_come_in_Polish()
    {
        using var polish = Loc.Scope(Languages.Polish);

        Assert.Equal("Krzyk", BubbleStylePresets.Name(BubbleStylePreset.Shout));
        Assert.Equal("Chmurka myśli", PanelShapeEditing.Name(PanelKind.Cloud));
        Assert.Equal("Okładka", TitlePages.Name(TitlePageDesign.Cover));
        Assert.Equal("Efekt dźwiękowy", TextStylePresets.Name(TextStylePreset.SoundEffect));
        Assert.Equal("Ten komiks powstał w nowszej wersji Stanleya. Zaktualizuj Stanleya, aby go edytować.", ProjectFormat.NewerMessage);
        Assert.Equal("To nie jest plik z zasobami Stanleya albo jest uszkodzony. Niczego nie dodano.", ShareFileException.Damaged("zip64").Message);
    }

    [Fact]
    public void Names_in_tables_stay_English_until_they_are_shown()
    {
        using var polish = Loc.Scope(Languages.Polish);

        // Found, compared and made into control names by these: only T(name), where it's shown, is Polish.
        Assert.Equal("Stand", PosePresets.All[0].Name);
        Assert.Equal("Stoi", Loc.T(PosePresets.All[0].Name));
        Assert.Equal("Wesoła", Loc.T(ExpressionPresets.Get(ExpressionPreset.Happy).Name));
        Assert.Equal("Trzy rzędy", Loc.T(PanelLayoutPresets.All.Single(p => p.Name == "Three tiers").Name));
        Assert.Equal("Grzywka", Loc.T(StickerSlots.Get(StickerSlots.HairFringe).Label));
        Assert.Equal("Near arm", BodyParts.Label(BodyPart.RightArm, ViewAngle.Profile, mirrored: false));
        Assert.Equal("Bliższa ręka", Loc.T(BodyParts.Label(BodyPart.RightArm, ViewAngle.Profile, mirrored: false)));
        // A slot of the user's own has only the name they gave it.
        Assert.Equal("jetpack", Loc.T(StickerSlots.Get("jetpack").Label));
    }

    [Fact]
    public void A_new_title_page_starts_with_Polish_words_around_the_same_fields()
    {
        Assert.Equal("Issue #{issue}", TitlePages.DefaultWords.Subtitle);

        using var polish = Loc.Scope(Languages.Polish);

        Assert.Equal("{title}", TitlePages.DefaultWords.Title);
        Assert.Equal("Zeszyt nr {issue}", TitlePages.DefaultWords.Subtitle);
    }

    [Fact]
    public void A_library_sticker_is_named_in_Polish_and_stored_as_ever()
    {
        using var polish = Loc.Scope(Languages.Polish);
        var hoodie = Library.Find("top/hoodie")!;

        Assert.Equal("Hoodie", hoodie.Name);
        Assert.Equal("Bluza z kapturem", hoodie.DisplayName);
        // The same English word, said of different things.
        Assert.Equal("Długie", Library.Find("hairSides/long")!.DisplayName);
        Assert.Equal("Długi", Library.Find("hairBack/long")!.DisplayName);

        var worn = hoodie.Instantiate().Sticker;
        Assert.Equal("Hoodie", worn.Name);
        Assert.Equal("library:top/hoodie", worn.Source);
        Assert.Equal("Bluza z kapturem", Library.DisplayName(worn));
    }

    [Fact]
    public void A_sticker_of_the_users_own_keeps_the_name_they_gave_it()
    {
        using var polish = Loc.Scope(Languages.Polish);
        var copy = Library.Find("top/hoodie")!.Instantiate().Sticker;

        Assert.Equal("Old favourite", Library.DisplayName(copy with { Name = "Old favourite" }));
        // Their own sticker, called what a library one happens to be called.
        Assert.Equal("Hoodie", Library.DisplayName(copy with { Id = StickerId.New(), Source = null }));
    }

    [Fact]
    public void Expressions_styles_shapes_and_patterns_are_named_in_Polish_and_the_users_own_as_written()
    {
        using var polish = Loc.Scope(Languages.Polish);

        Assert.Equal("Wesołe", ExpressionPresets.VariantName(StickerSlots.Eyes, "happy"));
        Assert.Equal("Szeroko otwarte", ExpressionPresets.VariantName(StickerSlots.Eyes, "wide"));
        Assert.Equal("Schowany", ExpressionPresets.VariantName(StickerSlots.Tongue, ExpressionPresets.Neutral));
        Assert.Equal("My mouth 2", ExpressionPresets.VariantName(StickerSlots.Mouth, "myMouth2"));
        Assert.Equal("W górę", LookEditing.StyleName("up"));
        Assert.Equal("Brim back", LookEditing.StyleName("brim-back"));
        Assert.Equal("Jajko", ShapeLibrary.Find("head/organic/egg")!.DisplayName);
        Assert.Equal("Geometryczne", ShapeLibrary.DisplayName(ShapeLibrary.Geometric));
        Assert.Equal("Panterka", Library.PatternName("leopard.svg"));
        Assert.Equal("My tartan", Library.PatternName("my-tartan.png"));
    }

    [Fact]
    public void The_scanner_reads_the_names_in_the_librarys_data()
    {
        var keys = LibraryNames.In("src").Select(s => s.Key).ToHashSet();

        Assert.Contains("top::Hoodie", keys);
        Assert.Contains("style::Up", keys);
        Assert.Contains("eyes::Half closed", keys);
        Assert.Contains("tail::Auto", keys);
        Assert.Contains("shape::Rounded square", keys);
        Assert.Contains("shape::Organic", keys);
        Assert.Contains("pattern::Floral", keys);
        Assert.All(LibraryNames.In("src"), s => Assert.StartsWith("src/Stanley.", s.File));
        Assert.Empty(LibraryNames.In("tests"));
    }
}
