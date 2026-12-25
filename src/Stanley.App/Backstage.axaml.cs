using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Stanley.Editing;
using Stanley.Editors;
using Stanley.EditorFramework;
using static Stanley.Localization.Loc;

namespace Stanley.App;

public partial class Backstage : UserControl
{
    public Backstage()
    {
        InitializeComponent();
        InitializePacks();

        // Tunnelled: the keys being chosen for a shortcut go to it before the button with the focus takes its Space or Enter.
        AddHandler(KeyDownEvent, OnShortcutKeyDown, RoutingStrategies.Tunnel);

        // File > New: a tile per starting layout, like Word's template gallery - the
        // one-panel page first, as "Blank page".
        foreach (var preset in PanelLayoutPresets.All)
        {
            var isBlank = preset.ColumnsPerRow is [1];
            var tile = new Button
            {
                Classes = { "tile" },
                Content = new StackPanel
                {
                    Spacing = 8,
                    Children =
                    {
                        new LayoutPresetPreview { Preset = preset, Width = 76, Height = 108, HorizontalAlignment = HorizontalAlignment.Center },
                        new TextBlock { Text = isBlank ? T("Blank page") : T(preset.Name), HorizontalAlignment = HorizontalAlignment.Center, FontSize = 12 }
                    }
                }
            };
            ToolTip.SetTip(tile, isBlank ? T("A new comic with one panel filling the page") : T("A new comic laid out as {0}", T(preset.Name).ToLowerInvariant()));
            tile.Click += (_, _) => (DataContext as MainWindowViewModel)?.NewCommand.Execute(isBlank ? null : preset);
            NewTiles.Children.Add(tile);
        }

        // Comic strips and webcomics: a tile per template, its page drawn to shape with its panels.
        foreach (var template in ComicTemplates.All)
        {
            var size = template.ExportWidthPx is { } width
                ? $"{width} × {template.ExportHeightPx} px"
                : $"{template.Trim.Size.WidthMm:0} × {template.Trim.Size.HeightMm:0} mm";
            var tile = new Button
            {
                Name = "Template" + string.Concat(template.Name.Split(' ', '-').Select(word => char.ToUpperInvariant(word[0]) + word[1..])),
                Classes = { "tile" },
                Content = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        new LayoutPresetPreview { Preset = template.Layout, PageSize = template.Trim.Size, Grid = template.Grid, Width = 104, Height = 90 },
                        new TextBlock { Text = T(template.Name), HorizontalAlignment = HorizontalAlignment.Center, FontSize = 12 },
                        new TextBlock { Text = size, HorizontalAlignment = HorizontalAlignment.Center, FontSize = 11, Opacity = 0.7 }
                    }
                }
            };
            ToolTip.SetTip(tile, T(template.Description));
            tile.Click += (_, _) => (DataContext as MainWindowViewModel)?.NewFromTemplateCommand.Execute(template);
            (template.Kind == ComicTemplateKind.Strip ? StripTiles : WebcomicTiles).Children.Add(tile);
        }
    }

    // ---------------------------------------------------------------- File › My Assets: packs

    private const double DragThresholdPx = 6;

    private (MyAssetTile Tile, PointerPressedEventArgs Args, Point At)? _pressedAsset;
    private RadioButton? _dropTarget;

    private MyAssetsPageViewModel? MyAssets => (DataContext as MainWindowViewModel)?.MyAssetsPage;

    /// <summary>What a handler that failed (<see cref="Guarded"/>) says, in the File view's message line.</summary>
    private void TellProblem(string message) => (DataContext as MainWindowViewModel)?.ReportProblem(message);

    private void InitializePacks()
    {
        MyAssetsGrid.AddHandler(PointerPressedEvent, OnAssetPressed, RoutingStrategies.Tunnel);
        MyAssetsGrid.AddHandler(PointerMovedEvent, OnAssetMoved, RoutingStrategies.Tunnel);
        MyAssetsGrid.AddHandler(PointerReleasedEvent, (_, _) => _pressedAsset = null, RoutingStrategies.Tunnel);
        MyAssetsPackChips.AddHandler(DragDrop.DragOverEvent, OnPackDragOver);
        MyAssetsPackChips.AddHandler(DragDrop.DragLeaveEvent, (_, _) => ShowDropTarget(null));
        MyAssetsPackChips.AddHandler(DragDrop.DropEvent, OnPackDrop);
    }

    private void OnAssetPressed(object? sender, PointerPressedEventArgs e) =>
        _pressedAsset = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && e.Source is Visual pressed
            && pressed.FindAncestorOfType<TextBox>(includeSelf: true) is null && pressed.FindAncestorOfType<ToggleButton>(includeSelf: true) is { DataContext: MyAssetTile tile }
                ? (tile, e, e.GetPosition(this))
                : null;

    /// <summary>A tile dragged onto a pack goes in it - with everything else that's picked, if it is too.</summary>
    private void OnAssetMoved(object? sender, PointerEventArgs e) => Guarded.Run(() => OnAssetMovedAsync(e), N("drag that"), TellProblem);

    private async Task OnAssetMovedAsync(PointerEventArgs e)
    {
        if (_pressedAsset is not { } pressed || MyAssets is not { HasPacks: true } page)
            return;
        var moved = e.GetPosition(this) - pressed.At;
        if (Math.Abs(moved.X) < DragThresholdPx && Math.Abs(moved.Y) < DragThresholdPx)
            return;
        _pressedAsset = null;
        e.Pointer.Capture(null); // it's a drag now, not a click on the tile
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(AssetDrag.Format, AssetDrag.Write(page.MembersAt(pressed.Tile))));
        await DragDrop.DoDragDropAsync(pressed.Args, data, DragDropEffects.Link);
        ShowDropTarget(null);
    }

    private static RadioButton? PackChipAt(DragEventArgs e) =>
        e.DataTransfer.Contains(AssetDrag.Format) && (e.Source as Visual)?.FindAncestorOfType<RadioButton>(includeSelf: true) is { DataContext: MyAssetPack } chip ? chip : null;

    private void OnPackDragOver(object? sender, DragEventArgs e)
    {
        var chip = PackChipAt(e);
        ShowDropTarget(chip);
        e.DragEffects = chip is null ? DragDropEffects.None : DragDropEffects.Link;
        e.Handled = true;
    }

    private void OnPackDrop(object? sender, DragEventArgs e)
    {
        ShowDropTarget(null);
        if (PackChipAt(e)?.DataContext is not MyAssetPack pack)
            return;
        MyAssets?.PutIn(pack.Id, AssetDrag.Read(e.DataTransfer.TryGetValue(AssetDrag.Format)));
        e.Handled = true;
    }

    private void ShowDropTarget(RadioButton? chip)
    {
        if (ReferenceEquals(chip, _dropTarget))
            return;
        _dropTarget?.Classes.Remove("dropTarget");
        _dropTarget = chip;
        _dropTarget?.Classes.Add("dropTarget");
    }

    /// <summary>A tile's right-click menu: Add to pack lists the packs there are now.</summary>
    /// <summary>A tile's Share…: it, or - like dragging one - all that are picked if it's one of them.</summary>
    private void ShareAssetClick(object? sender, RoutedEventArgs e) => Guarded.Run(() => ShareAssetAsync(sender), N("share that"), TellProblem);

    private async Task ShareAssetAsync(object? sender)
    {
        if (sender is Control { DataContext: MyAssetTile tile } && MyAssets is { } page)
            await page.ShareAsync(page.MembersAt(tile));
    }

    private void AssetMenuOpened(object? sender, RoutedEventArgs e)
    {
        if (sender is not ContextMenu { DataContext: MyAssetTile tile } menu || MyAssets is not { } page
            || menu.Items.OfType<MenuItem>().FirstOrDefault(i => i.Name == "AddToPackItem") is not { } add)
            return;
        var members = page.MembersAt(tile);
        add.Header = members.Count > 1 ? T("Add {0} selected to pack", members.Count) : T("Add to pack");
        add.ItemsSource = PackMenus.PutIn(page.Packs.Select(p => p.Pack).ToList(), pack => MyAssetsPageViewModel.AreIn(pack, members), pack => page.Toggle(pack, members),
            T("New pack…"), () => page.StartNewPack(tile));
    }

    /// <summary>The same for everything picked, from the button above the grid.</summary>
    private void AddToPackClick(object? sender, RoutedEventArgs e)
    {
        if (MyAssets is not { } page)
            return;
        var members = page.SelectedMembers;
        PackMenus.Open(AddToPackButton, PackMenus.PutIn(page.Packs.Select(p => p.Pack).ToList(), pack => MyAssetsPageViewModel.AreIn(pack, members),
            pack => page.Toggle(pack, members), T("New pack…"), () => page.NewPackCommand.Execute(null)));
    }

    /// <summary>The new pack's name: Enter makes it, Esc leaves it.</summary>
    private void NewPackNameKeyDown(object? sender, KeyEventArgs e)
    {
        if (MyAssets is not { } page || e.Key is not (Key.Enter or Key.Escape))
            return;
        (e.Key == Key.Enter ? page.MakePackCommand : page.CancelNewPackCommand).Execute(null);
        e.Handled = true;
    }

    /// <summary>The open pack's name: Enter keeps the new one, Esc the old one.</summary>
    private void PackNameKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox box || MyAssets is not { } page || e.Key is not (Key.Enter or Key.Escape))
            return;
        if (e.Key == Key.Enter)
            page.OpenPackName = box.Text ?? "";
        else
        {
            box.Text = page.OpenPackName;
            page.IsEditingPackName = false;
        }
        e.Handled = true;
    }

    private ShortcutsOptions? Shortcuts => (DataContext as MainWindowViewModel)?.Shortcuts;

    /// <summary>File › Options › Keyboard shortcuts: while a row waits for its new keys, every key pressed is for it.</summary>
    private void OnShortcutKeyDown(object? sender, KeyEventArgs e)
    {
        if (Shortcuts is not { Recording: not null } shortcuts)
            return;
        shortcuts.Press(e.Key, e.KeyModifiers);
        e.Handled = true;
    }

    /// <summary>Clicking anywhere else stops waiting...</summary>
    private void ShortcutLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ShortcutRow { IsRecording: true } })
            Shortcuts?.StopRecording();
    }

    /// <summary>...and so does folding the list away.</summary>
    private void ShortcutsExpanderPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Expander.IsExpandedProperty && e.NewValue is false)
            Shortcuts?.StopRecording();
    }

    /// <summary>File › My Assets › Rename: the name box takes the focus with its text selected as it appears...</summary>
    private void AssetNamePropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty && e.OldValue is false && sender is TextBox { IsVisible: true } box)
        {
            box.Focus();
            box.SelectAll();
        }
    }

    /// <summary>...and Enter keeps the new name, Esc the old one.</summary>
    private void AssetNameKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: MyAssetTile tile } box)
            return;
        if (e.Key == Key.Enter)
        {
            tile.Name = box.Text ?? "";
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            box.Text = tile.Name;
            tile.IsEditingName = false;
            e.Handled = true;
        }
    }
}
