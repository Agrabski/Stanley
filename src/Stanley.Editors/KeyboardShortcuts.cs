using Avalonia.Controls;
using Avalonia.Input;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>Where a shortcut is listened for.</summary>
public enum ShortcutScope
{
    /// <summary>Anywhere in the window, while typing too - so it can't be a plain letter.</summary>
    Window,

    /// <summary>On the page (and, for Duplicate, in the Pages pane).</summary>
    Page,

    /// <summary>On the page with a character selected, when it comes before a tool's key - F is both Front view and Freeform.</summary>
    Character
}

/// <summary>
/// One thing with a keyboard shortcut, and the keys that do it now: its defaults unless the
/// user chose others. <see cref="Shortcut.ForProperty"/> shows them on buttons and menu items.
/// </summary>
public sealed class ShortcutEntry
{
    private readonly List<WeakReference<Control>> _shownOn = [];
    private int _pruneAt = 32;

    internal ShortcutEntry(string id, string name, string group, ShortcutScope scope, string defaults)
    {
        Id = id;
        Name = name;
        Group = group;
        Scope = scope;
        Defaults = KeyboardShortcuts.ParseKeys(defaults) ?? throw new ArgumentException(defaults);
        Gestures = Defaults;
    }

    /// <summary>What settings and XAML call it.</summary>
    public string Id { get; }
    public string Name { get; }

    /// <summary>The heading it's under in File › Options.</summary>
    public string Group { get; }
    public ShortcutScope Scope { get; }
    public IReadOnlyList<KeyGesture> Defaults { get; }

    /// <summary>The keys that do it, the one to show first; empty if the user took them all away.</summary>
    public IReadOnlyList<KeyGesture> Gestures { get; private set; }

    public KeyGesture? Gesture => Gestures.Count > 0 ? Gestures[0] : null;

    /// <summary>The first keys as people write them (<c>Ctrl+D</c>, <c>Ctrl++</c>), or empty.</summary>
    public string Text => Gesture is { } gesture ? KeyboardShortcuts.TextOf(gesture) : "";

    public bool IsCustom => !Gestures.SequenceEqual(Defaults);

    internal void Set(IReadOnlyList<KeyGesture> gestures)
    {
        Gestures = gestures;
        _shownOn.RemoveAll(w => !w.TryGetTarget(out _));
        foreach (var reference in _shownOn)
            if (reference.TryGetTarget(out var control) && Shortcut.GetFor(control) == Id)
                Show(control);
    }

    /// <summary>Keeps <paramref name="control"/> showing these keys, without keeping it alive.</summary>
    internal void ShowOn(Control control)
    {
        if (_shownOn.Count >= _pruneAt)
        {
            _shownOn.RemoveAll(w => !w.TryGetTarget(out _));
            _pruneAt = Math.Max(32, _shownOn.Count * 2);
        }
        _shownOn.Add(new WeakReference<Control>(control));
        Show(control);
    }

    private void Show(Control control)
    {
        if (control is MenuItem item)
            item.InputGesture = Gesture;
        else
            Shortcut.SetKeys(control, Text);
    }
}

/// <summary>
/// Every keyboard shortcut that can be changed (File › Options › Keyboard shortcuts), in one
/// place: the page, the window, the keycaps and the menus all read it here, so they can't
/// disagree. Keys whose job depends on what's going on - Enter, Esc, Delete, the arrows,
/// Space - are fixed and aren't in it. See docs/keyboard-shortcuts.md.
/// </summary>
public sealed class KeyboardShortcuts
{
    private static readonly Key[] FixedKeys =
        [Key.Escape, Key.Enter, Key.Tab, Key.Space, Key.Back, Key.Delete, Key.F2, Key.Left, Key.Right, Key.Up, Key.Down];

    /// <summary>The app's shortcuts. XAML is loaded with nothing to pass one in, so there's one for the process.</summary>
    public static KeyboardShortcuts Current { get; } = new();

