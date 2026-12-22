using System.Collections.Specialized;
using System.ComponentModel;
using Stanley.EditorFramework;

namespace Stanley.Editors;

/// <summary>Everything one open comic is edited through: the workspace (history + panes), the page navigator, the Characters pane, the comic's pictures and its copies of kept object groups.</summary>
public sealed record EditorSession(EditorWorkspace Workspace, PageNavigatorViewModel Navigator, CharacterLibraryViewModel Characters, PictureLibrary Pictures,
    ObjectGroupLibrary ObjectGroups);

public static class PageEditorHost
{
    /// <summary>
    /// A fresh editing session for <paramref name="project"/>: one undo history (clean,
    /// i.e. "saved") shared by every page and character, the Pages and Characters panes
    /// docked on the left, and the first page's editor in the editor area. Picking a page
    /// swaps the page tab; opening a character adds its own tab alongside it (and alongside
    /// any other character already open) instead of replacing anything. The ribbon follows
    /// whichever tab is active, never the side panes. With <paramref name="myAssets"/>, the
    /// Characters pane and every page can keep things in My Assets and take them from there.
    /// The Layers pane is docked on the right, showing or hidden as <paramref name="layersPane"/>
    /// says (showing, in memory only, if none is given) and following it as it changes -
    /// or, with <paramref name="arrangement"/> <see cref="SidePaneArrangement.Stacked"/> (the
    /// canvas layout), under the Pages and Characters panes, leaving the right for the inspector.
    /// </summary>
    public static EditorSession CreateWorkspace(ComicProject project, MyAssetsLibrary? myAssets = null, LayersPaneMemory? layersPane = null,
        SidePaneArrangement arrangement = SidePaneArrangement.Beside)
    {
        layersPane ??= new LayersPaneMemory();
        var history = new EditorHistory();
        var characters = new CharacterLibraryViewModel(history, project.Characters)
        {
            MyAssets = myAssets,
            UsesInspector = arrangement == SidePaneArrangement.Stacked
        };
        var pictures = new PictureLibrary(project.Pictures);
        var objectGroups = new ObjectGroupLibrary(project.ObjectGroups);
        var navigator = new PageNavigatorViewModel(history, project.Pages, project.PageNumbering, characters, project.IssueLooks, pictures,
            project.Grid, project.NewPageLayout, project.TitlePage)
        {
            Fields = project.Fields,
            MyAssets = myAssets,
            ObjectGroups = objectGroups,
            LayersHost = layersPane,
            // Stacked side panes are the canvas layout's, whose page properties are in the inspector, not on ribbon tabs.
            UsesInspector = arrangement == SidePaneArrangement.Stacked
        };
        if (myAssets != null)
            navigator.Packs = characters.Packs = new ComicPacks(myAssets, history, navigator, characters);
        var layers = new LayersViewModel();
        var workspace = new EditorWorkspace(history, [navigator.CurrentPage.Editor], [navigator, characters], [layers], layersPane.LayersPaneVisible, arrangement);
        layersPane.LayersPaneVisibleChanged += () => workspace.SetRightToolsVisible(layersPane.LayersPaneVisible);

        IEditorPane shownPage = navigator.CurrentPage.Editor;
        layers.Editor = navigator.CurrentPage.Editor;
        navigator.CurrentPageChanged += page =>
        {
            characters.Deselect();
            workspace.Replace(shownPage, page.Editor);
            shownPage = page.Editor;
            layers.Editor = page.Editor;
        };
        characters.CharacterShown += item => workspace.Show(item.Editor);
        characters.PageRequested += closed => workspace.Replace(closed?.Editor, navigator.CurrentPage.Editor);
        characters.CharacterDeleted += item => workspace.Close(item.Editor);
        characters.PlaceRequested += id =>
        {
            navigator.Reveal(navigator.CurrentPage);
            var page = navigator.CurrentPage.Editor;
            page.InsertCharacter(id);
            page.FocusPage(); // the keyboard too: Delete, arrows, F/S on the new character
        };

        // "In 3 panels" and whether Delete is allowed follow every page edit - the comic's title page's too, even while this issue shows its own.
        characters.UsageCounter = id => navigator.AllPages.Sum(p => p.Editor.CountPanelsShowing(id));
        characters.LookUsageCounter = (id, look) =>
            navigator.AllPages.Sum(p => p.Editor.Working.Panels.Values.Count(panel => panel.CharacterInstances.Any(i => i.CharacterId == id && i.RevisionOverride == look)))
            + (navigator.IssueLooks.TryGetValue(id, out var issueLook) && issueLook == look ? 1 : 0);
        characters.Uses = id =>
        {
            var elsewhere = project.UsesInOtherIssues(id);
            var looks = elsewhere.Looks.ToHashSet();
            if (navigator.IssueLooks.TryGetValue(id, out var look))
                looks.Add(look);
            return elsewhere with
            {
                Looks = looks,
                Instances = [.. elsewhere.Instances, .. navigator.AllPages.SelectMany(p => p.Editor.Committed.Panels.Values.SelectMany(panel => panel.CharacterInstances))]
            };
        };
        void OnPageChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(PageEditorViewModel.Committed))
                characters.RefreshUsage();
        }
        foreach (var page in navigator.Pages)
            page.Editor.PropertyChanged += OnPageChanged;
        navigator.Pages.CollectionChanged += (_, e) =>
        {
            foreach (var added in e.NewItems?.OfType<PageItem>() ?? [])
            {
                added.Editor.PropertyChanged -= OnPageChanged;
                added.Editor.PropertyChanged += OnPageChanged;
            }
            characters.RefreshUsage();
        };

        return new EditorSession(workspace, navigator, characters, pictures, objectGroups);
    }
}
