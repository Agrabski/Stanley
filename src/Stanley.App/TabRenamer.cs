using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Stanley.EditorFramework;

namespace Stanley.App;

/// <summary>
/// Double-click a page's or a character's tab to rename it in place, like a spreadsheet's
/// sheet tab: Enter or a click elsewhere keeps the name, Escape leaves it as it was. The box
/// is laid over the tab rather than put inside it, where Dock would take the presses that
/// place its caret for the start of a tab drag.
/// </summary>
internal sealed class TabRenamer
{
    private const double MinBoxWidth = 120;

    private readonly Panel _overlay;
    private readonly TextBox _box;
    private IRenamablePane? _pane;
    private IInputElement? _focusBefore;

    static TabRenamer() =>
        // On the tab itself: further up, Dock's tab strip takes a double-click as "maximize the window".
        InputElement.DoubleTappedEvent.AddClassHandler<DocumentTabStripItem>((tab, e) =>
        {
            if (TopLevel.GetTopLevel(tab) is MainWindow window && window.TabRenamer.TryBegin(tab, e.Source as Visual))
                e.Handled = true;
        });

    /// <param name="overlay">Fills the window over the tabs; the box is placed in it.</param>
    public TabRenamer(Window window, Panel overlay)
    {
        _overlay = overlay;
        _box = new TextBox
        {
            Name = "TabNameBox",
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            VerticalContentAlignment = VerticalAlignment.Center,
            FontSize = 12,
            MinHeight = 0,
            Padding = new Thickness(6, 0)
        };
        overlay.Children.Add(_box);

        _box.KeyDown += OnKeyDown;
        _box.LostFocus += (_, _) => End(keep: true);
        // Plenty in the window never takes the focus (the inspector's buttons, the tabs), so a press anywhere else ends it too.
        window.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (_pane != null && !(e.Source is Visual pressed && _box.IsVisualAncestorOf(pressed)))
                End(keep: true);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        window.SizeChanged += (_, _) => End(keep: true); // the tab moves out from under the box
    }

    private bool TryBegin(DocumentTabStripItem tab, Visual? pressed)
    {
        // The close cross has a double-click of its own: two clicks.
        if (tab.DataContext is not IRenamablePane pane || pressed?.FindAncestorOfType<Button>(includeSelf: true) != null
            || tab.TranslatePoint(default, _overlay) is not { } corner)
            return false;

        _pane = pane;
        _focusBefore = TopLevel.GetTopLevel(tab)?.FocusManager?.GetFocusedElement();
        _box.Text = pane.TabName;
        _box.Margin = new Thickness(corner.X, corner.Y, 0, 0);
        _box.Width = Math.Max(MinBoxWidth, tab.Bounds.Width);
        _box.Height = tab.Bounds.Height;
        _box.IsVisible = true;
        // After the click is over with: it still gives the page the keyboard.
        Dispatcher.UIThread.Post(() =>
        {
            if (_pane is null)
                return;
            _box.Focus();
            _box.SelectAll();
        });
        return true;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
            return;
        End(keep: e.Key == Key.Enter);
        _focusBefore?.Focus(); // back to the page: its tool keys, Delete, arrows
        e.Handled = true;
    }

    /// <summary>Puts the box away - with the comic closing under it, say, <paramref name="keep"/> false.</summary>
    public void End(bool keep)
    {
        if (_pane is not { } pane)
            return;
        _pane = null; // first: hiding the box takes the focus from it, which ends up here again
        _box.IsVisible = false;
        if (keep)
            pane.TabName = _box.Text ?? "";
    }
}