    /// <summary>In the order File › Options lists them.</summary>
    public IReadOnlyList<ShortcutEntry> All { get; } =
    [
        new("New", N("New comic"), N("Comic"), ShortcutScope.Window, "Ctrl+N"),
        new("Open", N("Open"), N("Comic"), ShortcutScope.Window, "Ctrl+O"),
        new("Save", N("Save"), N("Comic"), ShortcutScope.Window, "Ctrl+S"),
        new("SaveAs", N("Save As"), N("Comic"), ShortcutScope.Window, "Ctrl+Shift+S, F12"),
        new("File", N("File view"), N("Comic"), ShortcutScope.Window, "Alt+F"),
        new("Undo", N("Undo"), N("Edit"), ShortcutScope.Window, "Ctrl+Z"),
        new("Redo", N("Redo"), N("Edit"), ShortcutScope.Window, "Ctrl+Y, Ctrl+Shift+Z"),
        new("Cut", N("Cut"), N("Edit"), ShortcutScope.Page, "Ctrl+X"),
        new("Copy", N("Copy"), N("Edit"), ShortcutScope.Page, "Ctrl+C"),
        new("Paste", N("Paste"), N("Edit"), ShortcutScope.Page, "Ctrl+V"),
        new("Duplicate", N("Duplicate"), N("Edit"), ShortcutScope.Page, "Ctrl+D"),
        new("Group", N("Group"), N("Edit"), ShortcutScope.Page, "Ctrl+G"),
        new("Ungroup", N("Ungroup"), N("Edit"), ShortcutScope.Page, "Ctrl+Shift+G"),
        new("AlignLeft", N("Align left"), N("Arrange"), ShortcutScope.Page, "Alt+A"),
        new("AlignCentre", N("Align centre"), N("Arrange"), ShortcutScope.Page, "Alt+H"),
        new("AlignRight", N("Align right"), N("Arrange"), ShortcutScope.Page, "Alt+D"),
        new("AlignTop", N("Align top"), N("Arrange"), ShortcutScope.Page, "Alt+W"),
        new("AlignMiddle", N("Align middle"), N("Arrange"), ShortcutScope.Page, "Alt+V"),
        new("AlignBottom", N("Align bottom"), N("Arrange"), ShortcutScope.Page, "Alt+S"),
        new("DistributeHorizontally", N("Distribute horizontally"), N("Arrange"), ShortcutScope.Page, ""),
        new("DistributeVertically", N("Distribute vertically"), N("Arrange"), ShortcutScope.Page, ""),
        new("Bold", N("Bold"), N("Lettering"), ShortcutScope.Page, "Ctrl+B"),
        new("Italic", N("Italic"), N("Lettering"), ShortcutScope.Page, "Ctrl+I"),
        new("Select", N("Select"), N("Tools"), ShortcutScope.Page, "V"),
        new("Pan", N("Pan"), N("Tools"), ShortcutScope.Page, "H"),
        new("Panel", N("Panel"), N("Tools"), ShortcutScope.Page, "P"),
        new("Bubble", N("Bubble"), N("Tools"), ShortcutScope.Page, "B"),
        new("Text", N("Text"), N("Tools"), ShortcutScope.Page, "T"),
        new("Draw", N("Draw"), N("Tools"), ShortcutScope.Page, "D"),
        new("Freeform", N("Freeform"), N("Tools"), ShortcutScope.Page, "F"),
        new("Line", N("Line"), N("Tools"), ShortcutScope.Page, "L"),
        new("Rectangle", N("Rectangle"), N("Tools"), ShortcutScope.Page, "R"),
        new("Ellipse", N("Ellipse"), N("Tools"), ShortcutScope.Page, "E"),
        new("FrontView", N("Front view"), N("Selected character"), ShortcutScope.Character, "F"),
        new("TurnedView", N("Turned view"), N("Selected character"), ShortcutScope.Character, "Q"),
        new("SideView", N("Side view"), N("Selected character"), ShortcutScope.Character, "S"),
        new("ZoomIn", N("Zoom in"), N("Zoom"), ShortcutScope.Page, "Ctrl+OemPlus"),
        new("ZoomOut", N("Zoom out"), N("Zoom"), ShortcutScope.Page, "Ctrl+OemMinus"),
        new("FitPage", N("Fit page"), N("Zoom"), ShortcutScope.Page, "Ctrl+D0"),
        new("ActualSize", N("Actual size"), N("Zoom"), ShortcutScope.Page, "Ctrl+D1"),
        new("NextArea", N("Next area of the window"), N("Keyboard"), ShortcutScope.Window, "F6"),
        new("PreviousArea", N("Previous area of the window"), N("Keyboard"), ShortcutScope.Window, "Shift+F6"),
    ];

