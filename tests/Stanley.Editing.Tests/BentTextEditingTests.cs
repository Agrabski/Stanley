using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editing.Tests;

/// <summary>A free text's bend and the sound-effect presets that come bent (docs/bubble-styles.md §5).</summary>
public class BentTextEditingTests
{
    private static TextElement Text(TextStylePreset preset = TextStylePreset.SoundEffect) =>
        new(ElementId.New(), ElementLayer.Foreground, new Rect2D(20, 40, 60, 14), "BOOM", TextStylePresets.Style(preset));

    [Fact]
    public void Boom_and_Zap_come_bent_and_outlined_and_are_told_apart_from_a_plain_sound_effect()
    {
        var boom = TextStylePresets.Style(TextStylePreset.Boom);
        var zap = TextStylePresets.Style(TextStylePreset.Zap);

        Assert.True(boom.Bend > 0);
        Assert.True(zap.Bend < 0);
        Assert.NotNull(boom.Outline);
        Assert.True(boom.Bold);
        Assert.Equal(0, TextStylePresets.Style(TextStylePreset.SoundEffect).Bend);
        Assert.Equal(TextStylePreset.Boom, TextStylePresets.Of(boom with { FontSizePt = 48 }));
        Assert.Equal(TextStylePreset.Zap, TextStylePresets.Of(zap));
        Assert.Null(TextStylePresets.Of(boom with { Bend = 0.3 }));
        Assert.All(TextStylePresets.All, p => Assert.False(string.IsNullOrWhiteSpace(TextStylePresets.Description(p))));
        Assert.True(TextStylePresets.IsSoundEffect(TextStylePreset.Zap));
        Assert.False(TextStylePresets.IsSoundEffect(TextStylePreset.Caption));
    }

    [Fact]
    public void SetBend_holds_it_to_a_half_circle_either_way()
    {
        Assert.Equal(0.2, TextEditing.SetBend(Text(), 0.2).Style.Bend);
        Assert.Equal(TextStyle.MaxBend, TextEditing.SetBend(Text(), 3).Style.Bend);
        Assert.Equal(-TextStyle.MaxBend, TextEditing.SetBend(Text(), -3).Style.Bend);
        Assert.Equal(0, TextEditing.SetBend(Text(), double.NaN).Style.Bend);
        Assert.Equal(TextStyle.MaxBend, TextEditing.SetStyle(Text(), Text().Style with { Bend = 9 }).Value.Style.Bend);
    }

    [Fact]
    public void Dragging_the_dot_up_arches_the_text_down_sags_it_and_near_the_middle_straightens_it()
    {
        var text = Text();
        var middle = new Point2D(text.Bounds.MidX, text.Bounds.MidY);

        var arched = TextEditing.BendTo(text, new Point2D(middle.X, middle.Y - 12));
        var sagging = TextEditing.BendTo(text, new Point2D(middle.X + 5, middle.Y + 12));

        Assert.Equal(0.2, arched.Style.Bend, 6);
        Assert.Equal(-0.2, sagging.Style.Bend, 6);
        Assert.Equal(0, TextEditing.BendTo(arched, new Point2D(middle.X, middle.Y - 1)).Style.Bend);
        // The dot is where the pointer left it.
        Assert.Equal(middle.Y - 12, TextEditing.BendHandle(arched).Y, 6);
        Assert.Equal(middle.X, TextEditing.BendHandle(arched).X, 6);
        Assert.Equal(middle, TextEditing.BendHandle(text));
    }

    [Fact]
    public void A_turned_texts_dot_is_dragged_in_its_own_frame()
    {
        var text = Text() with { Rotation = 90 };
        var middle = new Point2D(text.Bounds.MidX, text.Bounds.MidY);

        // Turned a quarter clockwise, "up" for the text is to the page's right.
        var arched = TextEditing.BendTo(text, new Point2D(middle.X + 12, middle.Y));

        Assert.Equal(0.2, arched.Style.Bend, 6);
        var dot = TextEditing.BendHandle(arched);
        Assert.Equal(middle.X + 12, dot.X, 6);
        Assert.Equal(middle.Y, dot.Y, 6);
    }

    [Fact]
    public void Scaling_with_the_panel_keeps_the_bend()
    {
        var text = TextEditing.SetBend(Text(), 0.25);

        var scaled = TextEditing.Scale(text, PanelContentScale.Between(new Rect2D(0, 0, 100, 100), new Rect2D(0, 0, 200, 200)));

        Assert.Equal(0.25, scaled.Style.Bend);
    }
}
