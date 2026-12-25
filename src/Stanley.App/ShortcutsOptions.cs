using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Input;
using Stanley.App.Documents;
using Stanley.Editors;
using static Stanley.Localization.Loc;

namespace Stanley.App;

/// <summary>
/// File › Options › Keyboard shortcuts: every shortcut in <see cref="KeyboardShortcuts"/> with
/// its keys on a button - click it and press the new ones. Changes work at once, everywhere the
/// keys are shown, and are kept in <see cref="AppSettings.Shortcuts"/>.
/// </summary>
public sealed class ShortcutsOptions : INotifyPropertyChanged
{
    private readonly KeyboardShortcuts _shortcuts;
    private readonly AppSettings _settings;
    private ShortcutRow? _recording;

    public ShortcutsOptions(KeyboardShortcuts shortcuts, AppSettings settings)
    {
        _shortcuts = shortcuts;
        _settings = settings;
        _shortcuts.IsRecording = false;
        _shortcuts.Load(settings.Shortcuts);
        Groups = [.. shortcuts.All.GroupBy(e => e.Group).Select(g => new ShortcutGroup(T(g.Key), [.. g.Select(e => new ShortcutRow(this, e))]))];
        ResetAllCommand = new RelayCommand(() =>
        {
            StopRecording();
            _shortcuts.ResetAll();
            Changed(null, null);
        });
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public IReadOnlyList<ShortcutGroup> Groups { get; }
    public ICommand ResetAllCommand { get; }
    public bool HasCustom => _shortcuts.Custom.Count > 0;

    /// <summary>The row waiting for its new keys, if any.</summary>
    public ShortcutRow? Recording => _recording;

    /// <summary>Waits for <paramref name="row"/>'s new keys; again on the same row, stops waiting.</summary>
    internal void Record(ShortcutRow row)
    {
        var again = _recording == row;
        StopRecording();
        if (again)
            return;
        _recording = row;
        _shortcuts.IsRecording = true;
        Say(row, T("Press the new keys. Esc keeps the old ones, Backspace leaves none."));
    }

    public void StopRecording()
    {
        if (_recording is not { } row)
            return;
        _recording = null;
        _shortcuts.IsRecording = false;
        Say(row, null);
    }

    /// <summary>A key went down while recording. A modifier alone waits for the rest; keys that can't be used say why and wait for others.</summary>
    public void Press(Key key, KeyModifiers modifiers)
    {
        if (_recording is not { } row || key is Key.None or Key.DeadCharProcessed or Key.ImeProcessed or Key.LeftCtrl or Key.RightCtrl
            or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.CapsLock or Key.NumLock)
            return;
        if (modifiers == KeyModifiers.None && key == Key.Escape)
        {
            StopRecording();
            return;
        }

        KeyGesture? gesture = modifiers == KeyModifiers.None && key is (Key.Back or Key.Delete) ? null : new KeyGesture(key, modifiers);
        if (gesture is not null && KeyboardShortcuts.ProblemWith(row.Entry, gesture) is { } problem)
        {
            Say(row, T("{0} Press others, or Esc.", problem));
            return;
        }
        StopRecording();
        var losers = _shortcuts.Assign(row.Entry, gesture);
        Changed(row, Lost(losers));
    }

    internal void Reset(ShortcutRow row)
    {
        StopRecording();
        var losers = _shortcuts.Reset(row.Entry);
        Changed(row, Lost(losers));
    }

    /// <summary>What the keys were taken from, so nothing stops working unannounced; null if they were free.</summary>
    private static string? Lost(IReadOnlyList<ShortcutEntry> losers) => losers.Count == 0 ? null
        : string.Join(" ", losers.Select(l => l.Gesture is null ? T("{0} used it, and has no shortcut left.", T(l.Name)) : T("{0} used it, and is {1} now.", T(l.Name), l.Text)));

    private void Changed(ShortcutRow? row, string? note)
    {
        _settings.SetShortcuts(_shortcuts.All.Select(e => e.Id), _shortcuts.Custom);
        foreach (var other in Groups.SelectMany(g => g.Rows))
        {
            other.Note = other == row ? note : null;
            other.Refresh();
        }
        Raise(nameof(HasCustom));
    }

    /// <summary>Puts <paramref name="note"/> under <paramref name="row"/>, where the user is looking, and clears any other.</summary>
    private void Say(ShortcutRow row, string? note)
    {
        foreach (var other in Groups.SelectMany(g => g.Rows).Where(r => r == row || r.Note is not null))
        {
            other.Note = other == row ? note : null;
            other.Refresh();
        }
    }

    private void Raise([CallerMemberName] string? property = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}

/// <summary>A heading and the shortcuts under it.</summary>
public sealed record ShortcutGroup(string Name, IReadOnlyList<ShortcutRow> Rows);

/// <summary>One shortcut in File › Options.</summary>
public sealed class ShortcutRow : INotifyPropertyChanged
{
    private readonly ShortcutsOptions _options;

    internal ShortcutRow(ShortcutsOptions options, ShortcutEntry entry)
    {
        _options = options;
        Entry = entry;
        RecordCommand = new RelayCommand(() => _options.Record(this));
        ResetCommand = new RelayCommand(() => _options.Reset(this));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ShortcutEntry Entry { get; }
    /// <summary>The entry keeps its English name, which is what its catalogue entry is under.</summary>
    public string Name => T(Entry.Name);
    public bool IsRecording => _options.Recording == this;
    public bool IsCustom => Entry.IsCustom;
    public string KeysText => IsRecording ? T("Press keys…")
        : Entry.Gesture is null ? Tc("no shortcut", "None")
        : string.Join(T(" or "), Entry.Gestures.Select(KeyboardShortcuts.TextOf));
    public string ResetTip => T("Back to {0}", string.Join(T(" or "), Entry.Defaults.Select(KeyboardShortcuts.TextOf)));

    /// <summary>What to press, why the keys pressed won't do, or what they were taken from.</summary>
    public string? Note { get; internal set; }
    public ICommand RecordCommand { get; }
    public ICommand ResetCommand { get; }

    internal void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
}
