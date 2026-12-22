using SkiaSharp;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.StickerLibrary;

namespace Stanley.Rendering.Tests;

/// <summary>Faces and limbs of no character (docs/faces-and-limbs.md), drawn.</summary>
public class FaceAndLimbRendererTests
{
    private static FaceElement Face(string slot, string design, string? variant = null) =>
        new(ElementId.New(), ElementLayer.Foreground, new Rect2D(10, 10, 80, 60), new SortedDictionary<string, string> { [slot] = design })
        {
            Expression = variant is null ? null : new SortedDictionary<string, string> { [slot] = variant }
        };

    private static FaceElement Whole(Rect2D bounds, params (string Slot, string Variant)[] expression) =>
        new(ElementId.New(), ElementLayer.Foreground, bounds, new SortedDictionary<string, string> { ["eyes"] = "round", ["brows"] = "thick", ["mouth"] = "simple" })
        {
            Expression = new SortedDictionary<string, string>(expression.ToDictionary(e => e.Slot, e => e.Variant))
        };

    private static SKBitmap Render(params PanelElement[] elements)
    {
        var bitmap = new SKBitmap(400, 320);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        canvas.Scale(4);
        foreach (var element in elements)
            ElementRenderer.Draw(canvas, element);
        return bitmap;
    }

    private static int Painted(SKBitmap bitmap) => bitmap.Pixels.Count(p => p.Alpha > 0);

    /// <summary>The box a face is stretched into (<see cref="FaceFrames"/>) holds all of every design in every expression, or picking one would draw outside what's selected.</summary>
    [Fact]
    public void Every_feature_design_fits_its_frame_in_every_expression()
    {
        foreach (var slot in FaceElement.Slots)
        {
            foreach (var design in StickerLibrary.StickerLibrary.ForSlot(slot))
            {
                foreach (var variant in design.Asset.Sticker.Variants)
                {
                    var ink = FaceRenderer.InkBounds(Face(slot, design.Key.Split('/')[1], variant));
                    var frame = FaceFrames.OfSlot(slot);
                    var over = slot == StickerSlots.Mouth ? 5 : 0; // the widest grin's corners
                    Assert.True(ink.Left >= frame.Left - over && ink.Right <= frame.Right + over && ink.Top >= frame.Top && ink.Bottom <= frame.Bottom,
                        $"{design.Key} {variant} covers {ink}, out of {frame}");
                }
            }
        }
    }

    [Fact]
    public void A_face_has_no_skin_so_what_is_under_it_shows_between_its_features()
    {
        using var bitmap = Render(Whole(new Rect2D(20, 10, 48, 60)));

        Assert.Equal(0, bitmap.GetPixel(4 * 44, 4 * 40).Alpha); // between the eyes and the mouth
        Assert.InRange(Painted(bitmap), 1500, 25000);
    }

    [Fact]
    public void Each_expression_draws_differently_and_a_tongue_or_a_blush_goes_on_a_face_as_on_a_character()
    {
        var box = new Rect2D(20, 10, 48, 60);
        using var neutral = Render(Whole(box));
        foreach (var (slot, variant) in new[] { ("eyes", "wink"), ("brows", "angry"), ("mouth", "grin"), ("cheeks", "blush"), ("tongue", "out") })
        {
            using var changed = Render(Whole(box, (slot, variant)));
            Assert.False(neutral.Bytes.AsSpan().SequenceEqual(changed.Bytes), $"{slot} {variant}");
        }
    }

