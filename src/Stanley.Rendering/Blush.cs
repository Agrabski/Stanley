using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Poses;

namespace Stanley.Rendering;

/// <summary>
/// The blush every face has built in (#154): a sticker nobody wears or picks, drawn on the
/// cheeks whenever the expression says so (<c>PoseData.Expression["cheeks"]</c>). So any
/// character - one from an older comic, one built from shapes - can blush in one panel with
/// nothing put on first, and nothing is stored but the expression. A sticker worn in
/// <see cref="StickerSlots.Cheeks"/> replaces it. See docs/sticker-system.md §24.
/// </summary>
public static class Blush
{
    public static StickerId Id { get; } = StickerId.FromValue("blush");

    /// <summary>The built-in sticker. Its art is original and CC0, like the starter library's.</summary>
    public static StickerAsset Sticker { get; } = new(
        new Sticker(Id, "Blush", StickerSlots.Cheeks,
            // Clipped to the skin, so it follows a narrow face's edge instead of spilling past it.
            [new StickerPart(StickerSlots.Cheeks, BodyRegion.Head, Art: new PartArt(ArtMapping.Pin), Clip: PartClip.Body)],
            new SortedDictionary<string, ColorValue>(), ["neutral", "blush", "deepBlush"]),
        new Dictionary<string, ArtFile>
        {
            ["variants/blush/front.svg"] = Svg("front", Cheek(-30, 11, 6.5) + Cheek(30, 11, 6.5)),
            ["variants/blush/profile.svg"] = Svg("profile", Cheek(33, 9, 6.5)),
            ["variants/deepBlush/front.svg"] = Svg("front", Cheek(-30, 14, 9) + Cheek(30, 14, 9) + Lines(-30) + Lines(30)),
            ["variants/deepBlush/profile.svg"] = Svg("profile", Cheek(33, 12, 9) + Lines(33)),
        });

    /// <summary>
    /// <paramref name="look"/> with the blush <paramref name="expression"/> asks for, in its
    /// place in the paint order (on the skin, under the eyes); <paramref name="look"/> itself
    /// if it asks for none, or the character wears cheeks of its own.
    /// </summary>
    public static CharacterLook On(CharacterLook look, IReadOnlyDictionary<string, string>? expression)
    {
        if (Sticker.Sticker.VariantFor(StickerSlots.Cheeks, expression) == "neutral" || look.Stickers.Any(w => w.Slot == StickerSlots.Cheeks))
            return look;
        var under = look.Stickers.Count(w => StickerSlots.ZOrder(w.Slot, w.Asset.Sticker) < StickerSlots.ZOrder(StickerSlots.Cheeks));
        return look with { Stickers = [.. look.Stickers.Take(under), new WornSticker(Sticker, StickerSlots.Cheeks, 0), .. look.Stickers.Skip(under)] };
    }

    /// <summary>Whether <paramref name="character"/> has a face to blush (or stick a <see cref="Tongue"/> out of) at all: one built from shapes can be left without a head or a torso to put it on.</summary>
    public static bool Suits(CharacterDefinition character) => CharacterRig.Build(character, ViewAngle.Front, null).Has(BodyRegion.Head);

    // Template units (docs/sticker-system.md §6): the head's middle is x 0, the eyes are at
    // y -930, the mouth at about -889. See-through red, so it tints any skin colour.
    private static string Cheek(double x, double rx, double ry) =>
        FormattableString.Invariant($"<ellipse cx=\"{x}\" cy=\"-908\" rx=\"{rx}\" ry=\"{ry}\" fill=\"#f0405a\" fill-opacity=\"0.42\"/>");

    private static string Lines(double x) => string.Concat(new[] { -5.5, 0, 5.5 }.Select(dx =>
        FormattableString.Invariant($"<path d=\"M{x + dx - 1.5},-904 L{x + dx + 1.5},-912\" fill=\"none\" stroke=\"#b8233f\" stroke-width=\"1.8\" stroke-linecap=\"round\"/>")));

    private static ArtFile Svg(string view, string art) => ArtFile.Svg(
        $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"160\" height=\"150\" viewBox=\"-80 -1010 160 150\" data-stanley-view=\"{view}\" data-stanley-slot=\"cheeks\"><g id=\"cheeks\">{art}</g></svg>");
}
