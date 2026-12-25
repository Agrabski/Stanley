using System.Text.Json.Serialization;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Serialization;
using static Stanley.Localization.Loc;

namespace Stanley.ProjectModel.Bubbles;

[JsonConverter(typeof(CamelCaseEnumConverter<BubbleStylePreset>))]
public enum BubbleStylePreset
{
    Speech,
    Shout,
    Whisper,
    Thought,

    /// <summary>A voice out of a machine - a phone, a radio, a robot: a squared, saw-edged box with a lightning-bolt tail.</summary>
    Radio,

    /// <summary>Narration: a plain box, pale yellow unless given a colour, with no tail to start with.</summary>
    Caption,

    /// <summary>An explosion of a shout: long, uneven spikes.</summary>
    Burst,

    /// <summary>A weak or shaky voice: a wavering outline.</summary>
    Wobbly
}

[JsonConverter(typeof(CamelCaseEnumConverter<TailKind>))]
public enum TailKind
{
    /// <summary>Plain triangle from the outline to the target (Speech).</summary>
    SmoothTriangle,

    /// <summary>Triangle with a zigzag kink partway to the target (Shout).</summary>
    JaggedTriangle,

    /// <summary>Same shape as <see cref="SmoothTriangle"/>; the dashing is a stroke-time style, not a path difference (Whisper).</summary>
    DashedTriangle,

    /// <summary>Three small circles shrinking towards the target instead of a triangle (Thought).</summary>
    ThoughtDots,

    /// <summary>A lightning bolt: two slanted strokes with a step between them (Radio).</summary>
    Lightning
}

