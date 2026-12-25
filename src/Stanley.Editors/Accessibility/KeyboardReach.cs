using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Stanley.Editors;

/// <summary>
/// Reaching every tool without a mouse (docs/accessibility.md §3). Stanley's buttons don't take
/// the keyboard when clicked - Delete, the arrows and the tool keys have to keep going to the
/// page - which would leave them out of reach of anyone not using a pointer. So the keyboard
/// gets a way in instead: <see cref="Next"/> and <see cref="Previous"/> (F6, Shift+F6) step
/// between the window's areas, and from then on - or from the first Tab - every button can be
/// focused: Tab and the arrow keys move between them, Enter or Space presses one, Escape goes
/// back to the page. A flyout opened that way takes the keyboard, and gives it back to its
/// button when it closes. The next press of a pointer anywhere puts everything back as it was.
/// </summary>
public sealed class KeyboardReach
{
    private static readonly List<(WeakReference<Control> Control, IDisposable Undo)> Opened = [];
    private static readonly HashSet<Visual> PopupsWaiting = [];
    private static WeakReference<Control>? _opener;
    private static bool _registered;
    private static KeyboardReach? _window;

    private readonly TopLevel _top;
    private readonly Func<IReadOnlyList<Control>> _areas;

    private KeyboardReach(TopLevel top, Func<IReadOnlyList<Control>> areas)
    {
        _top = top;
        _areas = areas;
    }

    /// <summary>Whether buttons can be focused just now: the keyboard is being used to get around.</summary>
    public static bool IsOn { get; private set; }

