using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.App.Documents;
using Stanley.Editors;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Storage;
using Stanley.Rendering;

namespace Stanley.App.HeadlessTests;

/// <summary>An SVG that takes long to read or draw doesn't hold up the window (docs/sticker-system.md §6.5).</summary>
[Collection("Page Editor Tests")]
public sealed class SlowArtUiTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("stanley-slow-art-").FullName;
    private readonly SynchronizationContext? _before = SynchronizationContext.Current;

    // What's awaited comes back to this thread, as it does in the app.
    public SlowArtUiTests() => SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());

    public void Dispose()
    {
        SynchronizationContext.SetSynchronizationContext(_before);
        Directory.Delete(_folder, recursive: true);
    }

    private static void Until(Func<bool> done)
    {
        for (var i = 0; i < 3000 && !done(); i++)
        {
            Thread.Sleep(10);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.True(done());
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Thousands of blue dots.</summary>
    private static ArtFile Slow() => ArtFile.Svg("""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100">"""
        + string.Concat(Enumerable.Range(0, 20_000).Select(n => $"""<circle cx="{n % 100}" cy="{n * 37 % 101}" r="3" fill="#00f"/>""")) + "</svg>");

    private static PictureElement Picture(string name) => new(ElementId.New(), ElementLayer.Foreground, new Rect2D(20, 20, 100, 100), name);

    private static int Blue(MainWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame()!;
        using var pixels = frame.Lock();
        var bytes = new byte[pixels.RowBytes * pixels.Size.Height];
        Marshal.Copy(pixels.Address, bytes, 0, bytes.Length);
        return bytes.Chunk(4).Count(p => p[1] == 0 && p[0] + p[2] == 255);
    }

    [Theory]
    [InlineData(InterfaceLayout.Canvas)]
    [InlineData(InterfaceLayout.Ribbon)]
    public void A_comic_is_opened_without_holding_up_the_window_and_the_old_one_cant_be_changed_meanwhile(InterfaceLayout layout)
    {
        var comic = ComicProject.CreateNew();
        var art = Slow();
        var name = IssueArt.NameFor(art, "svg");
        var (id, document) = (comic.Pages[0].Id, comic.Pages[0].Document);
        var panel = document.Panels[document.PanelOrder[0]] with { Elements = [Picture(name)] };
        var folder = comic.SaveAs(Path.Combine(_folder, "comic"), [(id, document with { Panels = new Dictionary<PanelId, Panel> { [panel.Id] = panel } })],
            pictures: new Dictionary<string, ArtFile> { [name] = art });
        var window = CanvasLayoutHarness.Open(layout: layout);
        window.ViewModel.NewCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        var before = window.ViewModel.Project;
        bool TakesClicks() => window.InputHitTest(new Point(window.Bounds.Width / 2, window.Bounds.Height / 2)) is Visual hit && ((Visual)window.Content!).IsVisualAncestorOf(hit);
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(); // only what's been drawn is hit, and whether it has been by now is down to the clock
        Assert.True(TakesClicks());

        var opening = window.ViewModel.OpenAsync(folder);

        Assert.True(window.ViewModel.IsOpening);
        Assert.False(opening.IsCompleted);
        Assert.Contains("Opening", window.ViewModel.Message, StringComparison.Ordinal);
        Assert.False(TakesClicks());
        window.KeyPress(Key.O, RawInputModifiers.Control, PhysicalKey.O, null); // the File view
        Assert.False(window.ViewModel.IsBackstageOpen);
        Assert.Same(before, window.ViewModel.Project);

        Until(() => opening.IsCompleted);
        Assert.True(opening.IsCompletedSuccessfully);
        Assert.False(window.ViewModel.IsOpening);
        Assert.Null(window.ViewModel.Message);
        Assert.Equal(folder, window.ViewModel.Project!.Location);
        Assert.True(PictureRenderer.ReadAhead(window.ViewModel.Project.Pictures.Values).IsCompleted);
        Assert.True(Blue(window) > 1_000);
        Assert.True(TakesClicks());
        window.KeyPress(Key.O, RawInputModifiers.Control, PhysicalKey.O, null);
        Assert.True(window.ViewModel.IsBackstageOpen);
    }

    [Fact]
    public void A_preview_of_something_slow_is_drawn_once_its_read()
    {
        var library = new MyAssetsLibrary(Path.Combine(_folder, "mine"));
        var art = Slow();
        var name = IssueArt.NameFor(art, "svg");
        library.KeepObjectGroup(new ObjectGroup(ObjectGroupId.New(), "Dots", [Picture(name)]) { ArtFiles = new Dictionary<string, ArtFile> { [name] = art } });
        var window = CanvasLayoutHarness.Open(library);
        window.ViewModel.ShowBackstage(BackstagePage.MyAssets);
        Dispatcher.UIThread.RunJobs();
        Until(() => Blue(window) > 500);
    }
}
