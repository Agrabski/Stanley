using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;

namespace Stanley.Rendering;

/// <summary>
/// The tongue every mouth has built in (#144): like the <see cref="Blush"/>, a sticker nobody
/// wears or picks, stuck out whenever the expression says so
/// (<c>PoseData.Expression["tongue"]</c>), each variant a way it points. It's drawn over
/// whatever mouth the character wears, and goes where that mouth was dragged, resized or
/// turned to on the Sticker tab. A sticker worn in <see cref="StickerSlots.Tongue"/> replaces
/// it. See docs/sticker-system.md §25.
/// </summary>
public static class Tongue
{
    public static StickerId Id { get; } = StickerId.FromValue("tongue");

    // Template units (docs/sticker-system.md §6): front mouths are centred on x 0, about y -888,
    // and side-on ones run from about x 46 to the edge of the face at x 55.
    private static readonly string Out = Lick(6.5, 17);
    private static readonly string Long = Lick(7, 30);
    private static readonly string Short = Lick(5.5, 13);

    /// <summary>The built-in sticker. Its art is original and CC0, like the starter library's.</summary>
    public static StickerAsset Sticker { get; } = new(
        new Sticker(Id, "Tongue", StickerSlots.Tongue,
            [new StickerPart(StickerSlots.Tongue, BodyRegion.Head, Art: new PartArt(ArtMapping.Pin))],
            new SortedDictionary<string, ColorValue>(), ["neutral", "out", "long", "left", "right", "up"]),
        Files(null));

    /// <summary>Every variant's art, moved with <paramref name="mouth"/>, the worn mouth's placement.</summary>
    private static Dictionary<string, ArtFile> Files(PartArt? mouth) =>
        new()
        {
            ["variants/out/front.svg"] = Svg("front", mouth, At(0, -888, 0, Out)),
            ["variants/long/front.svg"] = Svg("front", mouth, At(0, -888, 0, Long)),
            // Left and right are the page's, out of that corner of the mouth.
            ["variants/left/front.svg"] = Svg("front", mouth, At(-5, -887, 48, Out)),
            ["variants/right/front.svg"] = Svg("front", mouth, At(5, -887, -48, Out)),
            // Up over the top lip, short of the nose.
            ["variants/up/front.svg"] = Svg("front", mouth, At(0, -888, 180, Short)),
            // Side on it only has forward to go: level, hanging, or curling up. Left and right
            // both stick straight out.
            ["variants/out/profile.svg"] = Svg("profile", mouth, At(51, -888, -62, Out)),
            ["variants/long/profile.svg"] = Svg("profile", mouth, At(51, -888, -38, Long)),
            ["variants/left/profile.svg"] = Svg("profile", mouth, At(51, -888, -78, Out)),
            ["variants/right/profile.svg"] = Svg("profile", mouth, At(51, -888, -78, Out)),
            ["variants/up/profile.svg"] = Svg("profile", mouth, At(51, -888, -128, Short)),
        };

    /// <summary>
    /// <paramref name="look"/> with the tongue <paramref name="expression"/> asks for, right over
    /// the mouth; <paramref name="look"/> itself if it asks for none, or the character wears a
    /// tongue of its own.
    /// </summary>
    public static CharacterLook On(CharacterLook look, IReadOnlyDictionary<string, string>? expression)
    {
        if (Sticker.Sticker.VariantFor(StickerSlots.Tongue, expression) == "neutral" || look.Stickers.Any(w => w.Slot == StickerSlots.Tongue))
            return look;
        var tongue = Sticker;
        var mouth = look.Stickers.LastOrDefault(w => w.Slot == StickerSlots.Mouth)?.Asset.Sticker.Parts.FirstOrDefault(p => p.Art is not null)?.Art;
        if (mouth is { Offset: not null } or { Scale: not null } or { Rotation: not null })
            tongue = tongue with { Files = Files(mouth) };
        var under = look.Stickers.Count(w => StickerSlots.ZOrder(w.Slot, w.Asset.Sticker) < StickerSlots.ZOrder(StickerSlots.Tongue));
        return look with { Stickers = [.. look.Stickers.Take(under), new WornSticker(tongue, StickerSlots.Tongue, 0), .. look.Stickers.Skip(under)] };
    }

    /// <summary>A tongue hanging straight down from (0, 0): round at the tip, open at the mouth, with its crease.</summary>
    private static string Lick(double half, double length) => FormattableString.Invariant(
        $"<path d=\"M{-half},0 L{-half},{length - half} C{-half},{length + 1} {half},{length + 1} {half},{length - half} L{half},0 Q0,2 {-half},0 Z\" fill=\"#ea7482\" stroke=\"#1a1a1a\" stroke-width=\"2.2\" stroke-linejoin=\"round\"/><path d=\"M0,3.5 L0,{length * 0.62}\" fill=\"none\" stroke=\"#b8465a\" stroke-width=\"1.6\" stroke-linecap=\"round\"/>");

    /// <summary><paramref name="art"/> moved to where the mouth is and turned clockwise by <paramref name="degrees"/>.</summary>
    private static string At(double x, double y, double degrees, string art) =>
        FormattableString.Invariant($"<g transform=\"translate({x},{y}) rotate({degrees})\">{art}</g>");

    /// <summary>
    /// The art as a file, taken along by <paramref name="mouth"/>'s own offset, size and turn.
    /// They're in the art rather than on the tongue's part because a part turns and scales about
    /// the middle of what it draws, and this has to do so about the mouth.
    /// </summary>
    private static ArtFile Svg(string view, PartArt? mouth, string art)
    {
        var x = view == "front" ? 0 : 51;
        var offset = mouth?.Offset ?? default;
        var (sin, cos) = Math.SinCos((mouth?.Rotation ?? 0) * Math.PI / 180);
        var (a, b) = (cos * (mouth?.Scale ?? 1), sin * (mouth?.Scale ?? 1));
        var placed = FormattableString.Invariant(
            $"matrix({a:0.####},{b:0.####},{-b:0.####},{a:0.####},{x + offset.X - a * x - b * 888:0.####},{-888 + offset.Y - b * x + a * 888:0.####})");
        return ArtFile.Svg(
            $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"160\" height=\"150\" viewBox=\"-80 -1010 160 150\" data-stanley-view=\"{view}\" data-stanley-slot=\"tongue\"><g id=\"tongue\"><g transform=\"{placed}\">{art}</g></g></svg>");
    }
}