    /// <summary>
    /// Sets <paramref name="top"/> up to be got around by keyboard. <paramref name="areas"/> gives its
    /// areas - the tool bar, each pane, the page, the inspector - in the order F6 visits them, as
    /// they are when asked.
    /// </summary>
    public static KeyboardReach Attach(TopLevel top, Func<IReadOnlyList<Control>> areas)
    {
        if (!_registered)
        {
            _registered = true;
            Control.LoadedEvent.AddClassHandler<Control>((control, _) => OnLoaded(control));
            // A flyout is a window of its own, or - where the platform has none to give - a layer over
            // the main one whose keys never pass through the window: both are listened to.
            InputElement.KeyDownEvent.AddClassHandler<TopLevel>(OnPreviewKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
            InputElement.KeyDownEvent.AddClassHandler<OverlayPopupHost>(OnPreviewKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
            InputElement.KeyDownEvent.AddClassHandler<TopLevel>(OnKeyDown, RoutingStrategies.Bubble);
            InputElement.KeyDownEvent.AddClassHandler<OverlayPopupHost>(OnKeyDown, RoutingStrategies.Bubble);
            InputElement.PointerPressedEvent.AddClassHandler<TopLevel>((_, _) => TurnOff(), RoutingStrategies.Tunnel, handledEventsToo: true);
            InputElement.PointerPressedEvent.AddClassHandler<OverlayPopupHost>((_, _) => TurnOff(), RoutingStrategies.Tunnel, handledEventsToo: true);
        }
        TurnOff(); // a new window starts as a mouse user's
        var reach = new KeyboardReach(top, areas);
        _window = reach;
        top.Closed += (_, _) =>
        {
            if (ReferenceEquals(_window, reach))
            {
                TurnOff();
                _window = null;
            }
        };
        return reach;
    }

    /// <summary>Moves the keyboard to the next area of the window (F6).</summary>
    public void Next() => Step(1);

    /// <summary>Moves the keyboard to the area before (Shift+F6).</summary>
    public void Previous() => Step(-1);

    private void Step(int by)
    {
        _window = this;
        TurnOn();
        var areas = _areas().Where(area => area.IsEffectivelyVisible && FirstIn(area) is not null).ToList();
        if (areas.Count == 0)
            return;
        var focused = _top.FocusManager?.GetFocusedElement() as Visual;
        var at = focused is null ? -1 : areas.FindIndex(area => ReferenceEquals(area, focused) || area.IsVisualAncestorOf(focused));
        var next = at < 0 ? 0 : ((at + by) % areas.Count + areas.Count) % areas.Count;
        if (FirstIn(areas[next]) is not { } first)
            return;
        // Twice if need be: a pane of the dock that wasn't the active one takes the first for itself.
        for (var tries = 0; tries < 2 && !ReferenceEquals(_top.FocusManager?.GetFocusedElement(), first); tries++)
            if (!first.Focus(NavigationMethod.Tab))
                first.Focus();
    }

    /// <summary>Where the keyboard lands in an area: the page if it's there, the chosen row of a list or the list itself, else the first thing that can take it.</summary>
    private static InputElement? FirstIn(Control area)
    {
        var all = area.GetSelfAndVisualDescendants().OfType<InputElement>()
            .Where(element => element.IsEffectivelyVisible && element.IsEffectivelyEnabled && (element.Focusable || element is Control control && CanOpen(control))).ToList();
        return all.FirstOrDefault(element => element is PageCanvasControl)
            ?? all.FirstOrDefault(element => element is ListBoxItem { IsSelected: true })
            ?? all.FirstOrDefault(element => element is ItemsControl and not SelectingItemsControl) // a list gone through by its own keys: the layers
            ?? all.FirstOrDefault(element => element is not ScrollViewer && KeyboardNavigation.GetIsTabStop(element));
    }

    /// <summary>A control people press that has been told not to take the keyboard from the page.</summary>
    private static bool CanOpen(Control control) =>
        control is Button or SplitButton or ToggleSwitch or Slider or ComboBox or TabItem
        && control.TemplatedParent is null && !control.Focusable;

    private static void TurnOn()
    {
        if (IsOn)
            return;
        IsOn = true;
        if (_window is { } window)
            foreach (var control in window._top.GetVisualDescendants().OfType<Control>())
                Open(control);
    }

    private static void TurnOff()
    {
        if (!IsOn)
            return;
        IsOn = false;
        var focused = _window?._top.FocusManager?.GetFocusedElement();
        var strand = false;
        foreach (var (reference, undo) in Opened)
        {
            strand |= reference.TryGetTarget(out var control) && ReferenceEquals(control, focused);
            undo.Dispose();
        }
        Opened.Clear();
        PopupsWaiting.Clear();
        // The keyboard can't stay on something that no longer takes it: the page has it again.
        if (strand)
            _window?.ToPage();
    }

    private static void Open(Control control)
    {
        if (CanOpen(control))
            Opened.Add((new WeakReference<Control>(control), control.SetValue(InputElement.FocusableProperty, true, BindingPriority.Animation)!));
    }

    private static void OnLoaded(Control control)
    {
        if (!IsOn || !CanOpen(control))
            return;
        Open(control);
        // The first button of a flyout just opened from the keyboard takes it.
        if (PopupOf(control) is { } popup && PopupsWaiting.Add(popup))
            Dispatcher.UIThread.Post(() =>
            {
                PopupsWaiting.Remove(popup);
                if (!IsOn || !popup.IsAttachedToVisualTree() && popup is not TopLevel)
                    return;
                var top = TopLevel.GetTopLevel(popup);
                var focused = top?.FocusManager?.GetFocusedElement() as Visual;
                if (focused is not null && popup.IsVisualAncestorOf(focused))
                    return;
                // A pick closes the gallery too, and the keyboard goes back with it rather than nowhere.
                popup.DetachedFromVisualTree += Closed;

                void Closed(object? sender, VisualTreeAttachmentEventArgs e)
                {
                    popup.DetachedFromVisualTree -= Closed;
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (IsOn && (_window?._top.FocusManager?.GetFocusedElement() is not Visual now || !now.IsAttachedToVisualTree() || PopupOf(now) is null && now is not TextBox and not PageCanvasControl))
                            BackToOpener();
                    }, DispatcherPriority.Input);
                }
                Arrowable(popup).FirstOrDefault()?.Focus(NavigationMethod.Tab);
            }, DispatcherPriority.Input);
    }

    /// <summary>The flyout or menu <paramref name="control"/> is in, if it's in one: a window of its own, or a layer over the main one.</summary>
    private static Visual? PopupOf(Visual control) =>
        control.GetSelfAndVisualAncestors().FirstOrDefault(visual => visual is PopupRoot or OverlayPopupHost);

