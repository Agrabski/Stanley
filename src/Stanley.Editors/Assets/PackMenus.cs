using Avalonia.Controls;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Objects;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>The pack entries of right-click menus (docs/asset-packs.md §6.1), the same wherever something kept can be right-clicked.</summary>
public static class PackMenus
{
    /// <summary>Every pack, ticked if what was right-clicked is in it - a click puts it in or takes it out - then a new one.</summary>
    public static List<Control> PutIn(IReadOnlyList<AssetPack> packs, Func<AssetPack, bool> isIn, Action<AssetPack> toggle, string newPack, Action makeNew)
    {
        var items = packs.Select(Control (pack) =>
        {
            var item = Item(pack.Name, () => toggle(pack));
            item.ToggleType = MenuItemToggleType.CheckBox;
            item.IsChecked = isIn(pack);
            return item;
        }).ToList();
        if (items.Count > 0)
            items.Add(new Separator());
        items.Add(Item(newPack, makeNew));
        return items;
    }

    /// <summary>Add to pack ▸ for something this comic has in My Assets; nothing for something not kept, or while there are no packs at all.</summary>
    internal static IEnumerable<Control> AddToPack(ComicPacks? packs, AssetPackMember member, string name)
    {
        if (packs is not { All: { Count: > 0 } all } || !packs.Has(member))
            return [];
        return
        [
            new MenuItem
            {
                Header = T("Add to pack"),
                ItemsSource = PutIn(all, pack => pack.Members.Contains(member), pack => packs.Toggle(pack.Id, member, name), T("New pack"), () => packs.PutInNewPack(member, name))
            }
        ];
    }

    /// <summary>Where several things kept in one go are put: a pack named after the comic, or one there is.</summary>
    internal static List<Control> KeepAs(ComicPacks packs, Action<AssetPackId?> keep)
    {
        // Named only when it's the comic's name: "a new pack, New pack" says nothing.
        List<Control> items = [Item(packs.ComicName is null ? T("As a new pack") : T("As a new pack, {0}", packs.NewPackName), () => keep(null))];
        if (packs.All is { Count: > 0 } all)
        {
            items.Add(new Separator());
            items.AddRange(all.Select(pack => Item(T("In {0}", pack.Name), () => keep(pack.Id))));
        }
        return items;
    }

    /// <summary>Opens a menu under <paramref name="button"/>. A new one each time: a menu flyout keeps showing the items it first opened with, and packs come and go.</summary>
    public static void Open(Control button, IReadOnlyList<Control> items) =>
        new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft, ItemsSource = items }.ShowAt(button);

    private static MenuItem Item(string header, Action action)
    {
        // A pack's name may have an underscore in it, which a menu would take for an access key.
        var item = new MenuItem { Header = header.Replace("_", "__") };
        item.Click += (_, _) => action();
        return item;
    }
}
