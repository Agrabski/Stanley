using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.Editors;

namespace Stanley.App.HeadlessTests;

/// <summary>The number beside a slider can be typed over (#129), in both layouts.</summary>
[Collection("Page Editor Tests")]
public class SliderValueTests
{
    [Theory]
    [InlineData("62", 62.0)]
    [InlineData(" 7,5 heads", 7.5)]
    [InlineData("120%", 120.0)]
    [InlineData("-30°", -30.0)]
    [InlineData(".5", 0.5)]
    [InlineData("tall", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Reads_the_number_out_of_what_was_typed(string? typed, double? expected) => Assert.Equal(expected, SliderValueBox.Parse(typed));

    private static SliderValueBox BoxFor(Visual root, string slider) =>
        root.GetVisualDescendants().OfType<SliderValueBox>().Single(b => b.For?.Name == slider);

    private static void ClickOn(Window window, Control control)
    {
        control.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        var at = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Type(Window window, SliderValueBox box, string text)
    {
        ClickOn(window, box);
        Assert.True(box.IsFocused);
        window.KeyTextInput(text); // the click selected the old number, so this replaces it
        Dispatcher.UIThread.RunJobs();
    }

    private static void Press(Window window, Key key, PhysicalKey physical)
    {
        window.KeyPress(key, RawInputModifiers.None, physical, null);
        Dispatcher.UIThread.RunJobs();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Typing_a_value_sets_the_slider_as_one_undo_step(bool canvas)
    {
        var window = canvas ? CanvasLayoutHarness.Open() : new MainWindow { Width = 1400, Height = 900 };
        if (!canvas)
            window.Show();
        var characters = window.ViewModel.Characters!;
        characters.NewCharacterCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        var editor = characters.Items.Single().Editor;
        var weight = BoxFor(window, "WeightSlider");
        var before = editor.Weight;
        Assert.Equal(weight.Display, weight.Text);

        Type(window, weight, "62");
        Assert.Equal(before, editor.Weight); // not until it's entered
        Press(window, Key.Enter, PhysicalKey.Enter);
        Assert.Equal(62, editor.Weight, 6);
        Assert.Equal("62", weight.Text);
        window.Workspace.History.Undo();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(before, editor.Weight, 6);
        Assert.Equal(weight.Display, weight.Text);

        // Out of range goes to the end of it, and the box says so.
        Type(window, weight, "900");
        Press(window, Key.Enter, PhysicalKey.Enter);
        Assert.Equal(100, editor.Weight, 6);
        Assert.Equal("100", weight.Text);

        // Escape, or something that isn't a number, changes nothing.
        Type(window, weight, "5");
        Press(window, Key.Escape, PhysicalKey.Escape);
        Assert.Equal("100", weight.Text);
        Type(window, weight, "heavy");
        Press(window, Key.Enter, PhysicalKey.Enter);
        Assert.Equal(100, editor.Weight, 6);
        Assert.Equal("100", weight.Text);

        LookTabTests.Snapshot(window, canvas ? "slider-value-canvas" : "slider-value-ribbon");

        // Clicking away enters it, a unit and all; the head slider runs backwards, the number doesn't.
        var head = BoxFor(window, "HeadSlider");
        Type(window, head, "5 heads");
        ClickOn(window, weight);
        Assert.Equal(5, editor.HeadsTall, 6);
        Assert.Equal("5 heads", head.Text);

        // Only looking at a value never rounds it.
        var committed = editor.Committed;
        ClickOn(window, head);
        ClickOn(window, weight);
        Assert.Same(committed, editor.Committed);
        window.Close();
    }
}