    private static void OnPreviewKeyDown(Control top, KeyEventArgs e)
    {
        if (e.Key == Key.Tab && (e.KeyModifiers & ~KeyModifiers.Shift) == KeyModifiers.None)
            TurnOn();
        // Whatever is pressed from the keyboard may open a flyout: that's where the keyboard goes back to when it closes.
        // (Noted now - by the time the flyout shows, the keyboard may already have been moved for it.)
        else if (IsOn && e.Key is Key.Enter or Key.Space or Key.Down && e.Source is Control pressed && PopupOf(pressed) is null)
            _opener = new WeakReference<Control>(pressed);
        // On the way down, before a scrolling gallery takes the arrows for itself: a button has no use for them.
        if (IsOn && !e.Handled && e.Source is Button or SplitButton or ToggleSwitch && e.KeyModifiers == KeyModifiers.None
            && e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
            e.Handled = Arrow(top, (Control)e.Source, e.Key);
        // Escape in a gallery: close it, and go back to the button that opened it. (A menu closes itself, a level at a time.)
        else if (IsOn && !e.Handled && e.Key == Key.Escape && e.Source is Button or SplitButton or ToggleSwitch or Slider && PopupOf((Control)e.Source) is { } popup)
        {
            if ((popup as ILogical)?.GetSelfAndLogicalAncestors().OfType<Popup>().FirstOrDefault() is { } hosting)
                hosting.IsOpen = false;
            BackToOpener();
            e.Handled = true;
        }
    }

    private static void BackToOpener()
    {
        if (_opener is not null && _opener.TryGetTarget(out var opener) && opener.IsEffectivelyVisible)
            opener.Focus(NavigationMethod.Tab);
    }

    private static void OnKeyDown(Control top, KeyEventArgs e)
    {
        if (!IsOn || e.Handled || e.Source is not Control source || e.KeyModifiers != KeyModifiers.None)
            return;
        switch (e.Key)
        {
            case Key.Left or Key.Right or Key.Up or Key.Down when source is TabItem:
                e.Handled = Arrow(top, source, e.Key);
                break;
            case Key.Escape when source is not PageCanvasControl && _window is { } window && ReferenceEquals(window._top, top):
                window.ToPage();
                e.Handled = true;
                break;
        }
    }

    /// <summary>Moves the keyboard from <paramref name="source"/> to the nearest button that way, in its flyout or its area of the window. Always true: the key was an arrow on a button.</summary>
    private static bool Arrow(Control top, Control source, Key key)
    {
        var scope = PopupOf(source) ?? _window?.AreaOf(source) ?? top;
        if (Nearest(source, Arrowable(scope), key) is { } next)
        {
            next.Focus(NavigationMethod.Directional);
            next.BringIntoView();
        }
        return true;
    }

    private Control? AreaOf(Visual control) => _areas().FirstOrDefault(area => area.IsVisualAncestorOf(control));

    /// <summary>Gives the keyboard back to the page (or whatever the editor showing has in its place).</summary>
    private void ToPage()
    {
        var page = _top.GetVisualDescendants().OfType<PageCanvasControl>().FirstOrDefault(canvas => canvas.IsEffectivelyVisible);
        page?.Focus();
    }

    private static IEnumerable<Control> Arrowable(Visual scope) =>
        scope.GetVisualDescendants().OfType<Control>().Where(control =>
            control is Button or SplitButton or ToggleSwitch or TabItem && control.TemplatedParent is null
            && control.Focusable && control.IsEffectivelyVisible && control.IsEffectivelyEnabled);

    /// <summary>The control nearest <paramref name="from"/> in the arrow's direction, favouring ones in line with it.</summary>
    private static Control? Nearest(Control from, IEnumerable<Control> among, Key arrow)
    {
        var root = TopLevel.GetTopLevel(from);
        if (root is null || Centre(from, root) is not { } here)
            return null;
        Control? best = null;
        var bestScore = double.MaxValue;
        foreach (var other in among)
        {
            if (ReferenceEquals(other, from) || Centre(other, root) is not { } there)
                continue;
            var (along, across) = arrow switch
            {
                Key.Left => (here.X - there.X, Math.Abs(there.Y - here.Y)),
                Key.Right => (there.X - here.X, Math.Abs(there.Y - here.Y)),
                Key.Up => (here.Y - there.Y, Math.Abs(there.X - here.X)),
                _ => (there.Y - here.Y, Math.Abs(there.X - here.X))
            };
            if (along < 1 || across > along * 2 + 8)
                continue;
            var score = along + across * 3;
            if (score < bestScore)
                (best, bestScore) = (other, score);
        }
        return best;
    }

    private static Point? Centre(Control control, Visual root) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), root);
}