    /// <summary>Any shortcut's keys changed, or <see cref="IsRecording"/> did.</summary>
    public event EventHandler? Changed;

    public ShortcutEntry this[string id] => All.FirstOrDefault(e => e.Id == id) ?? throw new ArgumentException($"No shortcut is called \"{id}\".", nameof(id));

    /// <summary>The next keys pressed are being chosen for something, not used: every shortcut stands aside.</summary>
    public bool IsRecording
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// What <paramref name="key"/> does on the page. The Cmd key counts as Ctrl and the number
    /// pad as the keys it repeats; Shift is let off when nothing else uses it (Ctrl++ is
    /// Ctrl+Shift+= on many keyboards).
    /// </summary>
    public ShortcutEntry? OnPage(Key key, KeyModifiers modifiers, bool hasCharacter)
    {
        var pressed = Normal(key, modifiers);
        return Find(pressed) ?? (modifiers.HasFlag(KeyModifiers.Shift) ? Find(new KeyGesture(pressed.Key, pressed.KeyModifiers & ~KeyModifiers.Shift)) : null);

        ShortcutEntry? Find(KeyGesture gesture) =>
            (hasCharacter ? All.FirstOrDefault(e => e.Scope == ShortcutScope.Character && e.Gestures.Contains(gesture)) : null)
            ?? All.FirstOrDefault(e => e.Scope == ShortcutScope.Page && e.Gestures.Contains(gesture));
    }

    /// <summary>Why <paramref name="gesture"/> can't be <paramref name="entry"/>'s, to tell the user; null if it can.</summary>
    public static string? ProblemWith(ShortcutEntry entry, KeyGesture gesture)
    {
        if (FixedKeys.Contains(gesture.Key))
            return T("{0} is taken: Enter, Esc, Delete, Space, Tab, F2 and the arrows keep their own jobs.", TextOf(gesture));
        if (entry.Scope != ShortcutScope.Window)
            return null;

        // The window hears these before a text box does, so they mustn't be anything one types or edits with.
        var ctrl = gesture.KeyModifiers.HasFlag(KeyModifiers.Control);
        var alt = gesture.KeyModifiers.HasFlag(KeyModifiers.Alt);
        if (!ctrl && !alt && gesture.Key is < Key.F1 or > Key.F24)
            return T("{0} works while you're typing too, so it needs Ctrl, Alt or a function key.", T(entry.Name));
        if (ctrl && alt)
            return T("{0} types a letter like ą or € on some keyboards.", TextOf(gesture));
        if (gesture.KeyModifiers == KeyModifiers.Control && gesture.Key is Key.A or Key.C or Key.V or Key.X)
            return T("{0} is needed for the text you're typing.", TextOf(gesture));
        return null;
    }

    /// <summary>
    /// Makes <paramref name="gesture"/> the keys for <paramref name="entry"/>, instead of any it
    /// had (null: no keys at all), and takes them from whatever used them - which is returned.
    /// The caller has checked <see cref="ProblemWith"/>.
    /// </summary>
    public IReadOnlyList<ShortcutEntry> Assign(ShortcutEntry entry, KeyGesture? gesture) =>
        Give(entry, gesture is null ? [] : [Normal(gesture.Key, gesture.KeyModifiers)]);

    /// <summary>Gives <paramref name="entry"/> its default keys back, taking them from whatever got them since - which is returned.</summary>
    public IReadOnlyList<ShortcutEntry> Reset(ShortcutEntry entry) => Give(entry, entry.Defaults);

