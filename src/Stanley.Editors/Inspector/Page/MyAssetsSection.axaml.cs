using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Stanley.Editors;

/// <summary>A selected group and My Assets: keep it, save it there, or take the newer one; see MyAssetsSection.axaml.</summary>
public partial class MyAssetsSection : UserControl
{
    public MyAssetsSection()
    {
        InitializeComponent();
    }

    /// <summary>Which pack to keep the selection in, out of the ones there are now.</summary>
    private void KeepAllClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PageEditorViewModel { Packs: { } packs } vm)
            PackMenus.Open(KeepAllButton, PackMenus.KeepAs(packs, into => packs.KeepSelection(vm, into)));
    }
}
