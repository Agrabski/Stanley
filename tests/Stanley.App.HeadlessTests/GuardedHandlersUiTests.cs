using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.App.Documents;
using Stanley.EditorFramework;
using Stanley.Editors;
using Stanley.ProjectModel.Characters;

namespace Stanley.App.HeadlessTests;

/// <summary>
/// An event handler that fails while waiting on something (<see cref="Guarded"/>): the window
/// stays up and says what went wrong, where before the exception went to the dispatcher and
/// took the app down.
/// </summary>
[Collection("Page Editor Tests")]
public sealed class GuardedHandlersUiTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("stanley-guarded-ui-").FullName;
    private readonly MyAssetsLibrary _library;
    private readonly SynchronizationContext? _before = SynchronizationContext.Current;
    private readonly Action<string, Exception>? _logBefore = Guarded.Log;
    private readonly List<Exception> _logged = [];

    public GuardedHandlersUiTests()
    {
        // What's awaited comes back to this thread, as it does in the app.
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        _library = new MyAssetsLibrary(Path.Combine(_folder, "mine"));
        _library.KeepCharacter(CharacterDefinition.Create("Alice"));
        Guarded.Log = (_, exception) => _logged.Add(exception);
    }

    public void Dispose()
    {
        Guarded.Log = _logBefore;
        SynchronizationContext.SetSynchronizationContext(_before);
        Directory.Delete(_folder, recursive: true);
    }

    private static void ClickShareOn(MainWindow window, string tileName)
    {
        var tile = (Control)window.BackstageControl.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.DataContext is MyAssetTile t && t.Name == tileName).Parent!;
        tile.ContextMenu!.Open(tile);
        Dispatcher.UIThread.RunJobs();
        tile.ContextMenu.Items.OfType<MenuItem>().Single(i => i.Name == "ShareItem").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        tile.ContextMenu.Close();
        Dispatcher.UIThread.RunJobs();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_tiles_Share_that_fails_tells_the_user_and_the_window_carries_on(bool afterWaiting)
    {
        var window = CanvasLayoutHarness.Open(_library);
        window.ViewModel.ShowBackstage(BackstagePage.MyAssets);
        Dispatcher.UIThread.RunJobs();
        var page = window.ViewModel.MyAssetsPage!;
        page.PickFileToSave = async _ =>
        {
            if (afterWaiting)
                await Task.Yield();
            throw new InvalidOperationException("The file dialog fell over.");
        };

        ClickShareOn(window, "Alice"); // the dispatcher runs what's left of the handler: unguarded, this is where it threw
        Dispatcher.UIThread.RunJobs();

        Assert.True(window.ViewModel.IsMessageProblem);
        Assert.Equal("Couldn't share that: The file dialog fell over.", window.ViewModel.Message);
        Assert.Equal("Couldn't share that: The file dialog fell over.", window.BackstageControl.FindControl<TextBlock>("MessageText")!.Text);
        Assert.IsType<InvalidOperationException>(Assert.Single(_logged));

        // And it still works: the same click, with a dialog that answers.
        string? asked = null;
        page.PickFileToSave = name =>
        {
            asked = name;
            return Task.FromResult<string?>(null);
        };
        ClickShareOn(window, "Alice");
        Assert.Equal("Alice.stpack", asked);
        window.Close();
    }

    [Fact]
    public void A_file_the_system_hands_over_that_trips_on_a_bug_tells_the_user_too()
    {
        var window = CanvasLayoutHarness.Open(_library);
        var tripped = false;
        // A bug somewhere downstream of the handler: whatever listens as the File view opens.
        window.ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.BackstagePage) && !tripped)
            {
                tripped = true;
                throw new InvalidOperationException("A listener fell over.");
            }
        };

        window.OpenShareFile(Path.Combine(_folder, "crew.stpack")); // what a double-clicked file calls
        Dispatcher.UIThread.RunJobs();

        Assert.True(tripped);
        Assert.True(window.ViewModel.IsMessageProblem);
        Assert.Equal("Couldn't open crew.stpack: A listener fell over.", window.ViewModel.Message);
        Assert.IsType<InvalidOperationException>(Assert.Single(_logged));
        window.Close();
    }
}
