using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Stanley.Editors;

/// <summary>
/// The canvas layout's tools for a page, in the top bar (docs/ui-shell.md §6); see PageToolbar.axaml.
/// The code here does two things the bindings can't: shows the shape tool and the
/// drawing tool in hand (or used last) as the Shapes and Draw buttons, and closes Insert ▾ behind a pick.
/// </summary>
public partial class PageToolbar : UserControl
{
    private PageEditorViewModel? _subscribed;
    private PageEditorTool _shapeTool = PageEditorTool.Rectangle;
    private PageEditorTool _drawTool = PageEditorTool.Draw;

    public PageToolbar()
    {
        InitializeComponent();

        // Insert ▾ closes behind a pick, like the ribbon's title page and My Assets galleries.
        // Posted: a button runs its command after its Click event, and a closed flyout's buttons
        // have lost the DataContext their commands are bound through. Background stays open,
        // as on the ribbon, so a few can be tried in turn - all but Picture…, which asks for a file.
        void CloseInsert() => Dispatcher.UIThread.Post(() => InsertButton.Flyout?.Hide());
        TitlePageGallery.AddHandler(Button.ClickEvent, (_, _) => CloseInsert());
        RemoveTitlePageButton.Click += (_, _) => CloseInsert();
        CharacterGallery.AddHandler(Button.ClickEvent, (_, _) => CloseInsert());
        NewCharacterButton.Click += (_, _) => CloseInsert();
        FacesAndLimbs.AddHandler(Button.ClickEvent, (_, _) => CloseInsert());
        MyAssetsGroupGallery.AddHandler(Button.ClickEvent, (_, _) => CloseInsert());
        InsertPacks.AddHandler(Button.ClickEvent, (_, _) => CloseInsert());
        InsertSceneryGallery.AddHandler(Button.ClickEvent, (_, _) => CloseInsert());
        InsertBackgroundPicker.AddHandler(Button.ClickEvent, (_, e) =>
        {
            if (e.Source is Control { Name: "BackgroundPicture" })
                CloseInsert();
        });

        // A page whose chip is hidden (no Characters pane, say) can't stay the one showing.
        ((PopupFlyoutBase)InsertButton.Flyout!).Opening += (_, _) =>
        {
            ShowAnInsertPage();
            _subscribed?.Packs?.Refresh();
        };
    }

    /// <summary>Insert ▾'s flyout, for headless UI tests.</summary>
    public FlyoutBase InsertFlyout => InsertButton.Flyout!;

    /// <summary>The shape tool the shapes button picks: the one in hand, or the one used last (Rectangle to begin with).</summary>
    public PageEditorTool ShapeTool => _shapeTool;

    /// <summary>The drawing tool the Draw button picks: the one in hand, or the one used last (freehand to begin with).</summary>
    public PageEditorTool DrawTool => _drawTool;

    // Listens only while showing: a new toolbar is made each time a page comes back after a
    // character, and the page's view model mustn't keep the old ones alive.
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Follow(this.IsAttachedToVisualTree() ? DataContext as PageEditorViewModel : null);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Follow(DataContext as PageEditorViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Follow(null);
    }

    private void Follow(PageEditorViewModel? viewModel)
    {
        if (ReferenceEquals(viewModel, _subscribed))
            return;
        if (_subscribed != null)
            _subscribed.PropertyChanged -= OnViewModelPropertyChanged;
        _subscribed = viewModel;
        if (_subscribed != null)
            _subscribed.PropertyChanged += OnViewModelPropertyChanged;
        FollowShapeTool();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PageEditorViewModel.Tool))
            FollowShapeTool();
    }

    /// <summary>Shows the buttons of the shape and drawing tools in hand - or, with another tool in hand, keeps the last ones used.</summary>
    private void FollowShapeTool()
    {
        switch (_subscribed?.Tool)
        {
            case PageEditorTool.Draw or PageEditorTool.Freeform:
                _drawTool = _subscribed.Tool;
                break;
            case PageEditorTool.Rectangle or PageEditorTool.Ellipse or PageEditorTool.Line or PageEditorTool.Solid:
                _shapeTool = _subscribed.Tool;
                break;
        }
        RectangleToolButton.IsVisible = _shapeTool == PageEditorTool.Rectangle;
        EllipseToolButton.IsVisible = _shapeTool == PageEditorTool.Ellipse;
        LineToolButton.IsVisible = _shapeTool == PageEditorTool.Line;
        SolidToolButton.IsVisible = _shapeTool == PageEditorTool.Solid;
        DrawToolButton.IsVisible = _drawTool == PageEditorTool.Draw;
        FreeformToolButton.IsVisible = _drawTool == PageEditorTool.Freeform;
    }

    // Read off the view model, not the chips' IsVisible: a closed flyout's bindings may not have caught up yet.
    private void ShowAnInsertPage()
    {
        if (_subscribed is not { } vm)
            return;
        (RadioButton Page, bool Offered)[] pages =
        [
            (InsertCharactersPage, vm.HasCharacterCatalog), (InsertFacesPage, true), (InsertBackgroundPage, true), (InsertSceneryPage, true),
            (InsertTitlePagePage, vm.HasTitlePageHost), (InsertMyAssetsPage, vm.HasMyAssets)
        ];
        if (!pages.Any(p => p.Offered && p.Page.IsChecked == true))
            pages.First(p => p.Offered).Page.IsChecked = true;
    }
}
