using System.ComponentModel;
using Avalonia.Controls;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>What any selection can do: cut, copy, paste, duplicate, group, ungroup, delete. See ArrangeSection.axaml.</summary>
public partial class ArrangeSection : UserControl
{
    private PageEditorViewModel? _subscribed;

    public ArrangeSection()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_subscribed != null)
            _subscribed.PropertyChanged -= OnViewModelPropertyChanged;
        _subscribed = DataContext as PageEditorViewModel;
        if (_subscribed != null)
            _subscribed.PropertyChanged += OnViewModelPropertyChanged;
        UpdateDeleteTip();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is { } name && (name.EndsWith("Context", StringComparison.Ordinal) || name == nameof(PageEditorViewModel.HasMultiSelection)))
            UpdateDeleteTip();
    }

    private void UpdateDeleteTip() => ToolTip.SetTip(DeleteButton, _subscribed is { } vm ? DeleteTip(vm) : null);

    /// <summary>
    /// What Delete says it does - each ribbon tab's own words for its Delete, since the
    /// inspector has the one button for all of them. A character is only taken off the panel,
    /// which is worth saying: it stays in the Characters pane.
    /// </summary>
    public static string DeleteTip(PageEditorViewModel vm) =>
        vm.HasMultiSelection ? T("Delete what's selected")
        : vm.IsCharacterContext ? T("Remove from this panel (the character itself stays in the Characters pane)")
        : vm.IsBubbleContext ? T("Delete this bubble")
        : vm.IsTextContext ? T("Delete this text")
        : vm.IsPictureContext ? T("Delete this picture")
        : vm.IsGeneratedContext ? T("Delete this {0}", vm.GeneratorName.ToLowerInvariant())
        : vm.IsSpeedLinesContext ? T("Delete these speed lines")
        : vm.IsShapeContext ? T("Delete this shape")
        : vm.IsFaceContext ? T("Delete this face")
        : vm.IsLimbContext ? T("Delete this {0}", LayerLabels.ElementName(vm.SelectedElement!).ToLowerInvariant())
        : vm.IsPanelContext ? T("Delete this panel and its bubbles")
        : T("Delete what's selected");
}