/// <summary>
/// Each preset is just a pure <c>bounds -&gt; anchors</c> generator plus a default tail
/// kind and stroke style - the "ease of use" default path; the underlying
/// <see cref="BubbleShape"/> anchor model is the escape hatch for hand-editing. Same
/// enum-plus-static-lookup shape as <see cref="MetricPaperSizes"/>.
/// </summary>
public static class BubbleStylePresets
{
    public static BubbleShape GenerateShape(BubbleStylePreset preset, Rect2D bounds) => new(
        preset switch
        {
            BubbleStylePreset.Speech => Oval(bounds),
            BubbleStylePreset.Whisper => Oval(bounds),
            BubbleStylePreset.Thought => PanelShapes.Cloud(bounds).Anchors.ToList(),
            BubbleStylePreset.Shout => Zigzag(bounds),
            BubbleStylePreset.Radio => SawBox(bounds),
            BubbleStylePreset.Caption => AnchorRing.Rectangle(bounds),
            BubbleStylePreset.Burst => Burst(bounds),
            BubbleStylePreset.Wobbly => Wavy(bounds),
            _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, null)
        });

    public static TailKind TailKindFor(BubbleStylePreset preset) =>
        preset switch
        {
            BubbleStylePreset.Speech => TailKind.SmoothTriangle,
            BubbleStylePreset.Whisper => TailKind.DashedTriangle,
            BubbleStylePreset.Shout => TailKind.JaggedTriangle,
            BubbleStylePreset.Thought => TailKind.ThoughtDots,
            BubbleStylePreset.Radio => TailKind.Lightning,
            BubbleStylePreset.Caption => TailKind.SmoothTriangle,
            // One more spike, longer than the rest: a zigzag among so many reads as a flaw in the outline.
            BubbleStylePreset.Burst => TailKind.SmoothTriangle,
            BubbleStylePreset.Wobbly => TailKind.SmoothTriangle,
            _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, null)
        };

    public static bool UsesDashedStroke(BubbleStylePreset preset) => preset == BubbleStylePreset.Whisper;

    /// <summary>Every style, in the order the galleries show them.</summary>
    public static IReadOnlyList<BubbleStylePreset> All { get; } = Enum.GetValues<BubbleStylePreset>();

    /// <summary>What the galleries call the style.</summary>
    public static string Name(BubbleStylePreset preset) => preset switch
    {
        BubbleStylePreset.Speech => T("Speech"),
        BubbleStylePreset.Shout => T("Shout"),
        BubbleStylePreset.Whisper => T("Whisper"),
        BubbleStylePreset.Thought => T("Thought"),
        BubbleStylePreset.Radio => T("Radio"),
        BubbleStylePreset.Caption => T("Caption"),
        BubbleStylePreset.Burst => T("Burst"),
        BubbleStylePreset.Wobbly => T("Wobbly"),
        _ => preset.ToString()
    };

    /// <summary>What the style is for, in a line - its tooltip in every gallery.</summary>
    public static string Description(BubbleStylePreset preset) => preset switch
    {
        BubbleStylePreset.Speech => T("Rounded speech bubble"),
        BubbleStylePreset.Shout => T("Spiky shout bubble"),
        BubbleStylePreset.Whisper => T("Dashed whisper bubble"),
        BubbleStylePreset.Thought => T("Cloud-shaped thought bubble"),
        BubbleStylePreset.Radio => T("Radio bubble - a voice from a phone, a radio or a robot, with a lightning-bolt tail"),
        BubbleStylePreset.Caption => T("Caption box - narration, with no tail until you add one"),
        BubbleStylePreset.Burst => T("Burst - an explosion of a shout"),
        BubbleStylePreset.Wobbly => T("Wobbly bubble - a weak, ill or frightened voice"),
        _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, null)
    };

    /// <summary>A caption's pale yellow - the same as the Caption free text's box.</summary>
    public static readonly ColorValue CaptionYellow = ColorValue.FromHex("#fff4c2");

    public static readonly ColorValue White = ColorValue.FromHex("#ffffff");

    /// <summary>The colour inside a bubble that hasn't been given one (<see cref="Bubble.Fill"/>).</summary>
    public static ColorValue DefaultFill(BubbleStylePreset preset) => preset == BubbleStylePreset.Caption ? CaptionYellow : White;

    /// <summary>Whether a new bubble of this style comes with a tail aimed into its panel: a caption is nobody's voice, so it doesn't.</summary>
    public static bool StartsWithTail(BubbleStylePreset preset) => preset != BubbleStylePreset.Caption;

    /// <summary>
    /// How much of the bubble's box, on each side, is kept clear of its lettering, as fractions
    /// of the box's width and height: an oval needs its corners left empty, a box next to
    /// nothing, a burst a little more than an oval for its spikes.
    /// </summary>
    public static (double Horizontal, double Vertical) TextPadding(BubbleStylePreset preset) => preset switch
    {
        BubbleStylePreset.Caption => (0.06, 0.14),
        BubbleStylePreset.Radio => (0.14, 0.2),
        BubbleStylePreset.Burst => (0.24, 0.27),
        _ => (0.18, 0.22)
    };

    private static List<ShapeAnchor> Oval(Rect2D b) => AnchorRing.Ellipse(b);

    /// <summary>
    /// A box whose edges are saw teeth, a point on every corner: as many teeth along each side as
    /// keep them about as wide as a quarter of the box's shorter side, so a long box gets more of
    /// them rather than longer ones. The points sit on the box's edges, so it fills its bounds.
    /// </summary>
    private static List<ShapeAnchor> SawBox(Rect2D b)
    {
        var tooth = Math.Min(b.Width, b.Height) / 4;
        if (tooth <= 0)
            return AnchorRing.Rectangle(b);
        var depth = tooth * 0.3;
        var across = Math.Clamp((int)Math.Round(b.Width / tooth), 2, 24);
        var down = Math.Clamp((int)Math.Round(b.Height / tooth), 2, 24);

        var anchors = new List<ShapeAnchor>(4 * (across + down));
        void Side(Point2D from, Point2D to, int teeth, Point2D inward)
        {
            for (var i = 0; i < teeth; i++)
            {
                double at = (double)i / teeth, notch = (i + 0.5) / teeth;
                anchors.Add(AnchorRing.Corner(new Point2D(from.X + (to.X - from.X) * at, from.Y + (to.Y - from.Y) * at)));
                anchors.Add(AnchorRing.Corner(new Point2D(
                    from.X + (to.X - from.X) * notch + inward.X * depth,
                    from.Y + (to.Y - from.Y) * notch + inward.Y * depth)));
            }
        }
        Side(new Point2D(b.Left, b.Top), new Point2D(b.Right, b.Top), across, new Point2D(0, 1));
        Side(new Point2D(b.Right, b.Top), new Point2D(b.Right, b.Bottom), down, new Point2D(-1, 0));
        Side(new Point2D(b.Right, b.Bottom), new Point2D(b.Left, b.Bottom), across, new Point2D(0, -1));
        Side(new Point2D(b.Left, b.Bottom), new Point2D(b.Left, b.Top), down, new Point2D(1, 0));
        return anchors;
    }

    /// <summary>How far each of a burst's spikes reaches, in turn, as a fraction of the longest: uneven, so it reads as an explosion rather than a star.</summary>
    private static readonly double[] BurstReach = [1.0, 0.8, 0.94, 0.76, 0.9, 0.84, 1.0, 0.78, 0.96, 0.82, 0.88, 0.76, 0.98, 0.8];

    /// <summary>A Shout pushed further: more spikes, deeper notches between them, no two neighbours the same length. Stretched to its bounds like <see cref="Zigzag"/>.</summary>
    private static List<ShapeAnchor> Burst(Rect2D b)
    {
        var spikes = BurstReach.Length;
        var anchors = new List<ShapeAnchor>(spikes * 2);
        for (var i = 0; i < spikes * 2; i++)
        {
            var angle = Math.PI * 2 * i / (spikes * 2) - Math.PI / 2;
            var r = i % 2 == 0 ? BurstReach[i / 2] : 0.56;
            anchors.Add(AnchorRing.Corner(new Point2D(b.MidX + Math.Cos(angle) * b.Width / 2 * r, b.MidY + Math.Sin(angle) * b.Height / 2 * r)));
        }
        return [.. AnchorRing.Rescale(anchors, AnchorRing.BoundingBox(anchors), b)];
    }

    /// <summary>
    /// An oval whose outline wavers in and out: <see cref="WaveCount"/> shallow waves, each a
    /// smooth crest and trough. The count is a multiple of four so a crest lands on each compass
    /// point, which is what makes the shape reach every edge of its bounds.
    /// </summary>
    private static List<ShapeAnchor> Wavy(Rect2D b)
    {
        const int n = WaveCount * 2;
        const double amplitude = 0.035;
        var (rx, ry) = (b.Width / 2, b.Height / 2);
        var step = Math.PI * 2 / n;

        var anchors = new List<ShapeAnchor>(n);
        for (var i = 0; i < n; i++)
        {
            var theta = step * i;
            var r = 1 - amplitude + amplitude * Math.Cos(WaveCount * theta);
            var dr = -amplitude * WaveCount * Math.Sin(WaveCount * theta);
            var p = new Point2D(b.MidX + rx * r * Math.Cos(theta), b.MidY + ry * r * Math.Sin(theta));
            // A third of the step along the curve's own direction: the handle of a sampled curve.
            var tangent = new Point2D(
                rx * (dr * Math.Cos(theta) - r * Math.Sin(theta)) * step / 3,
                ry * (dr * Math.Sin(theta) + r * Math.Cos(theta)) * step / 3);
            anchors.Add(new ShapeAnchor(p, new Point2D(p.X - tangent.X, p.Y - tangent.Y), new Point2D(p.X + tangent.X, p.Y + tangent.Y), AnchorHandleKind.Smooth));
        }
        return anchors;
    }

    /// <summary>How many waves run round a Wobbly bubble.</summary>
    public const int WaveCount = 12;

    private static List<ShapeAnchor> Zigzag(Rect2D b)
    {
        const int spikes = 10;
        var cx = b.MidX;
        var cy = b.MidY;
        var rx = b.Width / 2;
        var ry = b.Height / 2;

        var anchors = new List<ShapeAnchor>(spikes * 2);
        for (var i = 0; i < spikes * 2; i++)
        {
            var angle = Math.PI * 2 * i / (spikes * 2);
            var r = i % 2 == 0 ? 1.0 : 0.72; // alternate outer/inner radius for the star shape
            var p = new Point2D(cx + Math.Cos(angle) * rx * r, cy + Math.Sin(angle) * ry * r);
            // Handles coincide with the point itself: a straight edge, no curve.
            anchors.Add(new ShapeAnchor(p, p, p, AnchorHandleKind.Corner));
        }
        // No spike points straight up or down, so the star falls short of its box's top and
        // bottom; stretch it to reach them. Then, as for an oval, its bounding box is the box it
        // was made for, and switching Speech -> Shout -> Speech gives back the same bubble
        // rather than one a little shorter every round trip.
        return [.. AnchorRing.Rescale(anchors, AnchorRing.BoundingBox(anchors), b)];
    }
}