    public void ResetAll()
    {
        foreach (var entry in All)
            entry.Set(entry.Defaults);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Takes the user's saved choices (<see cref="Custom"/>'s form), everything else going to its default. What can't be read or used is ignored.</summary>
    public void Load(IReadOnlyDictionary<string, string> custom)
    {
        foreach (var entry in All)
        {
            var saved = custom.TryGetValue(entry.Id, out var keys) ? ParseKeys(keys) : null;
            entry.Set(saved is not null && saved.All(g => ProblemWith(entry, g) is null) ? saved : entry.Defaults);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The shortcuts that aren't at their defaults: id to keys, like <c>Ctrl+Y, Ctrl+Shift+Z</c>.</summary>
    public IReadOnlyDictionary<string, string> Custom =>
        All.Where(e => e.IsCustom).ToDictionary(e => e.Id, e => string.Join(", ", e.Gestures.Select(Written)));

    private List<ShortcutEntry> Give(ShortcutEntry entry, IReadOnlyList<KeyGesture> gestures)
    {
        var losers = All.Where(other => other != entry && Clash(entry, other) && other.Gestures.Any(gestures.Contains)).ToList();
        foreach (var loser in losers)
            loser.Set([.. loser.Gestures.Where(g => !gestures.Contains(g))]);
        entry.Set(gestures);
        Changed?.Invoke(this, EventArgs.Empty);
        return losers;
    }

    /// <summary>Whether two shortcuts can't share keys. A selected character's may be a tool's as well: with a character selected they're its, otherwise the tool's.</summary>
    private static bool Clash(ShortcutEntry a, ShortcutEntry b) =>
        !(a.Scope == ShortcutScope.Character && b.Scope == ShortcutScope.Page || a.Scope == ShortcutScope.Page && b.Scope == ShortcutScope.Character);

    private static KeyGesture Normal(Key key, KeyModifiers modifiers)
    {
        if (modifiers.HasFlag(KeyModifiers.Meta))
            modifiers = modifiers & ~KeyModifiers.Meta | KeyModifiers.Control;
        key = key switch
        {
            Key.Add => Key.OemPlus,
            Key.Subtract => Key.OemMinus,
            >= Key.NumPad0 and <= Key.NumPad9 => Key.D0 + (key - Key.NumPad0),
            _ => key
        };
        return new KeyGesture(key, modifiers);
    }

    /// <summary>Keys separated by commas, as the settings file has them; null if any can't be read.</summary>
    internal static IReadOnlyList<KeyGesture>? ParseKeys(string text)
    {
        var gestures = new List<KeyGesture>();
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var words = part.Split('+', StringSplitOptions.TrimEntries);
            var modifiers = KeyModifiers.None;
            foreach (var word in words[..^1])
            {
                var modifier = word.ToLowerInvariant() switch
                {
                    "ctrl" => KeyModifiers.Control,
                    "shift" => KeyModifiers.Shift,
                    "alt" => KeyModifiers.Alt,
                    _ => KeyModifiers.None
                };
                if (modifier == KeyModifiers.None)
                    return null;
                modifiers |= modifier;
            }
            if (!Enum.TryParse<Key>(words[^1], ignoreCase: true, out var key) || !Enum.IsDefined(key) || key == Key.None)
                return null;
            gestures.Add(new KeyGesture(key, modifiers));
        }
        return gestures;
    }

    private static string Written(KeyGesture gesture) => Modifiers(gesture) + gesture.Key;

    /// <summary>Keys the way they're printed on the keyboard: <c>Ctrl+0</c>, not <c>Ctrl+D0</c>.</summary>
    public static string TextOf(KeyGesture gesture) => Modifiers(gesture) + gesture.Key switch
    {
        >= Key.D0 and <= Key.D9 => ((char)('0' + (gesture.Key - Key.D0))).ToString(),
        Key.OemPlus => "+",
        Key.OemMinus => "−",
        Key.OemComma => ",",
        Key.OemPeriod => ".",
        Key.OemQuestion => "/",
        Key.OemSemicolon => ";",
        Key.OemQuotes => "'",
        Key.OemOpenBrackets => "[",
        Key.OemCloseBrackets => "]",
        Key.OemPipe or Key.OemBackslash => "\\",
        Key.OemTilde => "`",
        Key.Multiply => "Num *",
        Key.Divide => "Num /",
        Key.Decimal => "Num .",
        Key.PageUp => "PgUp",
        Key.PageDown => "PgDn",
        Key.Delete => "Del",
        Key.Escape => "Esc",
        Key.Back => "Backspace",
        var key => key.ToString()
    };

    private static string Modifiers(KeyGesture gesture) =>
        (gesture.KeyModifiers.HasFlag(KeyModifiers.Control) ? "Ctrl+" : "")
        + (gesture.KeyModifiers.HasFlag(KeyModifiers.Alt) ? "Alt+" : "")
        + (gesture.KeyModifiers.HasFlag(KeyModifiers.Shift) ? "Shift+" : "");
}
