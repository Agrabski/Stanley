using Stanley.Editing;
using Stanley.ProjectModel.Characters;
using Stanley.StickerLibrary;

namespace Stanley.Localization.Tests;

/// <summary>
/// The names that live in data rather than in code (docs/localisation.md §3, "Names in the library"): the
/// starter library's stickers, their styles, the faces' expressions, shapes and pattern tiles. No <c>T("...")</c>
/// spells them out - <c>StickerLibrary.DisplayName</c>, <c>LookEditing.StyleName</c>,
/// <c>ExpressionPresets.VariantName</c>, <c>ShapeLibrary.DisplayName</c> and <c>StickerLibrary.PatternName</c>
/// look them up as they come - so the guard rails ask those same functions, in English, what they'd look up.
/// Every one has a context (<c>top::Hoodie</c>, <c>style::Up</c>, <c>eyes::Happy</c>, <c>shape::Egg</c>,
/// <c>pattern::Floral</c>): the same English word takes different endings in Polish by what it's said of.
/// </summary>
public static class LibraryNames
{
    private const string Library = "src/Stanley.StickerLibrary/Library/";
    private const string Expressions = "src/Stanley.Editing/ExpressionPresets.cs";

    /// <summary>The data names under <paramref name="directory"/> (relative to the root), as catalogue keys.</summary>
    public static IEnumerable<SourceString> In(string directory)
    {
        var prefix = directory.Replace('\\', '/').TrimEnd('/') + "/";
        return All().Where(s => s.File.StartsWith(prefix, StringComparison.Ordinal));
    }

    private static List<SourceString> All()
    {
        // The functions answer in English, which is the key they look up in any other language.
        using var english = Loc.Scope(Catalogue.English);
        return [.. Names()];
    }

    private static IEnumerable<SourceString> Names()
    {
        static SourceString Said(string context, string english, string file) => new(Catalogue.Key(english, context), file, false);

        foreach (var sticker in Stanley.StickerLibrary.StickerLibrary.All)
        {
            var file = $"{Library}{sticker.Key}/sticker.json";
            yield return Said(sticker.Slot, sticker.Name, file);
            var isFace = StickerSlots.Get(sticker.Slot).IsFace || StickerSlots.AnimalParts.Contains(sticker.Slot);
            foreach (var variant in sticker.Asset.Sticker.Variants)
            {
                yield return isFace
                    ? Said(sticker.Slot, ExpressionPresets.VariantName(sticker.Slot, variant), file)
                    : Said("style", LookEditing.StyleName(variant), file);
            }
        }

        foreach (var (slot, variants) in ExpressionPresets.Vocabulary)
        {
            foreach (var variant in variants)
                yield return Said(slot, ExpressionPresets.VariantName(slot, variant), Expressions);
        }
        foreach (var slot in StickerSlots.AnimalParts)
            yield return Said(slot, ExpressionPresets.VariantName(slot, ExpressionPresets.WithTheFace), Expressions);

        foreach (var shape in ShapeLibrary.All)
            yield return Said("shape", shape.DisplayName, $"{Library}shapes/{shape.Key}.json");
        foreach (var category in ShapeLibrary.Categories)
            yield return Said("shape", ShapeLibrary.DisplayName(category), $"{Library}shapes/");

        foreach (var tile in Stanley.StickerLibrary.StickerLibrary.PatternTiles.Keys)
            yield return Said("pattern", Stanley.StickerLibrary.StickerLibrary.PatternName(tile), $"{Library}patterns/{tile}");
    }
}
