using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Input;
using Avalonia.Threading;

namespace Stanley.Editors;

// What the page tells a screen reader, and choosing what's selected from the keyboard
// (docs/accessibility.md §3, §4). The page is one drawn control, so it speaks for everything
// on it: its name is the page and the selection in words, and changes as the selection does.
public sealed partial class PageCanvasControl
{
    private bool _speechPending;
    private string? _spoken;

    /// <summary>What a screen reader is told the page shows now: the page and what's selected on it.</summary>
    public string Spoken => _viewModel is { } vm ? SelectionSpeech.Describe(vm) + SelectionSpeech.Status(vm) : "Page";

    protected override AutomationPeer OnCreateAutomationPeer() => new PageCanvasAutomationPeer(this);

    /// <summary>
    /// Says what's selected again, once, after whatever is changing has finished: one selection
    /// is several property changes. The name changing is what a screen reader hears - the page
    /// is a polite live region, and has the keyboard besides.
    /// </summary>
    private void Speak(string? changed)
    {
        if (changed is not (null or nameof(PageEditorViewModel.SelectedPanelId) or nameof(PageEditorViewModel.SelectedBubbleIndex)
            or nameof(PageEditorViewModel.SelectedCharacterIndex) or nameof(PageEditorViewModel.SelectedElementIndex)
            or nameof(PageEditorViewModel.SelectionCount) or nameof(PageEditorViewModel.Committed) or nameof(PageEditorViewModel.TabName)
            or nameof(PageEditorViewModel.Hint) or nameof(PageEditorViewModel.LastError)))
            return;
        if (_speechPending)
            return;
        _speechPending = true;
        Dispatcher.UIThread.Post(() =>
        {
            _speechPending = false;
            var spoken = Spoken;
            if (spoken == _spoken)
                return;
            var before = _spoken;
            _spoken = spoken;
            // Only if something is listening: a peer exists once a screen reader has asked for one.
            ControlAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, before, spoken);
        }, DispatcherPriority.Background);
    }

    /// <summary>Tab and Shift+Tab go round the things on the page. True if the key was that.</summary>
    private bool OnSelectionKey(PageEditorViewModel vm, KeyEventArgs e)
    {
        if (e.Key != Key.Tab || (e.KeyModifiers & ~KeyModifiers.Shift) != KeyModifiers.None
            || _drag != DragKind.None || _freeform.Count > 0 || vm.IsEditingPoints)
            return false;
        if (!vm.SelectNext(forward: !e.KeyModifiers.HasFlag(KeyModifiers.Shift)))
            return false; // an empty page: Tab leaves it, as it would any control
        e.Handled = true;
        return true;
    }

    /// <summary>The page to a screen reader: a pane named after what's selected, which can also be read as its value.</summary>
    private sealed class PageCanvasAutomationPeer(PageCanvasControl owner) : ControlAutomationPeer(owner), IValueProvider
    {
        public bool IsReadOnly => true;

        public string? Value => owner.Spoken;

        public void SetValue(string? value) => throw new InvalidOperationException("The page can't be typed into this way.");

        protected override string GetNameCore() => owner.Spoken;

        protected override string GetHelpTextCore() =>
            "Tab and Shift+Tab go round the things on the page. The arrows move what's selected, Enter edits its words, Delete removes it, Escape lets go. F6 goes to the tools.";

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

        protected override string GetClassNameCore() => "PageCanvas";

        protected override AutomationLiveSetting GetLiveSettingCore() => AutomationLiveSetting.Polite;

        protected override bool IsContentElementCore() => true;

        protected override bool IsControlElementCore() => true;
    }
}