    [Fact]
    public void Eyes_take_their_colour_their_distance_and_can_be_just_one()
    {
        var red = ColorValue.FromHex("#ff0000");
        var eyes = Face("eyes", "round") with { Colors = new SortedDictionary<string, ColorValue> { ["eyes"] = red } };
        using var pair = Render(eyes);
        Assert.Contains(pair.Pixels, p => p is { Red: 255, Green: 0, Blue: 0, Alpha: 255 });

        using var one = Render(eyes with { OneEye = LimbSide.Left });
        Assert.Contains(one.Pixels, p => p is { Red: 255, Green: 0, Blue: 0, Alpha: 255 });
        // In the middle of the box, whichever of the pair it was.
        var middle = one.Pixels.Select((p, i) => (p, X: i % one.Width)).Where(t => t.p.Alpha > 0).Average(t => t.X);
        Assert.InRange(middle / 4, 48.5, 51.5);

        foreach (var side in new[] { LimbSide.Left, LimbSide.Right })
        {
            var ink = FaceRenderer.InkBounds(eyes with { OneEye = side });
            var frame = FaceFrames.OfSlot("eyes", oneEye: side);
            Assert.True(ink.Left >= frame.Left && ink.Right <= frame.Right);
            // An expression reaches the one eye too.
            using var shut = Render(eyes with { OneEye = side, Expression = new SortedDictionary<string, string> { ["eyes"] = "closed" } });
            Assert.False(one.Bytes.AsSpan().SequenceEqual(shut.Bytes));
        }

        var wide = FaceRenderer.InkBounds(eyes with { EyeSpacing = 3 });
        var wideFrame = FaceFrames.OfSlot("eyes", 3);
        Assert.InRange(wide.Width, wideFrame.Width - 12, wideFrame.Width);
    }

    [Fact]
    public void A_design_the_library_has_not_got_is_drawn_in_the_usual_one()
    {
        using var bitmap = Render(Face("eyes", "from-a-newer-version"));
        Assert.True(Painted(bitmap) > 100);
    }

    [Fact]
    public void A_flipped_face_is_its_mirror_image()
    {
        var face = Whole(new Rect2D(20, 10, 60, 60), ("eyes", "wink"), ("mouth", "smirk"));
        using var plain = Render(face);
        using var flipped = Render(face with { Flipped = true });

        var different = 0;
        for (var x = 0; x < 400; x++)
            for (var y = 0; y < 320; y++)
                if (Math.Abs(plain.GetPixel(x, y).Alpha - flipped.GetPixel(399 - x, y).Alpha) > 128)
                    different++;
        Assert.InRange(different, 0, 60);
    }

    // ---------------------------------------------------------------- limbs

    private static LimbElement Arm(LimbForm? form = null) => new(ElementId.New(), ElementLayer.Foreground, LimbPart.Arm,
        new Point2D(20, 20), new Point2D(40, 50), new Point2D(70, 30),
        form ?? new LimbForm(LimbStyle.Tube, 8, End: ShapeLibrary.Instantiate("hand/organic/mitten"), EndSizeMm: 15),
        new ShapeStyle(ColorValue.FromHex("#000000"), ColorValue.FromHex("#f2c9a4"), 0.45));

    [Theory]
    [InlineData(LimbStyle.Tube)]
    [InlineData(LimbStyle.Taper)]
    [InlineData(LimbStyle.Pieces)]
    [InlineData(LimbStyle.Stick)]
    public void A_limb_is_drawn_along_its_joints_and_its_box_goes_round_it(LimbStyle style)
    {
        var piece = ShapeLibrary.Instantiate("piece/geometric/block");
        var arm = Arm() with { Form = Arm().Form with { Style = style, Upper = piece, Lower = piece } };

        using var outline = LimbRenderer.Outline(arm);
        var ink = outline.TightBounds;
        var box = PanelElements.Bounds(arm);
        Assert.Equal(box.Left, ink.Left, 0.2);
        Assert.Equal(box.Right, ink.Right, 0.2);
        Assert.Equal(box.Top, ink.Top, 0.2);
        Assert.Equal(box.Bottom, ink.Bottom, 0.2);

        Assert.True(ElementRenderer.Hits(arm, new Point2D(30, 35), 0.1)); // halfway down the upper arm
        Assert.False(ElementRenderer.Hits(arm, new Point2D(45, 25), 0.1)); // in the crook of the elbow: whatever's under it can be clicked
    }

