using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.App.Documents;
using Stanley.Editors;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.Rendering;

namespace Stanley.App.HeadlessTests;

/// <summary>
/// Dragging a print across a hoodie on the stage (#190), on a character built from shapes and partly turned:
/// each pointer move draws the print again and nothing else - the character isn't built anew, and the
/// galleries beside the stage aren't made again - in both layouts.
/// </summary>
[Collection("Page Editor Tests")]
public class PrintDragUiTests
{
    [Theory]
    [InlineData(InterfaceLayout.Canvas, true)]
    [InlineData(InterfaceLayout.Ribbon, true)]
    [InlineData(InterfaceLayout.Canvas, false)]
    public void Each_move_of_a_print_drag_redraws_the_print_alone(InterfaceLayout layout, bool shapes)
    {
        var window = CanvasLayoutHarness.Open(layout: layout);
        var characters = window.ViewModel.Characters!;
        (shapes ? characters.NewShapeCharacterCommand : characters.NewCharacterCommand).Execute(null);
        Dispatcher.UIThread.RunJobs();
        var editor = characters.Items.Single().Editor;
        var top = editor.Gallery(StickerSlots.Top);
        top.Wear.Execute(top.Choices.First(c => c.Label == "Hoodie"));
        var prints = editor.Gallery(StickerSlots.Print);
        prints.Wear.Execute(prints.Choices.First(c => c.Label == "Star"));
        editor.PreviewAngle = ViewAngle.ThreeQuarter;
        Dispatcher.UIThread.RunJobs();
        using (window.CaptureRenderedFrame()) { }

        var stage = window.GetVisualDescendants().OfType<CharacterEditorView>().Single().Figure;
        var print = editor.Working.Stickers[StickerSlots.Print].Single();
        var at = stage.TranslatePoint(FindPoint(stage, p => stage.StickerAt(p) == print), window)!.Value;
        var start = editor.Working;
        var galleries = editor.ClothesGalleries;
        var raised = new List<string?>();
        editor.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        var renderer = (FigureRenderer)CharacterRenderers.Default;

        window.MouseDown(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        using (window.CaptureRenderedFrame()) { }
        var (builds, redraws) = (renderer.Builds, renderer.Redraws);
        const int moves = 12;
        for (var i = 1; i <= moves; i++)
        {
            window.MouseMove(new Point(at.X + 4 + i, at.Y + i % 5));
            Dispatcher.UIThread.RunJobs();
            using (window.CaptureRenderedFrame()) { }
        }

        Assert.Equal(builds, renderer.Builds);
        Assert.Equal(redraws + moves, renderer.Redraws);
        Assert.DoesNotContain(nameof(CharacterEditorViewModel.ClothesGalleries), raised);
        Assert.DoesNotContain(nameof(CharacterEditorViewModel.WornStickers), raised);

        window.MouseUp(new Point(at.X + 4 + moves, at.Y + moves % 5), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        // Dropped: the galleries show it where it is now, and the drag is one step to undo.
        Assert.Contains(nameof(CharacterEditorViewModel.ClothesGalleries), raised);
        Assert.NotSame(galleries, editor.ClothesGalleries);
        var moved = editor.Working.Wardrobe.Find(print)!.Sticker.Parts.Single(p => p.Art is not null).Art!.Offset;
        Assert.True(moved is { X: > 0 }, $"the print is at {moved}");
        window.ViewModel.Workspace!.History.Undo();
        Assert.Same(start, editor.Working);
        window.Close();
    }

    private static Point FindPoint(Control control, Func<Point, bool> test)
    {
        for (var y = 0.0; y < control.Bounds.Height; y += 3)
            for (var x = 0.0; x < control.Bounds.Width; x += 3)
                if (test(new Point(x, y)))
                    return new Point(x, y);
        throw new InvalidOperationException("No such point on the stage.");
    }
}
