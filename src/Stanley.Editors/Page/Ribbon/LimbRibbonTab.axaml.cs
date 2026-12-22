using Avalonia.Controls;

namespace Stanley.Editors;

/// <summary>The page ribbon's contextual Limb tab, for an arm or a leg of no character; see LimbRibbonTab.axaml. Everything goes through <see cref="PageEditorViewModel"/> commands.</summary>
public partial class LimbRibbonTab : UserControl
{
    public LimbRibbonTab()
    {
        InitializeComponent();
    }
}
