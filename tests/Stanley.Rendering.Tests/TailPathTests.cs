using SkiaSharp;
using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;
using Xunit;

namespace Stanley.Rendering.Tests;

public class TailPathTests
{
    [Theory]
    [InlineData(0.02, -150, -80)]
    [InlineData(0.13, 480, 410)]
    [InlineData(0.37, 600, 50)]
    [InlineData(0.55, 620, 480)]
    [InlineData(0.61, -100, 300)]
    [InlineData(0.75, 50, 400)]
    [InlineData(0.9, 400, -120)]
    public void Generate_JaggedTriangle_ProducesASimplePolygon(double attachmentT, double targetX, double targetY)
    {
        var shape = BubbleStylePresets.GenerateShape(BubbleStylePreset.Shout, new Rect2D(100, 100, 200, 120));
        var tail = new BubbleTail(attachmentT, new Point2D(targetX, targetY), TailKind.JaggedTriangle);

        using var path = TailPath.Generate(tail, shape);
        var vertices = path.Points;

        Assert.True(vertices.Length >= 3, "left, target, right is the fallback minimum; more once the jag/absorbed-outline-anchor detail fits without crossing itself");
        Assert.False(HasSelfIntersection(vertices), "the jagged tail's own edges should not cross each other");
    }

    [Fact]
    public void Generate_JaggedTriangle_BaseSpansMoreThanASingleZigzagTooth()
    {
        // A jagged outline is made of many short straight edges; the tail's base
        // (its two attachment points either side of AttachmentT) needs to span wide
        // enough to blend across that jaggedness instead of pinching into a sliver
        // inside one tooth.
        var shape = BubbleStylePresets.GenerateShape(BubbleStylePreset.Shout, new Rect2D(100, 100, 200, 120));
        var tail = new BubbleTail(0.75, new Point2D(50, 400), TailKind.JaggedTriangle);

        using var path = TailPath.Generate(tail, shape);
        var left = path.Points[0];
        // Generate's JaggedTriangle point order is fixed: left, kink+jag, target,
        // kink-jag, right, then any absorbed outline anchors - so index 4 is always
        // "right", not Points[^1] (which is the last absorbed anchor when there is one).
        var right = path.Points[4];
        var chord = MathF.Sqrt(MathF.Pow(right.X - left.X, 2) + MathF.Pow(right.Y - left.Y, 2));

        Assert.True(chord > 40f, $"tail base should be a wide chord, was only {chord}px");
    }

    private static bool HasSelfIntersection(SKPoint[] polygon)
    {
        var n = polygon.Length;
        for (var i = 0; i < n; i++)
        {
            for (var j = i + 1; j < n; j++)
            {
                if (j == i + 1 || (i == 0 && j == n - 1))
                    continue;

                if (SegmentsIntersect(polygon[i], polygon[(i + 1) % n], polygon[j], polygon[(j + 1) % n]))
                    return true;
            }
        }
        return false;
    }

    private static bool SegmentsIntersect(SKPoint p1, SKPoint p2, SKPoint p3, SKPoint p4)
    {
        var d1 = Cross(Sub(p4, p3), Sub(p1, p3));
        var d2 = Cross(Sub(p4, p3), Sub(p2, p3));
        var d3 = Cross(Sub(p2, p1), Sub(p3, p1));
        var d4 = Cross(Sub(p2, p1), Sub(p4, p1));
        return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
    }

    private static SKPoint Sub(SKPoint a, SKPoint b) => new(a.X - b.X, a.Y - b.Y);
    private static float Cross(SKPoint a, SKPoint b) => a.X * b.Y - a.Y * b.X;

    [Theory]
    [InlineData(BubbleStylePreset.Speech)]
    [InlineData(BubbleStylePreset.Whisper)]
    [InlineData(BubbleStylePreset.Shout)]
    [InlineData(BubbleStylePreset.Thought)]
    public void A_bent_tail_leaves_the_straight_line_and_still_reaches_its_tip(BubbleStylePreset style)
    {
        var shape = BubbleStylePresets.GenerateShape(style, new Rect2D(100, 100, 200, 120));
        var straight = new BubbleTail(0.25, new Point2D(80, 420), BubbleStylePresets.TailKindFor(style));
        var bent = straight with { Bend = 0.3 };
        var from = AnchorRing.PointAt(shape.Anchors, 0.25);

        using var straightPath = TailPath.Generate(straight, shape);
        using var bentPath = TailPath.Generate(bent, shape);

        // Thought dots are at thirds along; the others are solid all the way.
        var along = style == BubbleStylePreset.Thought ? 2.0 / 3 : style == BubbleStylePreset.Shout ? 0.45 : 0.5;
        var on = bent.PointOn(from, along);
        var was = straight.PointOn(from, along);
        Assert.True(bentPath.Contains((float)on.X, (float)on.Y), "the curve's own middle is inside it");
        Assert.False(bentPath.Contains((float)was.X, (float)was.Y), "nothing is left on the straight line");
        Assert.True(straightPath.Contains((float)was.X, (float)was.Y));
        Assert.True(Math.Abs(bentPath.TightBounds.Bottom - straightPath.TightBounds.Bottom) < 1, "both end at the tip");
    }

    /// <summary>A tail leaving the bubble at a slant used to pinch shut there and cross itself.</summary>
    [Theory]
    [InlineData(0.22, 340, 320)]
    [InlineData(-0.5, 340, 320)]
    [InlineData(0.8, 340, 320)]
    [InlineData(0.4, -60, 200)]
    public void A_curved_tail_tapers_evenly_however_slantwise_it_leaves_the_bubble(double bend, double x, double y)
    {
        var shape = BubbleStylePresets.GenerateShape(BubbleStylePreset.Speech, new Rect2D(40, 30, 250, 120));
        var tail = new BubbleTail(0.25, new Point2D(x, y), TailKind.SmoothTriangle) { Bend = bend };
        var from = AnchorRing.PointAt(shape.Anchors, 0.25);
        using var path = TailPath.Generate(tail, shape);

        double WidthAt(double t)
        {
            var (a, b, on) = (tail.PointOn(from, t - 0.01), tail.PointOn(from, t + 0.01), tail.PointOn(from, t));
            var length = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
            var steps = Enumerable.Range(-200, 401).Select(i => i * 0.1);
            return 0.1 * steps.Count(d => path.Contains((float)(on.X - (b.Y - a.Y) / length * d), (float)(on.Y + (b.X - a.X) / length * d)));
        }

        var (near, middle, far) = (WidthAt(0.35), WidthAt(0.5), WidthAt(0.75));
        Assert.True(near > middle && middle > far && far > 1, $"{near:0.0}, {middle:0.0}, {far:0.0}");
        Assert.Equal(middle / 2, far, 0.6);
    }
}
