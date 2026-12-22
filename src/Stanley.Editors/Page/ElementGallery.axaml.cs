using Avalonia;
using Avalonia.Controls;

namespace Stanley.Editors;

/// <summary>Tiles of <see cref="ElementChoice"/>s; see ElementGallery.axaml.</summary>
public partial class ElementGallery : UserControl
{
    public static readonly StyledProperty<IReadOnlyList<ElementChoice>?> ChoicesProperty =
        AvaloniaProperty.Register<ElementGallery, IReadOnlyList<ElementChoice>?>(nameof(Choices));

    public ElementGallery()
    {
        InitializeComponent();
    }

    public IReadOnlyList<ElementChoice>? Choices
    {
        get => GetValue(ChoicesProperty);
        set => SetValue(ChoicesProperty, value);
    }
}
