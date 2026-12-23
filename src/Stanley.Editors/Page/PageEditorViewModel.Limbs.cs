using CommunityToolkit.Mvvm.Input;
using Stanley.Editing;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.Rendering;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>Where one limb of a character is drawn, next to its own body.</summary>
public enum LimbLayer
{
    Behind,

    /// <summary>Drawn as part of the body, as every limb is until it's told otherwise.</summary>
    WithBody,

    InFront
}

/// <summary>One arm, leg or head of the selected character in the "In front, behind" rows: what to call it, where it is, and the three places it can go.</summary>
public sealed record LimbRow(BodyPart Part, string Label, LimbLayer Layer, IRelayCommand PutBehind, IRelayCommand PutBack, IRelayCommand PutInFront)
{
    public bool IsBehind => Layer == LimbLayer.Behind;

    public bool IsWithBody => Layer == LimbLayer.WithBody;

    public bool IsInFront => Layer == LimbLayer.InFront;

    /// <summary>"near arm", inside a sentence.</summary>
    public string Noun => char.ToLowerInvariant(Label[0]) + Label[1..];

    public string BehindTip => T("The {0} goes behind the body and anything it touches - the far side of a box, someone's back", Noun);

    public string BackTip => T("The {0} is drawn with the rest of the body", Noun);

    public string InFrontTip => T("The {0} goes in front of the body and anything it touches - a box it's holding, someone it's hugging", Noun);
}

/// <summary>Something on the page a limb lies over or under, as a menu names it: a thing, or a character with whatever limbs of its own are in the way.</summary>
/// <param name="IsInFront">Whether the limb is in front of all of it now.</param>
/// <param name="IsBehind">Whether the limb is behind all of it now.</param>
public sealed record LimbNeighbour(string Name, IReadOnlyList<StackItem> Items, bool IsInFront, bool IsBehind);

/// <summary>
/// Putting one limb of a character in front of or behind things, while the rest of it stays where
/// it is (docs/limb-layers.md): one hand over a box and the other under it, arms round someone.
/// The inspector's and Character tab's rows, and the right-click menu's one-click choices.
/// </summary>
public sealed partial class PageEditorViewModel
{
    private object? _limbRowsKey;

    /// <summary>The selected character's arms - and its legs and head with <see cref="ShowAllLimbs"/>, or once they've been put somewhere - each with where it's drawn.</summary>
    public IReadOnlyList<LimbRow> LimbRows { get; private set; } = [];

    public bool HasLimbRows => LimbRows.Count > 0 || HasMoreLimbs;

    /// <summary>Whether there are legs or a head to show or hide.</summary>
    public bool HasMoreLimbs { get; private set; }

