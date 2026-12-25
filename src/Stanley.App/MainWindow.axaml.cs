using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.App.Documents;
using Stanley.App.Updates;
using Stanley.EditorFramework;
using Stanley.Editors;
using static Stanley.Localization.Loc;

namespace Stanley.App;

public partial class MainWindow : Window
{
    private bool _closeConfirmed;
    private bool _restartAfterClose;

    public MainWindow() : this(null)
    {
    }

    /// <param name="viewModel">Supplied by tests (fake dialogs, in-memory recent list); the app itself uses the real ones.</param>
    public MainWindow(MainWindowViewModel? viewModel)
    {
        InitializeComponent();
        TabRenamer = new TabRenamer(this, TabNameLayer);

        if (viewModel is null)
        {
            var settings = new AppSettings(AppPaths.SettingsFile);
            var tokenStore = new GithubTokenStore(AppPaths.GithubTokenFile);
            viewModel = new MainWindowViewModel(
                new AvaloniaFileDialogs(this),
                new RecentProjects(AppPaths.RecentProjectsFile),
                settings: settings,
                recovery: new RecoveryStore(AppPaths.RecoveryDirectory),
                scheduler: new DispatcherDelayScheduler(),
                tokenStore: tokenStore,
                updates: new VelopackUpdateService(() => tokenStore.Token, () => settings.UpdateChannel),
                launcher: new SystemFileLauncher(this),
                myAssets: new MyAssetsLibrary(settings.MyAssetsDirectoryInUse));
        }
        ViewModel = viewModel;
        DataContext = ViewModel;
        if (ViewModel.IsCanvasActive)
            UseCanvasLayout();
        ViewModel.RestartRequested += (_, _) =>
        {
            _restartAfterClose = true;
            Close();
        };
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.Workspace))
                ShowWorkspace();
            else if (e.PropertyName == nameof(MainWindowViewModel.IsOpening))
                BindShortcuts();
        };
        ShowWorkspace();
        // Another Stanley window, or a sync, may have changed My Assets while this one was in the background.
        Activated += (_, _) => _ = ViewModel.CheckMyAssetsAsync();

        // Over anything in the window, whatever it takes or refuses itself.
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnFileDragOver, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(DragDrop.DropEvent, OnFileDrop, RoutingStrategies.Bubble, handledEventsToo: true);

        // F6 and Shift+F6 step between the window's areas, and every button can be reached from the keyboard (docs/accessibility.md).
        LiveAnnouncer.Attach(this, (Panel)Content!); // messages and toasts are read out through it
        var reach = KeyboardReach.Attach(this, Areas);
        _nextArea = new CommunityToolkit.Mvvm.Input.RelayCommand(reach.Next);
        _previousArea = new CommunityToolkit.Mvvm.Input.RelayCommand(reach.Previous);

        BindShortcuts();
        KeyboardShortcuts.Current.Changed += OnShortcutsChanged;
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        Shortcut.RevealWhileCtrlHeld(this); // hold Ctrl: every button shows its shortcut
    }

    internal TabRenamer TabRenamer { get; }

    private readonly CommunityToolkit.Mvvm.Input.IRelayCommand _nextArea;
    private readonly CommunityToolkit.Mvvm.Input.IRelayCommand _previousArea;

    /// <summary>
    /// The window's areas in the order F6 goes round them: the bars along the top, then the panes
    /// and the page from left to right, then the inspector. The File view, while it's open, is the only one.
    /// </summary>
    private IReadOnlyList<Control> Areas()
    {
        if (ViewModel.IsBackstageOpen)
            return [BackstageView];
        var panes = this.GetVisualDescendants().OfType<Control>()
            .Where(c => c is PageNavigatorView or CharacterLibraryView or LayersView or PageEditorView or CharacterEditorView && c.IsEffectivelyVisible)
            .Select(pane => (Pane: pane, At: pane.TranslatePoint(default, this) ?? default))
            .OrderBy(p => Math.Round(p.At.X)).ThenBy(p => p.At.Y).Select(p => p.Pane);
        // A toast showing is the last stop, so its buttons (Open, Show in folder, Undo, Close) can be reached too.
        Control?[] areas = [CanvasTopBarControl, CanvasTopBarControl is null ? TitleBar : null, CanvasTopBarControl is null ? RibbonBar : null, .. panes, InspectorControl, ExportNotice, MyAssetsNotice];
        return [.. areas.OfType<Control>()];
    }

    private void OnFileDragOver(object? sender, DragEventArgs e)
    {
        if (AssetSharing.DroppedFile(e.DataTransfer) != null && ViewModel.MyAssetsPage != null)
            e.DragEffects = DragDropEffects.Copy;
        else if (!e.Handled)
            e.DragEffects = DragDropEffects.None; // nothing here takes it
    }

    private void OnFileDrop(object? sender, DragEventArgs e) => Guarded.Run(() => OnFileDropAsync(e), N("open the dropped file"), ViewModel.ReportProblem);

    private async Task OnFileDropAsync(DragEventArgs e)
    {
        if (AssetSharing.DroppedFile(e.DataTransfer) is not { } path)
            return;
        e.Handled = true;
        await ViewModel.OpenShareFileAsync(path);
    }

    /// <summary>A <c>.stpack</c> file the system asked Stanley to open: shows what's in it, once the window is there to show it in.</summary>
    public void OpenShareFile(string path) => Guarded.Run(() => OpenShareFileAsync(path), N("open {0}"), ViewModel.ReportProblem, Path.GetFileName(path));

    private async Task OpenShareFileAsync(string path)
    {
        if (!IsVisible)
        {
            Opened += OnOpened;
            return;
        }
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
        await ViewModel.OpenShareFileAsync(path);

        void OnOpened(object? sender, EventArgs e)
        {
            Opened -= OnOpened;
            OpenShareFile(path);
        }
    }

    private void OnShortcutsChanged(object? sender, EventArgs e) => BindShortcuts();

    /// <summary>
    /// Listens for the window's own shortcuts on the keys they have now - none of them while
    /// File › Options is waiting for new ones, or pressing Ctrl+S there would save, or while a
    /// comic is being opened.
    /// </summary>
    private void BindShortcuts()
    {
        KeyBindings.Clear();
        if (KeyboardShortcuts.Current.IsRecording || ViewModel.IsOpening)
            return;
        foreach (var shortcut in KeyboardShortcuts.Current.All.Where(s => s.Scope == ShortcutScope.Window))
        {
            var (command, parameter) = shortcut.Id switch
            {
                "Undo" => (ViewModel.UndoCommand, (object?)null),
                "Redo" => (ViewModel.RedoCommand, null),
                "Save" => (ViewModel.SaveCommand, null),
                "SaveAs" => (ViewModel.SaveAsCommand, null),
                "New" => (ViewModel.NewCommand, null),
                "Open" => (ViewModel.OpenBackstageCommand, BackstagePage.Open),
                "File" => (ViewModel.OpenBackstageCommand, null),
                "NextArea" => (_nextArea, null),
                "PreviousArea" => (_previousArea, null),
                _ => throw new InvalidOperationException($"The window doesn't know the shortcut \"{shortcut.Id}\".")
            };
            foreach (var gesture in shortcut.Gestures)
            {
                var binding = new KeyBinding { Gesture = gesture, Command = command };
                if (parameter != null)
                    binding.CommandParameter = parameter;
                KeyBindings.Add(binding);
            }
        }
    }

    public MainWindowViewModel ViewModel { get; }

    /// <summary>The open comic's session: history, pane layout, and which pane the ribbon follows.</summary>
    public EditorWorkspace Workspace => ViewModel.Workspace ?? throw new InvalidOperationException("No comic is open.");

    /// <summary>Exposed for headless UI tests, which live in a separate assembly from the generated x:Name fields.</summary>
    public PageEditorViewModel Editor => ViewModel.Editor ?? throw new InvalidOperationException("No comic is open.");

    /// <summary>Exposed for headless UI tests, which live in a separate assembly from the generated x:Name fields.</summary>
    public EditorHistory History => Workspace.History;

    /// <summary>Exposed for headless UI tests: the window-level ribbon bar, above the dock area.</summary>
    public Control RibbonBarControl => RibbonBar;

    /// <summary>Exposed for headless UI tests: the canvas layout's top bar, or null in the ribbon layout.</summary>
    public CanvasTopBar? CanvasTopBarControl { get; private set; }

    /// <summary>Exposed for headless UI tests: the canvas layout's inspector column, or null in the ribbon layout.</summary>
    public InspectorColumn? InspectorControl { get; private set; }

    /// <summary>Exposed for headless UI tests: the File view.</summary>
    public Backstage BackstageControl => BackstageView;

    /// <summary>
    /// The canvas layout (File › Options › Layout, read at startup): the title bar and the ribbon
    /// give way to one top bar, and the inspector takes the right-hand side - the dock area
    /// between them keeps the Pages, Characters and Layers panes stacked on the left
    /// (<see cref="SidePaneArrangement.Stacked"/>). Done once, before the window shows.
    /// </summary>
    private void UseCanvasLayout()
    {
        ShellDock.Children.Remove(TitleBar);
        ShellDock.Children.Remove(RibbonBar);
        CanvasTopBarControl = new CanvasTopBar();
        DockPanel.SetDock(CanvasTopBarControl, Avalonia.Controls.Dock.Top);
        InspectorControl = new InspectorColumn();
        DockPanel.SetDock(InspectorControl, Avalonia.Controls.Dock.Right);
        ShellDock.Children.Insert(0, CanvasTopBarControl);
        ShellDock.Children.Insert(1, InspectorControl);
    }

    private void ShowWorkspace()
    {
        TabRenamer.End(keep: false);
        var workspace = ViewModel.Workspace;
        EditorDock.Factory = workspace?.Factory;
        EditorDock.Layout = workspace?.Layout;
        EditorDock.IsVisible = workspace != null;
    }

    /// <summary>
    /// Escape leaves the File view. Handled on the way down (tunnel), because the page
    /// canvas under the File view can still have keyboard focus and would otherwise take
    /// Escape for itself (deselect) before the window ever saw it.
    /// </summary>
    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel.IsOpening)
        {
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && ViewModel.IsBackstageOpen && ViewModel.HasDocument && ViewModel.Shortcuts.Recording is null)
        {
            ViewModel.IsBackstageOpen = false;
            e.Handled = true;
        }
    }

    /// <summary>The window is gone for good: end the session cleanly, so its recovery data isn't mistaken for a crash next time.</summary>
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        ViewModel.EndSession();
        KeyboardShortcuts.Current.Changed -= OnShortcutsChanged;
        // Options' "Restart now": only once this session has ended cleanly, so the new one doesn't take it for a crash.
        if (_restartAfterClose)
            AppRestart.StartNewInstance();
    }

    /// <summary>Closing the window with unsaved changes asks first, like Word (or just saves, with AutoSave on); Cancel keeps the window open.</summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_closeConfirmed && ViewModel.IsDirty)
        {
            e.Cancel = true;
            Dispatcher.UIThread.Post(async () =>
            {
                if (await ViewModel.ConfirmDiscardAsync())
                {
                    _closeConfirmed = true;
                    Close();
                }
                else
                    _restartAfterClose = false; // kept open: a later close isn't a restart

            });
        }
        base.OnClosing(e);
    }
}
