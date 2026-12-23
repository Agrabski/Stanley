using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls.Shapes;
using Stanley.ProjectModel.Objects;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>Every panel background (paper, colours, gradients) as a named tile, running <see cref="Command"/> with its <see cref="BackgroundChoice"/> - plus "Picture…", running <see cref="PictureCommand"/>, and the ones <see cref="Kept"/> in My Assets, if any.</summary>
public sealed class BackgroundPicker : UserControl
{
    public static readonly StyledProperty<ICommand?> CommandProperty =
        AvaloniaProperty.Register<BackgroundPicker, ICommand?>(nameof(Command));

    /// <summary>Asks for a picture file to fill the panel with; the "Picture…" button shows only with one.</summary>
    public static readonly StyledProperty<ICommand?> PictureCommandProperty =
        AvaloniaProperty.Register<BackgroundPicker, ICommand?>(nameof(PictureCommand));

    /// <summary>The backgrounds in My Assets (docs/asset-packs.md §10.5); with none, there's no such part.</summary>
    public static readonly StyledProperty<IReadOnlyList<BackgroundAsset>?> KeptProperty =
        AvaloniaProperty.Register<BackgroundPicker, IReadOnlyList<BackgroundAsset>?>(nameof(Kept));

    /// <summary>Fills the panel with one of <see cref="Kept"/>.</summary>
    public static readonly StyledProperty<ICommand?> KeptCommandProperty =
        AvaloniaProperty.Register<BackgroundPicker, ICommand?>(nameof(KeptCommand));

    /// <summary>Keeps the panel's own background; its button shows only while <see cref="CanKeep"/>.</summary>
    public static readonly StyledProperty<ICommand?> KeepCommandProperty =
        AvaloniaProperty.Register<BackgroundPicker, ICommand?>(nameof(KeepCommand));

    public static readonly StyledProperty<bool> CanKeepProperty =
        AvaloniaProperty.Register<BackgroundPicker, bool>(nameof(CanKeep));

    private readonly List<Button> _buttons = [];
    private readonly Button _picture;
    private readonly WrapPanel _kept = new() { Name = "KeptBackgrounds", Width = 7 * 50 };
    private readonly StackPanel _myAssets;
    private readonly Button _keep;

    public BackgroundPicker()
    {
        var grid = new WrapPanel { Width = 7 * 50 };
        foreach (var choice in DrawingPalette.Backgrounds)
        {
            var button = Tile(T(choice.Name), new Border { Background = choice.Preview }, choice);
            button.Name = "Background" + choice.Name.Replace(" ", "", StringComparison.Ordinal);
            ToolTip.SetTip(button, choice.Background is null ? T("No background - the white paper") : T(choice.Name));
            _buttons.Add(button);
            grid.Children.Add(button);
        }
        _picture = new Button { Name = "BackgroundPicture", Classes = { "small" }, Content = T("Picture…"), HorizontalAlignment = HorizontalAlignment.Stretch, IsVisible = false };
        ToolTip.SetTip(_picture, T("Fill the panel with a picture from a file (PNG, JPEG, SVG...) - it's scaled to cover the panel"));
        _myAssets = new StackPanel { Spacing = 2, IsVisible = false, Children = { new TextBlock { Text = T("My Assets"), FontSize = 11, Opacity = 0.7 }, _kept } };
        _keep = new Button { Name = "KeepBackgroundButton", Classes = { "small" }, Content = T("Keep in My Assets"), HorizontalAlignment = HorizontalAlignment.Stretch, IsVisible = false };
        ToolTip.SetTip(_keep, T("Keep this panel's background in My Assets - then any comic can use it"));
        Content = new StackPanel { Spacing = 4, Children = { grid, _picture, _myAssets, _keep } };
    }

    private static Button Tile(string name, Border preview, object parameter)
    {
        preview.BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, 0, 0, 0));
        preview.BorderThickness = new Thickness(1);
        preview.CornerRadius = new CornerRadius(2);
        return new Button
        {
            Classes = { "small" },
            Width = 48,
            Height = 50,
            Padding = new Thickness(2),
            Margin = new Thickness(1),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            CommandParameter = parameter,
            Content = new DockPanel
            {
                Children =
                {
                    new TextBlock { Text = name, FontSize = 9, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, [DockPanel.DockProperty] = Avalonia.Controls.Dock.Bottom },
                    preview
                }
            }
        };
    }

    private void ShowKept()
    {
        _kept.Children.Clear();
        foreach (var kept in Kept ?? [])
        {
            var button = Tile(kept.Name, new Border { Child = new BackgroundSwatch { Asset = kept } }, kept);
            button.Command = KeptCommand;
            ToolTip.SetTip(button, T("{0} - from My Assets", kept.Name));
            _kept.Children.Add(button);
        }
        _myAssets.IsVisible = _kept.Children.Count > 0;
    }

    public IReadOnlyList<BackgroundAsset>? Kept
    {
        get => GetValue(KeptProperty);
        set => SetValue(KeptProperty, value);
    }

    public ICommand? KeptCommand
    {
        get => GetValue(KeptCommandProperty);
        set => SetValue(KeptCommandProperty, value);
    }

    public ICommand? KeepCommand
    {
        get => GetValue(KeepCommandProperty);
        set => SetValue(KeepCommandProperty, value);
    }

    public bool CanKeep
    {
        get => GetValue(CanKeepProperty);
        set => SetValue(CanKeepProperty, value);
    }

    public ICommand? Command
    {
        get => GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public ICommand? PictureCommand
    {
        get => GetValue(PictureCommandProperty);
        set => SetValue(PictureCommandProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == CommandProperty)
        {
            foreach (var button in _buttons)
                button.Command = Command;
        }
        else if (change.Property == PictureCommandProperty)
        {
            _picture.Command = PictureCommand;
            _picture.IsVisible = PictureCommand != null;
        }
        else if (change.Property == KeptProperty || change.Property == KeptCommandProperty)
        {
            ShowKept();
        }
        else if (change.Property == KeepCommandProperty)
        {
            _keep.Command = KeepCommand;
        }
        else if (change.Property == CanKeepProperty)
        {
            _keep.IsVisible = CanKeep;
        }
    }
}