    /// <summary>Lists the legs and the head as well; arms are what's nearly always wanted.</summary>
    public bool ShowAllLimbs
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                RefreshLimbRows();
        }
    }

    /// <summary>Works the rows out again, if anything they show has changed.</summary>
    private void RefreshLimbRows()
    {
        object? key = null;
        CharacterInstance? instance = null;
        CharacterDefinition? character = null;
        IReadOnlyList<BodyPart?>? division = null;
        if (HasSelectedCharacter && SelectedPanel is { } panel && SelectedCharacter is { } selected && CharacterSnapshot.TryGetValue(selected.CharacterId, out character))
        {
            instance = selected;
            division = PanelStack.Division(PanelStack.Order(panel), _selectedCharacterIndex);
            key = (_selectedPanelId, _selectedCharacterIndex, character, instance.Pose.ViewAngle, instance.Placement.Mirrored, ShowAllLimbs,
                string.Join(",", division?.Select(part => part?.ToString() ?? "body") ?? []));
        }
        if (Equals(key, _limbRowsKey))
            return;
        _limbRowsKey = key;

        if (instance is null || character is null)
        {
            (LimbRows, HasMoreLimbs) = ([], false);
        }
        else
        {
            var available = CharacterRig.Build(character, instance.Pose.ViewAngle).Parts?.Available ?? [];
            var (panelId, index, view, mirrored) = (_selectedPanelId!.Value, _selectedCharacterIndex, instance.Pose.ViewAngle, instance.Placement.Mirrored);
            var body = division?.ToList().IndexOf(null) ?? 0;
            LimbLayer LayerOf(BodyPart part)
            {
                var at = division?.ToList().IndexOf(part) ?? -1;
                return at < 0 ? LimbLayer.WithBody : at < body ? LimbLayer.Behind : LimbLayer.InFront;
            }
            // Arms, then legs, then the head; of a pair the one on the page's left first, or the near one.
            LimbRows = available
                .Where(part => ShowAllLimbs || part.IsArm() || LayerOf(part) != LimbLayer.WithBody)
                .Select(part => new LimbRow(part, T(BodyParts.Label(part, view, mirrored)), LayerOf(part),
                    new RelayCommand(() => PutLimb(panelId, index, part, inFront: false)),
                    new RelayCommand(() => PutLimbBack(panelId, index, part)),
                    new RelayCommand(() => PutLimb(panelId, index, part, inFront: true))))
                .OrderBy(row => row.Part.IsArm() ? 0 : row.Part.IsLeg() ? 1 : 2)
                .ThenBy(row => (row.Part is BodyPart.RightArm or BodyPart.RightLeg) == (view == ViewAngle.Front && mirrored)) // by the part, not its label: that's in the UI's language
                .ToList();
            HasMoreLimbs = available.Any(part => !part.IsArm());
        }
        OnPropertyChanged(nameof(LimbRows));
        OnPropertyChanged(nameof(HasLimbRows));
        OnPropertyChanged(nameof(HasMoreLimbs));
    }

    /// <summary>
    /// Puts a limb in front of its own body and everything it touches, or behind them - one undo
    /// step. Speech bubbles stay over it, and the scenery behind the character under it
    /// (<see cref="IsScenery"/>): a hand isn't wanted behind the wallpaper. (Both can still be had by
    /// dragging its row in the Layers pane.)
    /// </summary>
    public void PutLimb(PanelId panelId, int index, BodyPart part, bool inFront)
    {
        if (!Working.Panels.TryGetValue(panelId, out var panel) || index < 0 || index >= panel.CharacterInstances.Count)
            return;
        var order = PanelStack.Order(panel).ToList();
        var body = order.IndexOf(new StackItem(StackKind.Character, index));
        var touched = Touched(panel, index, part)
            .Where(t => t.Item.Kind != StackKind.Bubble && (inFront || order.IndexOf(t.Item) > body || !IsScenery(panel, index, t.Item, t.CoversIt)))
            .Select(t => t.Item).ToList();
        ApplyStackMove(panelId, p => PanelStackEditing.PlaceLimb(p, index, part, touched, inFront));
    }

    /// <summary>
    /// Whether something behind a character is a backdrop rather than a thing to hold: it covers the
    /// whole limb, is bigger than the character, or was made as scenery or speed lines. A shape is
    /// drawn behind the characters unless you say otherwise, so its layer alone doesn't tell.
    /// </summary>
    private bool IsScenery(Panel panel, int index, StackItem item, bool coversLimb)
    {
        if (item.Kind != StackKind.Element)
            return false;
        var element = panel.Elements[item.Index];
        if (coversLimb || element is SpeedLinesElement or GroupElement { Recipe: not null })
            return true;
        var (box, person) = (PanelElements.VisualBounds(element), CharacterBounds(panel.CharacterInstances[index]));
        return box.Width * box.Height > person.Width * person.Height;
    }

    /// <summary>Puts a limb just in front of or just behind one thing it touches (<see cref="LimbNeighbours"/>). One undo step.</summary>
    public void PutLimbNextTo(PanelId panelId, int index, BodyPart part, LimbNeighbour neighbour, bool inFront) =>
        ApplyStackMove(panelId, p => PanelStackEditing.PlaceLimbNextTo(p, index, part, neighbour.Items, inFront));

    /// <summary>Joins a lifted limb on to its body again. One undo step; none if it's joined already.</summary>
    public void PutLimbBack(PanelId panelId, int index, BodyPart part) =>
        ApplyStackMove(panelId, p => PanelStackEditing.PutLimbBack(p, index, part));

    /// <summary>Whether a limb of a placed character has a layer of its own.</summary>
    public bool IsLimbLifted(PanelId panelId, int index, BodyPart part) =>
        Working.Panels.TryGetValue(panelId, out var panel) && PanelStack.Order(panel).Contains(new StackItem(StackKind.Character, index, part));

    /// <summary>The limb (or head) of a placed character on top at <paramref name="point"/> (page mm); null on the rest of it.</summary>
    public BodyPart? LimbAt(PanelId panelId, int index, Point2D point) =>
        Working.Panels.TryGetValue(panelId, out var panel) && index >= 0 && index < panel.CharacterInstances.Count
        && panel.CharacterInstances[index] is var instance && CharacterSnapshot.TryGetValue(instance.CharacterId, out var character)
            ? CharacterRenderers.Default.PartAt(character, instance.Placement, point, instance.Pose.ViewAngle, instance.Pose, instance.Overrides, LookOf(instance),
                PanelStack.Division(PanelStack.Order(panel), index))
            : null;

    /// <summary>
    /// What a limb lies over or under, front first, for the right-click menu to name. Things
    /// called the same are one choice. Left out: whatever is behind it and covers all of it - no
    /// one wants an arm behind the wall.
    /// </summary>
    public IReadOnlyList<LimbNeighbour> LimbNeighbours(PanelId panelId, int index, BodyPart part)
    {
        if (!Working.Panels.TryGetValue(panelId, out var panel) || index < 0 || index >= panel.CharacterInstances.Count)
            return [];
        var order = PanelStack.Order(panel).ToList();
        var self = new StackItem(StackKind.Character, index, part);
        var slot = order.Contains(self) ? order.IndexOf(self) : order.IndexOf(self with { Part = null });
        return Touched(panel, index, part)
            .Where(t => !(t.CoversIt && order.IndexOf(t.Item) < slot))
            .OrderByDescending(t => order.IndexOf(t.Item))
            .GroupBy(t => NameInMenu(panel, t.Item))
            .Select(group =>
            {
                var items = group.Select(t => t.Item).ToList();
                var things = items.Select(item => item with { Part = null }).Distinct().Count();
                return new LimbNeighbour(things > 1 ? T("{0} (all {1})", group.Key, things) : group.Key, items,
                    items.All(item => order.IndexOf(item) < slot), items.All(item => order.IndexOf(item) > slot));
            })
            .ToList();
    }

    private string NameInMenu(Panel panel, StackItem item)
    {
        static string The(string name) => T("the {0}", char.ToLowerInvariant(name[0]) + name[1..]);
        return item.Kind switch
        {
            StackKind.Bubble => The(LayerLabels.BubbleName(panel.Bubbles[item.Index].Style)),
            StackKind.Element => The(LayerLabels.ElementName(panel.Elements[item.Index])),
            _ => CharacterSnapshot.TryGetValue(panel.CharacterInstances[item.Index].CharacterId, out var character) ? character.Name : T("the missing character")
        };
    }

    /// <summary>How many points across a limb's box are tried to see what it touches.</summary>
    private const int TouchGrid = 40;

    /// <summary>Everything in the panel that overlaps the limb as it's drawn, other than its own character - another one piece by piece, if that has limbs lifted out too.</summary>
    private List<(StackItem Item, bool CoversIt)> Touched(Panel panel, int index, BodyPart part)
    {
        var instance = panel.CharacterInstances[index];
        if (!CharacterSnapshot.TryGetValue(instance.CharacterId, out var character))
            return [];
        var points = new List<Point2D>();
        using (var limb = CharacterRenderers.Default.BuildSilhouette(character, instance.Placement, instance.Pose.ViewAngle, instance.Pose, instance.Overrides, LookOf(instance),
                   new FigurePiece([null, part], part)))
        {
            var box = limb.TightBounds;
            for (var i = 0; i < TouchGrid; i++)
            {
                for (var j = 0; j < TouchGrid; j++)
                {
                    var (x, y) = (box.Left + box.Width * (i + 0.5f) / TouchGrid, box.Top + box.Height * (j + 0.5f) / TouchGrid);
                    if (limb.Contains(x, y))
                        points.Add(new Point2D(x, y));
                }
            }
        }

        var order = PanelStack.Order(panel);
        var touched = new List<(StackItem, bool)>();
        foreach (var item in order)
        {
            if (item.SameCharacter(new StackItem(StackKind.Character, index)))
                continue;
            var hits = points.Count(HitTest(panel, order, item));
            if (hits > 0)
                touched.Add((item, hits == points.Count));
        }
        return touched;
    }

    private Func<Point2D, bool> HitTest(Panel panel, IReadOnlyList<StackItem> order, StackItem item)
    {
        switch (item.Kind)
        {
            case StackKind.Element:
                return point => ElementRenderer.Hits(panel.Elements[item.Index], point, 0);
            case StackKind.Bubble:
                var bubble = BubbleRenderer.BuildRenderPath(panel.Bubbles[item.Index], PageCanvasDrawOperation.TailBaseHalfWidthMm);
                return point => bubble.Contains((float)point.X, (float)point.Y);
            default:
                var other = panel.CharacterInstances[item.Index];
                if (!CharacterSnapshot.TryGetValue(other.CharacterId, out var character))
                    return _ => false;
                var outline = CharacterRenderers.Default.BuildSilhouette(character, other.Placement, other.Pose.ViewAngle, other.Pose, other.Overrides, LookOf(other),
                    PanelStack.Division(order, item.Index) is { } division ? new FigurePiece(division, item.Part) : null);
                return point => outline.Contains((float)point.X, (float)point.Y);
        }
    }
}
