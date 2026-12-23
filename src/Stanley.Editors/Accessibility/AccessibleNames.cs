using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Stanley.Editors;

/// <summary>
/// Gives every control a person operates a name for screen readers, without anyone writing one:
/// most of Stanley's buttons are an icon with a tooltip, which a screen reader would read out as
/// "button" - or worse, as the icon's type. Registered once (<see cref="Register"/>), it names
/// each button, toggle, menu item, list item, slider and box from what a sighted person reads:
/// its own words, the start of its tooltip, its shortcut's name or the label beside it. The rest
/// of the tooltip becomes the help text. A name written on the control
/// (<c>AutomationProperties.Name</c>) always wins: these are set at style priority.
/// See docs/accessibility.md.
/// </summary>
public static class AccessibleNames
{
    /// <summary>What this class last set on a control, so it can be taken back when the tooltip or words change.</summary>
    private static readonly AttachedProperty<IDisposable?> GivenProperty =
        AvaloniaProperty.RegisterAttached<Control, IDisposable?>("Given", typeof(AccessibleNames));

    private static readonly AttachedProperty<bool> ChoiceWatchedProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("ChoiceWatched", typeof(AccessibleNames));

    /// <summary>What's added to the name of the item chosen in a gallery, which the eye knows by its frame and tick.</summary>
    public const string Chosen = ", chosen";

    private static readonly HashSet<Control> Waiting = [];
    private static bool _registered;

    /// <summary>The longest tooltip opening that still makes a good name; past it a shortcut's name is better.</summary>
    private const int ShortName = 32;

    /// <summary>Starts naming controls, in every window, from now on. Safe to call again.</summary>
    public static void Register()
    {
        if (_registered)
            return;
        _registered = true;
        Announcements.Register();
        Control.LoadedEvent.AddClassHandler<Control>((control, _) =>
        {
            if (!Speaks(control))
                return;
            // The chosen one of a gallery (class "worn": framed, tinted, ticked) says so too, as it comes and goes.
            if (control.Classes.Contains("choice") && !control.GetValue(ChoiceWatchedProperty))
            {
                control.SetValue(ChoiceWatchedProperty, true);
                control.Classes.CollectionChanged += (_, _) => Again(control);
            }
            Refresh(control);
        });
        ToolTip.TipProperty.Changed.AddClassHandler<Control>((control, _) => Again(control));
        Shortcut.ForProperty.Changed.AddClassHandler<Control>((control, _) => Again(control));
        ContentControl.ContentProperty.Changed.AddClassHandler<ContentControl>((control, _) => Again(control));
        // What a list item shows is only there once its template is.
        TemplatedControl.TemplateAppliedEvent.AddClassHandler<TemplatedControl>((control, _) => Again(control));
        // Words inside a button, or a label beside a box, changed: whoever is named after them follows.
        TextBlock.TextProperty.Changed.AddClassHandler<TextBlock>((text, _) =>
        {
            if (!text.IsLoaded)
                return;
            Visual? ancestor = text;
            for (var depth = 0; depth < 8 && ancestor is not null; depth++, ancestor = ancestor.GetVisualParent())
                if (ancestor is Control control && Speaks(control))
                {
                    Again(control);
                    return;
                }
            if (text.Parent is Panel panel)
                foreach (var sibling in panel.Children)
                    if (IsInput(sibling))
                        Again(sibling);
        });
    }

    /// <summary>Whether <paramref name="control"/> is something a person operates, so has to say what it is.</summary>
    public static bool Speaks(Control control) => control switch
    {
        // A part of another control's template speaks through that control - but a text box is where the keyboard really is.
        TextBox => true,
        { TemplatedParent: not null } => false,
        Button or SplitButton or ToggleSwitch or MenuItem or ComboBox or Slider or NumericUpDown or ListBoxItem or TabItem or TreeViewItem => true,
        _ => false
    };

    /// <summary>A box, slider or switch: named by the label beside it rather than by what's in it.</summary>
    private static bool IsInput(Control control) => control is TextBox or Slider or NumericUpDown or ComboBox or ToggleSwitch;

    private static void Again(Control control)
    {
        if (!control.IsLoaded || !Speaks(control) || !Waiting.Add(control))
            return;
        if (Waiting.Count == 1)
            Dispatcher.UIThread.Post(() =>
            {
                var controls = Waiting.ToList();
                Waiting.Clear();
                foreach (var waiting in controls)
                    Refresh(waiting);
            }, DispatcherPriority.Background);
    }

    /// <summary>Names <paramref name="control"/> afresh. Public for a control built in code that changes what it says some other way.</summary>
    public static void Refresh(Control control)
    {
        control.GetValue(GivenProperty)?.Dispose();
        control.ClearValue(GivenProperty);
        var (name, help) = Describe(control);
        if (name is null && help is null)
            return;
        var given = new Given(
            name is null ? null : control.SetValue(AutomationProperties.NameProperty, name, BindingPriority.Style),
            help is null ? null : control.SetValue(AutomationProperties.HelpTextProperty, help, BindingPriority.Style));
        control.SetValue(GivenProperty, given);
    }