    [Fact]
    public void A_flipped_limb_has_its_thumb_on_the_other_side()
    {
        using var plain = Render(Arm());
        using var flipped = Render(Arm() with { Flipped = true });
        Assert.False(plain.Bytes.AsSpan().SequenceEqual(flipped.Bytes));
    }

    // ---------------------------------------------------------------- looking at it

    /// <summary>Writes a contact sheet of every expression, feature, hand and foot (only when STANLEY_UI_SNAPSHOTS is set), so they can be eyeballed.</summary>
    [Fact]
    public void Snapshot()
    {
        if (Environment.GetEnvironmentVariable("STANLEY_UI_SNAPSHOTS") is not { Length: > 0 } dir)
            return;
        var cells = new List<PanelElement[]>();
        var box = new Rect2D(12, 8, 24, 30);
        var sun = new ShapeElement(ElementId.New(), ElementLayer.Background, AnchorRing.Ellipse(new Rect2D(2, 2, 44, 44)), true, new ShapeStyle(ColorValue.FromHex("#000000"), ColorValue.FromHex("#ffd23f"), 0.7));
        foreach (var mouth in new[] { "smile", "grin", "frown", "shout", "o", "smirk", "sinister", "open" })
            foreach (var eyes in new[] { "happy", "wink", "wide" })
                cells.Add([sun, Whole(box, ("mouth", mouth), ("eyes", eyes), ("cheeks", "blush"), ("tongue", eyes == "wide" ? "out" : "neutral"))]);
        cells.Add([Face("eyes", "lashes") with { Bounds = new Rect2D(4, 14, 40, 18) }]);
        cells.Add([Face("eyes", "round") with { Bounds = new Rect2D(4, 18, 40, 9), EyeSpacing = 3 }]);
        cells.Add([Face("eyes", "round", "halfClosed") with { Bounds = new Rect2D(10, 10, 28, 28), OneEye = LimbSide.Right, Colors = new SortedDictionary<string, ColorValue> { ["skin"] = ColorValue.FromHex("#70ad47") } }]);
        cells.Add([Face("nose", "pointed") with { Bounds = new Rect2D(16, 8, 16, 32) }]);
        cells.Add([Face("mouth", "lips", "smile") with { Bounds = new Rect2D(4, 12, 40, 24), Rotation = 20 }]);
        foreach (var style in new[] { LimbStyle.Tube, LimbStyle.Taper, LimbStyle.Pieces, LimbStyle.Stick })
        {
            foreach (var end in ShapeLibrary.ForKind("hand").Concat(ShapeLibrary.ForKind("foot")))
            {
                var piece = ShapeLibrary.Instantiate("piece/geometric/block");
                var leg = end.Kind == "foot";
                cells.Add([new LimbElement(ElementId.New(), ElementLayer.Foreground, leg ? LimbPart.Leg : LimbPart.Arm, leg ? new(20, 5) : new(8, 14), leg ? new(24, 20) : new(20, 30), leg ? new(20, 36) : new(34, 16),
                    new LimbForm(style, 5, End: end.Instantiate(), EndSizeMm: leg ? 14 : 10, Upper: piece, Lower: piece), new ShapeStyle(ColorValue.FromHex("#000000"), ColorValue.FromHex("#f2c9a4"), 0.45))]);
            }
        }

        const int size = 144, columns = 12;
        using var bitmap = new SKBitmap(columns * size, (cells.Count + columns - 1) / columns * size);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        for (var i = 0; i < cells.Count; i++)
        {
            canvas.Save();
            canvas.Translate(i % columns * size, i / columns * size);
            canvas.Scale(size / 48f);
            foreach (var element in cells[i])
                ElementRenderer.Draw(canvas, element);
            canvas.Restore();
        }
        Directory.CreateDirectory(dir);
        using var file = File.Create(Path.Combine(dir, "faces-and-limbs-sheet.png"));
        bitmap.Encode(file, SKEncodedImageFormat.Png, 90);
    }
}
