using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Stanley.EditorFramework;
using Stanley.Editing;
using Stanley.ProjectModel.Ids;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>
/// Everything in the open comic that My Assets has a newer version of (docs/asset-packs.md
/// §6.4): the count beside the comic's name, and the list at the top of File › My Assets. A
/// group used in several places of the open issue is one entry. Follows every edit and every
/// change to My Assets; it never changes anything itself.
/// </summary>
public sealed class MyAssetsUpdates : ObservableObject, IDisposable
{
    private readonly EditorSession _session;
    private readonly MyAssetsLibrary _library;

    public MyAssetsUpdates(EditorSession session, MyAssetsLibrary library)
    {
        (_session, _library) = (session, library);
        // After the session's own listeners, which are subscribed already: they work out what's outdated.
        _library.Changed += Refresh;
        _session.Characters.UpdatesChanged += Refresh;
        _session.Workspace.History.PropertyChanged += OnHistoryChanged;
        Refresh();
    }

    public void Dispose()
    {
        _library.Changed -= Refresh;
        _session.Characters.UpdatesChanged -= Refresh;
        _session.Workspace.History.PropertyChanged -= OnHistoryChanged;
    }

    public IReadOnlyList<AssetUpdate> Items { get; private set; } = [];

    public bool HasItems => Items.Count > 0;

    public string Text => Tn(Items.Count, "{0} updated in My Assets", "{0} updated in My Assets");

    private void OnHistoryChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EditorHistory.CanUndo)) // every edit, undo and redo passes through here
            Refresh();
    }

    private void Refresh()
    {
        var characters = _session.Characters.Items.Select(i => i.Update).OfType<AssetUpdate>();
        var groups = _session.Navigator.AllPages
            .SelectMany(page => page.Editor.OutdatedGroups().Select(found => (page.Editor, found.Group, found.There, found.State)))
            .GroupBy(found => found.There.Group.Id)
            .Select(places => Update(places.Key, places.ToList()));
        var items = characters.Concat(groups).ToList();
        if (items.Count == 0 && Items.Count == 0)
            return;
        Items = items;
        OnPropertyChanged(nameof(Items));
        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(Text));
    }

    private AssetUpdate Update(ObjectGroupId id, List<(PageEditorViewModel Page, ProjectModel.Issues.GroupElement Group, KeptGroup There, KeptState State)> places)
    {
        // Shown as it is where it was changed here too, if anywhere: that's what updating would lose.
        var shown = places.FirstOrDefault(p => p.State == KeptState.ChangedInBoth) is { Group: not null } changed ? changed : places[0];
        var outdated = places.Select(p => p.Group.Id).ToHashSet();

        void OnEveryPage(string description, Action<PageEditorViewModel> edit)
        {
            using (_session.Workspace.History.Group(description, places[0].Page))
                foreach (var page in places.Select(p => p.Page).Distinct())
                    edit(page);
        }

        return AssetUpdate.Of(ObjectGroupLibrary.FromElement(shown.Group, id, shown.There.Group.Name, _session.Pictures.Files), shown.There.Group, shown.State, places.Count,
            () => OnEveryPage($"Update \"{shown.There.Group.Name}\" from My Assets", page => page.UpdateGroups(id, g => outdated.Contains(g.Id))),
            () => OnEveryPage($"Keep \"{shown.There.Group.Name}\" as is", page => page.KeepGroupsAsIs(id, g => outdated.Contains(g.Id))),
            save: null); // which of them? the group itself offers that, on its page
    }
}