    /// <summary>The name and help text <paramref name="control"/> gets when nobody wrote any on it; null for either it can't work out.</summary>
    public static (string? Name, string? Help) Describe(Control control)
    {
        var tip = TipText(control);
        var name = IsInput(control) ? InputName(control, tip) : ActionName(control, tip);
        if (name is not null && control.Classes.Contains("choice") && control.Classes.Contains("worn"))
            name += Chosen;
        // A box inside another control (a number box's, a font size box's) is that control to the person using it.
        if (name is null && Owner(control) is { } owner)
        {
            var (ownerName, ownerHelp) = Describe(owner);
            return (Clean(AutomationProperties.GetName(owner)) ?? ownerName, tip ?? ownerHelp);
        }
        return (name, tip is not null && tip != name ? tip : null);
    }

    private static string? InputName(Control control, string? tip) =>
        LabelBeside(control) ?? Head(tip) ?? Clean(control switch
        {
            TextBox box => box.PlaceholderText,
            ComboBox combo => combo.PlaceholderText,
            _ => null
        });

    private static string? ActionName(Control control, string? tip)
    {
        if ((control.DataContext as IAccessibleName ?? (control as ContentControl)?.Content as IAccessibleName) is { } named && control is ListBoxItem or TreeViewItem)
            return Clean(named.AccessibleName);
        var words = Words(control);
        // A dropdown showing what's chosen says what it chooses, too: "Hair: None".
        if (control is DropDownButton && words is not null && RowLabel(control) is { } label)
            return $"{label}: {words}";
        if (words is not null && words.Count(char.IsLetter) >= 3)
            return words;
        var head = Head(tip);
        if (head is not null && head.Length <= ShortName)
            return head;
        var shortcut = Shortcut.GetFor(control) is { } id ? KeyboardShortcuts.Current[id].Name : null;
        return shortcut ?? head ?? words;
    }

    /// <summary>What <paramref name="control"/> is inside and stands for: the control whose template it's part of, or one that holds nothing else.</summary>
    private static Control? Owner(Control control) =>
        control.TemplatedParent as Control
        ?? (control.Parent is ContentControl parent && ReferenceEquals(parent.Content, control) ? parent : null);

    /// <summary>The words showing in <paramref name="control"/>: its text, or every piece of text in what it holds.</summary>
    private static string? Words(Control control)
    {
        // A tab or a menu item is its heading, whatever it opens.
        if (control is MenuItem or HeaderedContentControl)
        {
            return ((control as MenuItem)?.Header ?? (control as HeaderedContentControl)?.Header) switch
            {
                string heading => Clean(heading.Replace("_", "")),
                Control heading => Said(TextBlocks(heading)),
                _ => null
            };
        }
        if (control is ContentControl { Content: string text })
            return Clean(text);
        // Written in XAML it's in the logical tree at once; made by a template it's only in the visual one.
        var blocks = control is ContentControl { Content: Control content } ? TextBlocks(content) : control.GetVisualDescendants().OfType<TextBlock>();
        return Said(blocks);
    }

    private static string? Said(IEnumerable<TextBlock> blocks) => Clean(string.Join(" ", blocks
        .Where(block => block.IsVisible && !string.IsNullOrWhiteSpace(block.Text))
        .Select(block => block.Text!.Trim()).Distinct()));

    /// <summary>The label of the inspector row <paramref name="control"/> is in, if it's in one.</summary>
    private static string? RowLabel(Control control) =>
        control.Parent is Panel row && row.Classes.Contains("propertyRow")
            ? Clean(row.Children.OfType<TextBlock>().FirstOrDefault(text => text.Classes.Contains("propertyLabel"))?.Text)
            : null;

    /// <summary>The label a box, slider or switch sits beside: the nearest text before it in its row, or before the row it's alone in.</summary>
    private static string? LabelBeside(Control control)
    {
        for (var depth = 0; depth < 2 && control.Parent is Panel panel; depth++)
        {
            var index = panel.Children.IndexOf(control);
            for (var i = index - 1; i >= 0; i--)
                if (panel.Children[i] is TextBlock { IsVisible: true } label && Clean(label.Text) is { } text)
                    return text.TrimEnd(':');
            // One level up only from a wrapper with nothing else to operate in it (a slider with its value box, say).
            if (panel.Children.Any(child => child != control && child is not SliderValueBox && Speaks(child)))
                return null;
            control = panel;
        }
        return null;
    }

    /// <summary>Everything a tooltip says, whether it's words or a little layout of them.</summary>
    private static string? TipText(Control control) => ToolTip.GetTip(control) switch
    {
        string text => Clean(text),
        Control tip => Clean(string.Join("\n", TextBlocks(tip).Select(block => block.Text?.Trim()).Where(text => !string.IsNullOrEmpty(text)))),
        _ => null
    };

    private static IEnumerable<TextBlock> TextBlocks(Control root) =>
        root is TextBlock self ? [self] : root.GetLogicalDescendants().OfType<TextBlock>();

    /// <summary>What a tooltip opens with - "Cut" of "Cut - take what's selected off the page" - which is its name; the rest explains.</summary>
    public static string? Head(string? tip)
    {
        if (Clean(tip) is not { } text)
            return null;
        var end = text.Length;
        foreach (var stop in (string[])["\n", "   ", " - ", " – ", " — ", ". ", ": ", " ("])
            if (text.IndexOf(stop, StringComparison.Ordinal) is > 0 and var at && at < end)
                end = at;
        return Clean(text[..end].TrimEnd('.', '…', ':', ' '));
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private sealed class Given(IDisposable? name, IDisposable? help) : IDisposable
    {
        public void Dispose()
        {
            name?.Dispose();
            help?.Dispose();
        }
    }
}
