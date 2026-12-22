using Avalonia.Input;
using Xunit;

namespace Stanley.Editors.Tests;

/// <summary>The shortcuts people can change (#139): what a key does, whose it becomes, and how that's written down.</summary>
public class KeyboardShortcutsTests
{
    private readonly KeyboardShortcuts _shortcuts = new();

    private string? OnPage(Key key, KeyModifiers modifiers = KeyModifiers.None, bool hasCharacter = false) =>
        _shortcuts.OnPage(key, modifiers, hasCharacter)?.Id;

    [Theory]
    [InlineData(Key.V, KeyModifiers.None, "Select")]
    [InlineData(Key.V, KeyModifiers.Control, "Paste")]
    [InlineData(Key.V, KeyModifiers.Meta, "Paste")]
    [InlineData(Key.G, KeyModifiers.Control, "Group")]
    [InlineData(Key.G, KeyModifiers.Control | KeyModifiers.Shift, "Ungroup")]
    [InlineData(Key.OemPlus, KeyModifiers.Control | KeyModifiers.Shift, "ZoomIn")]
    [InlineData(Key.Add, KeyModifiers.Control, "ZoomIn")]
    [InlineData(Key.NumPad0, KeyModifiers.Control, "FitPage")]
    [InlineData(Key.S, KeyModifiers.None, null)]
    [InlineData(Key.S, KeyModifiers.Control, null)] // the window's
    public void The_defaults_do_what_they_always_did(Key key, KeyModifiers modifiers, string? id) => Assert.Equal(id, OnPage(key, modifiers));

    [Fact]
    public void A_selected_characters_keys_come_before_a_tools()
    {
        Assert.Equal("Freeform", OnPage(Key.F));
        Assert.Equal("FrontView", OnPage(Key.F, hasCharacter: true));
        Assert.Equal("SideView", OnPage(Key.S, hasCharacter: true));
        Assert.Equal("TurnedView", OnPage(Key.Q, hasCharacter: true));
        Assert.Equal("Panel", OnPage(Key.P, hasCharacter: true));
    }

    [Fact]
    public void No_two_defaults_share_keys()
    {
        foreach (var entry in _shortcuts.All)
        {
            Assert.All(entry.Defaults, g => Assert.Null(KeyboardShortcuts.ProblemWith(entry, g)));
            Assert.Empty(_shortcuts.Reset(entry));
        }
        Assert.Empty(_shortcuts.Custom);
    }

    [Fact]
    public void New_keys_replace_the_old_ones_and_are_taken_from_whatever_had_them()
    {
        var losers = _shortcuts.Assign(_shortcuts["Duplicate"], new KeyGesture(Key.G, KeyModifiers.Control));

        Assert.Equal(["Group"], losers.Select(l => l.Id));
        Assert.Equal("Duplicate", OnPage(Key.G, KeyModifiers.Control));
        Assert.Null(OnPage(Key.D, KeyModifiers.Control));
        Assert.Equal("", _shortcuts["Group"].Text);

        // One with other keys left keeps those.
        Assert.Equal(["Redo"], _shortcuts.Assign(_shortcuts["Pan"], new KeyGesture(Key.Y, KeyModifiers.Control)).Select(l => l.Id));
        Assert.Equal("Ctrl+Shift+Z", _shortcuts["Redo"].Text);

        // A default put back is taken back too.
        Assert.Equal(["Duplicate"], _shortcuts.Reset(_shortcuts["Group"]).Select(l => l.Id));
        Assert.Equal("Group", OnPage(Key.G, KeyModifiers.Control));
    }

    [Fact]
    public void A_character_and_a_tool_may_share_a_key()
    {
        Assert.Empty(_shortcuts.Assign(_shortcuts["FrontView"], new KeyGesture(Key.V)));
        Assert.Equal("Select", OnPage(Key.V));
        Assert.Equal("FrontView", OnPage(Key.V, hasCharacter: true));
    }

    [Theory]
    [InlineData("Select", Key.Delete, KeyModifiers.None, false)]
    [InlineData("Select", Key.Left, KeyModifiers.Control, false)]
    [InlineData("Select", Key.W, KeyModifiers.None, true)]
    [InlineData("Save", Key.W, KeyModifiers.None, false)]
    [InlineData("Save", Key.W, KeyModifiers.Shift, false)]
    [InlineData("Save", Key.C, KeyModifiers.Control, false)]
    [InlineData("Save", Key.A, KeyModifiers.Control | KeyModifiers.Alt, false)]
    [InlineData("Save", Key.W, KeyModifiers.Control, true)]
    [InlineData("Save", Key.F5, KeyModifiers.None, true)]
    public void Keys_with_a_job_of_their_own_or_needed_for_typing_are_refused(string id, Key key, KeyModifiers modifiers, bool allowed) =>
        Assert.Equal(allowed, KeyboardShortcuts.ProblemWith(_shortcuts[id], new KeyGesture(key, modifiers)) is null);

    [Fact]
    public void Only_changed_shortcuts_are_written_down_and_they_read_back()
    {
        _shortcuts.Assign(_shortcuts["ZoomIn"], new KeyGesture(Key.Add, KeyModifiers.Alt));
        _shortcuts.Assign(_shortcuts["Pan"], null);
        Assert.Equal(new Dictionary<string, string> { ["Pan"] = "", ["ZoomIn"] = "Alt+OemPlus" }, _shortcuts.Custom);

        var other = new KeyboardShortcuts();
        other.Load(_shortcuts.Custom);
        Assert.Equal("Alt++", other["ZoomIn"].Text);
        Assert.Null(other["Pan"].Gesture);

        // Hand-edited nonsense, and keys that can't be used, are the default instead.
        other.Load(new Dictionary<string, string> { ["Save"] = "W", ["Undo"] = "Ctrl+Nope", ["Redo"] = "Ctrl+U, F9", ["Later"] = "Ctrl+L" });
        Assert.Equal("Ctrl+S", other["Save"].Text);
        Assert.Equal("Ctrl+Z", other["Undo"].Text);
        Assert.Equal(["Ctrl+U", "F9"], other["Redo"].Gestures.Select(KeyboardShortcuts.TextOf));
        Assert.Equal("Ctrl+N", other["New"].Text);
    }
}
