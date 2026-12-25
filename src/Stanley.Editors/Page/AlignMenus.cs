using Avalonia.Controls;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>The right-click menu's Align ▸ (docs/align-and-guides.md): the Arrange row's eight buttons as menu items, each with its shortcut and off when it would do nothing.</summary>
internal static class AlignMenus
{
    /// <summary>Align ▸ for what's selected on <paramref name="vm"/>'s page; null when nothing in it could do anything.</summary>
    public static MenuItem? For(PageEditorViewModel vm)
    {
        var items = new List<Control>
        {
            Item(T("Left"), "AlignLeft", vm),
            Item(Tc("align", "Centre"), "AlignCentre", vm),
            Item(T("Right"), "AlignRight", vm),
            new Separator(),
            Item(Tc("align", "Top"), "AlignTop", vm),
            Item(T("Middle"), "AlignMiddle", vm),
            Item(Tc("align", "Bottom"), "AlignBottom", vm)
        };
        if (vm.CanDistribute)
        {
            items.Add(new Separator());
            items.Add(Item(T("Distribute horizontally"), "DistributeHorizontally", vm));
            items.Add(Item(T("Distribute vertically"), "DistributeVertically", vm));
        }
        return items.OfType<MenuItem>().Any(item => item.IsEnabled) ? new MenuItem { Header = T("Align"), ItemsSource = items } : null;
    }

    private static MenuItem Item(string header, string shortcut, PageEditorViewModel vm)
    {
        var command = vm.ArrangeCommandFor(shortcut)!;
        var item = new MenuItem { Header = header, IsEnabled = command.CanExecute(null) };
        Shortcut.SetFor(item, shortcut);
        item.Click += (_, _) => command.Execute(null);
        return item;
    }
}
