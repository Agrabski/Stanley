using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using static Stanley.Localization.Loc;

namespace Stanley.Editing;

/// <summary>How far to move a layer in its panel's stack.</summary>
public enum StackMove
{
    /// <summary>One place towards the front.</summary>
    Forward,

    /// <summary>One place towards the back.</summary>
    Backward,

    /// <summary>In front of everything else in the panel.</summary>
    ToFront,

    /// <summary>Behind everything else in the panel (but in front of its background).</summary>
    ToBack
}

/// <summary>
/// Arranging what's in front of what in a panel (the Layers pane): bubbles, characters and
/// drawings alike, in one stack (<see cref="PanelStack"/>). Pure functions, like
/// <see cref="ElementEditing"/>; an edit that changes nothing returns the very panel it was
/// given, so a caller can skip the undo step.
/// </summary>
public static class PanelStackEditing
{
    /// <summary>
    /// Moves <paramref name="item"/> within the panel's stack as it's drawn now, whatever kind of thing its neighbours are.
    /// Arranging a panel for the first time writes its <see cref="Panel.Stack"/>. A character with limbs lifted out of it
    /// stays one thing: a step is past the next thing that isn't its own, and all the way takes every piece of it along.
    /// </summary>
    public static EditResult<Panel> Move(Panel panel, StackItem item, StackMove move)
    {
        var order = PanelStack.Order(panel).ToList();
        var at = order.IndexOf(item);
        if (at < 0)
            return EditResult<Panel>.Failure(T("No such layer."));

        if (item is { Kind: StackKind.Character, IsWhole: true } && PanelStack.Division(order, item.Index) is not null)
        {
            if (move is StackMove.ToFront or StackMove.ToBack)
            {
                var own = order.Where(item.SameCharacter).ToList();
                var others = order.Where(other => !item.SameCharacter(other)).ToList();
                List<StackItem> moved = move == StackMove.ToFront ? [.. others, .. own] : [.. own, .. others];
                return EditResult<Panel>.Success(moved.SequenceEqual(order) ? panel : Arranged(panel, moved));
            }
            var step = move == StackMove.Forward ? 1 : -1;
            var next = at + step;
            while (next >= 0 && next < order.Count && order[next].SameCharacter(item))
                next += step;
            return next < 0 || next >= order.Count ? EditResult<Panel>.Success(panel) : MoveTo(panel, order, at, next);
        }

        var to = move switch
        {
            StackMove.Forward => at + 1,
            StackMove.Backward => at - 1,
            StackMove.ToFront => order.Count - 1,
            _ => 0
        };
        return MoveTo(panel, order, at, to);
    }

    /// <summary>
    /// Puts <paramref name="item"/> at <paramref name="slot"/> of the panel's stack as it's drawn now
    /// (0 is the back, one less than the number of layers the front; anything past either end is
    /// that end) - where a layer dragged in the Layers pane is dropped. The others keep their order, but
    /// a character never passes its own limbs: one lifted in front of it stays in front, one behind it behind.
    /// </summary>
    public static EditResult<Panel> MoveTo(Panel panel, StackItem item, int slot)
    {
        var order = PanelStack.Order(panel).ToList();
        var at = order.IndexOf(item);
        return at < 0 ? EditResult<Panel>.Failure(T("No such layer.")) : MoveTo(panel, order, at, slot);
    }

    private static EditResult<Panel> MoveTo(Panel panel, List<StackItem> order, int at, int slot)
    {
        var to = Math.Clamp(slot, 0, order.Count - 1);
        if (to == at)
            return EditResult<Panel>.Success(panel);

        var item = order[at];
        var inFront = order.Skip(at + 1).Where(item.SameCharacter).ToList();
        var behind = order.Take(at).Where(item.SameCharacter).ToList();
        var before = order.ToList();
        order.RemoveAt(at);
        order.Insert(to, item);
        if (item.IsWhole)
        {
            var passedInFront = inFront.Where(limb => order.IndexOf(limb) < order.IndexOf(item)).ToList();
            var passedBehind = behind.Where(limb => order.IndexOf(limb) > order.IndexOf(item)).ToList();
            order.RemoveAll(limb => passedInFront.Contains(limb) || passedBehind.Contains(limb));
            order.InsertRange(order.IndexOf(item) + 1, passedInFront);
            order.InsertRange(order.IndexOf(item), passedBehind);
        }
        return EditResult<Panel>.Success(order.SequenceEqual(before) ? panel : Arranged(panel, order));
    }

    /// <summary>
    /// Puts one limb of a character - lifting it out if it isn't already - in front of all of
    /// <paramref name="others"/> and of the character's own body, or behind them all
    /// (docs/limb-layers.md): one arm over a box and the other under it. Everything else keeps its order.
    /// </summary>
    public static EditResult<Panel> PlaceLimb(Panel panel, int character, BodyPart part, IReadOnlyCollection<StackItem> others, bool inFront) =>
        PlaceLimbBy(panel, character, part, [.. others, new StackItem(StackKind.Character, character)], inFront);

    /// <summary>Puts one limb just in front of, or just behind, one other thing (all of <paramref name="other"/>: a character and its limbs, say), wherever that is to its own body - lifting it out if it isn't already.</summary>
    public static EditResult<Panel> PlaceLimbNextTo(Panel panel, int character, BodyPart part, IReadOnlyCollection<StackItem> other, bool inFront) =>
        PlaceLimbBy(panel, character, part, other, inFront);

    private static EditResult<Panel> PlaceLimbBy(Panel panel, int character, BodyPart part, IReadOnlyCollection<StackItem> others, bool inFront)
    {
        if (character < 0 || character >= panel.CharacterInstances.Count)
            return EditResult<Panel>.Failure(T("No such character."));
        var limb = new StackItem(StackKind.Character, character, part);
        var before = PanelStack.Order(panel);
        var order = before.Where(item => item != limb).ToList();
        var slots = others.Where(other => other != limb).Select(other => order.IndexOf(other)).Where(slot => slot >= 0).ToList();
        if (slots.Count == 0)
            return EditResult<Panel>.Failure(T("No such layer."));
        order.Insert(inFront ? slots.Max() + 1 : slots.Min(), limb);
        return EditResult<Panel>.Success(order.SequenceEqual(before) ? panel : Arranged(panel, order));
    }

    /// <summary>
    /// Joins a lifted limb on to its body again. When that leaves nothing arranged by hand - the
    /// order is the usual one - the panel goes back to having no <see cref="Panel.Stack"/> at all.
    /// </summary>
    public static EditResult<Panel> PutLimbBack(Panel panel, int character, BodyPart part)
    {
        var before = PanelStack.Order(panel);
        var order = before.Where(item => item != new StackItem(StackKind.Character, character, part)).ToList();
        if (order.Count == before.Count)
            return EditResult<Panel>.Success(panel);
        var joined = Arranged(panel, order);
        return EditResult<Panel>.Success(order.SequenceEqual(PanelStack.Order(joined with { Stack = null })) ? joined with { Stack = null } : joined);
    }

    /// <summary>
    /// How some of a panel's things are stacked among themselves, for a copy of them to be stacked
    /// the same: their order, each numbered by its place in the three lists given (which hold the
    /// things' own indexes). Null when none of them has a limb lifted out, which needs no saying -
    /// copies are added in their lists' order.
    /// </summary>
    public static IReadOnlyList<StackItem>? OrderAmong(Panel panel, IReadOnlyList<int> bubbles, IReadOnlyList<int> characters, IReadOnlyList<int> elements)
    {
        var order = new List<StackItem>();
        foreach (var item in PanelStack.Order(panel))
        {
            var from = item.Kind switch { StackKind.Bubble => bubbles, StackKind.Character => characters, _ => elements };
            for (var i = 0; i < from.Count; i++)
            {
                if (from[i] == item.Index)
                    order.Add(item with { Index = i });
            }
        }
        return order.Any(item => !item.IsWhole) ? order : null;
    }

    /// <summary>
    /// <paramref name="panel"/>, whose lists have just had copies added from the given places on,
    /// with the copies stacked as <paramref name="among"/> says (<see cref="OrderAmong"/>): in front
    /// of everything that was there but the bubbles over it. Unchanged for a null <paramref name="among"/>.
    /// </summary>
    public static Panel CopiesStacked(Panel panel, IReadOnlyList<StackItem>? among, int firstBubble, int firstCharacter, int firstElement)
    {
        if (among is null)
            return panel;
        var copies = among.Select(item => item with { Index = item.Index + First(item.Kind) }).ToList();
        var order = PanelStack.Order(panel).Where(item => item.Index < First(item.Kind)).ToList();
        var top = order.Count;
        while (top > 0 && order[top - 1].Kind == StackKind.Bubble)
            top--;
        order.InsertRange(top, copies);
        return Arranged(panel, order);

        int First(StackKind kind) => kind switch { StackKind.Bubble => firstBubble, StackKind.Character => firstCharacter, _ => firstElement };
    }

    /// <summary>
    /// Puts <paramref name="item"/> just in front of the panel's frontmost character, or just behind
    /// its rearmost one - "In front of / Behind the characters" for a panel whose stacking was
    /// arranged by hand. The same panel when it's there already or the panel has no characters.
    /// </summary>
    public static EditResult<Panel> MoveBeyondCharacters(Panel panel, StackItem item, bool inFront)
    {
        var before = PanelStack.Order(panel);
        var order = before.ToList();
        var at = order.IndexOf(item);
        if (at < 0)
            return EditResult<Panel>.Failure(T("No such layer."));

        order.RemoveAt(at);
        var characterSlots = order.Select((other, slot) => (other, slot)).Where(x => x.other.Kind == StackKind.Character).Select(x => x.slot).ToList();
        if (characterSlots.Count == 0)
            return EditResult<Panel>.Success(panel);
        order.Insert(inFront ? characterSlots.Max() + 1 : characterSlots.Min(), item);
        return order.SequenceEqual(before) ? EditResult<Panel>.Success(panel) : EditResult<Panel>.Success(Arranged(panel, order));
    }

    /// <summary>
    /// <paramref name="panel"/> stacked as <paramref name="order"/> says (every one of its
    /// bubbles, characters and elements, back to front): the order written as its
    /// <see cref="Panel.Stack"/>, and each drawing's front-of-the-characters flag
    /// (<see cref="PanelElement.Layer"/>) brought in line with where it now sits - in front if
    /// it's above every character, behind if it's below every one, as it was if it's between two.
    /// Bodies are what count there: a box between a body and its lifted arm is in front of the character.
    /// </summary>
    public static Panel Arranged(Panel panel, IReadOnlyList<StackItem> order)
    {
        var named = NamedUniquely(panel);
        var tokens = order.Select(item => PanelStack.Token(named, item)!).ToList();

        var characterSlots = order.Select((item, slot) => (item, slot)).Where(x => x.item is { Kind: StackKind.Character, IsWhole: true }).Select(x => x.slot).ToList();
        var elements = named.Elements;
        if (characterSlots.Count > 0)
        {
            var behindAll = characterSlots.Min();
            var inFrontOfAll = characterSlots.Max();
            var layered = named.Elements.ToList();
            var changed = false;
            for (var slot = 0; slot < order.Count; slot++)
            {
                if (order[slot].Kind != StackKind.Element)
                    continue;
                var element = layered[order[slot].Index];
                var layer = slot > inFrontOfAll ? ElementLayer.Foreground : slot < behindAll ? ElementLayer.Background : element.Layer;
                if (layer == element.Layer)
                    continue;
                layered[order[slot].Index] = ElementEditing.SetLayer(element, layer);
                changed = true;
            }
            if (changed)
                elements = layered;
        }
        return named with { Elements = elements, Stack = tokens };
    }

    /// <summary>
    /// <paramref name="after"/> - what grouping the elements <paramref name="members"/> of
    /// <paramref name="before"/> into <paramref name="group"/> made of the panel - with the group
    /// stacked where its frontmost member was. A panel stacked the usual way needs nothing.
    /// </summary>
    public static Panel Grouped(Panel before, Panel after, IReadOnlyCollection<ElementId> members, PanelElement group)
    {
        if (before.Stack is null)
            return after;
        var named = WithCharacterIds(before);
        var tokens = TokensInOrder(named);
        var memberTokens = members.Select(id => "e:" + id.Value).ToHashSet(StringComparer.Ordinal);
        var frontmost = tokens.FindLastIndex(memberTokens.Contains);
        var stack = new List<string>(tokens.Count);
        for (var i = 0; i < tokens.Count; i++)
        {
            if (i == frontmost)
                stack.Add(PanelStack.Token(group));
            else if (!memberTokens.Contains(tokens[i]))
                stack.Add(tokens[i]);
        }
        return after with { CharacterInstances = named.CharacterInstances, Stack = stack };
    }

    /// <summary>
    /// <paramref name="after"/> - what taking the group <paramref name="group"/> apart into
    /// <paramref name="children"/> made of the panel - with them stacked where the group was, in
    /// the order they were in it. A panel stacked the usual way needs nothing.
    /// </summary>
    public static Panel Ungrouped(Panel before, Panel after, PanelElement group, IReadOnlyList<PanelElement> children)
    {
        if (before.Stack is null)
            return after;
        var named = WithCharacterIds(before);
        var groupToken = PanelStack.Token(group);
        var stack = new List<string>();
        foreach (var token in TokensInOrder(named))
        {
            if (token == groupToken)
                stack.AddRange(children.Select(PanelStack.Token));
            else
                stack.Add(token);
        }
        return after with { CharacterInstances = named.CharacterInstances, Stack = stack };
    }

    private static List<string> TokensInOrder(Panel panel) => PanelStack.Order(panel).Select(item => PanelStack.Token(panel, item)!).ToList();

    /// <summary>Gives every placed character without an id one: the stack names things by id, so a character has to have one to be arranged. The same panel when none lacks one.</summary>
    private static Panel WithCharacterIds(Panel panel) =>
        panel.CharacterInstances.All(c => c.Id is not null)
            ? panel
            : panel with { CharacterInstances = panel.CharacterInstances.Select(c => c.Id is null ? c with { Id = CharacterInstanceId.New() } : c).ToList() };

    /// <summary>
    /// <see cref="WithCharacterIds"/>, and every token unique: two things that share an id (only
    /// a hand-edited or merged file can) can't both be told apart in a stack, so the later one gets
    /// a new one - which is what lets the order just written be the order read back.
    /// </summary>
    private static Panel NamedUniquely(Panel panel)
    {
        var named = WithCharacterIds(panel);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        var bubbles = named.Bubbles.Select(b => seen.Add(PanelStack.Token(b)) ? b : b with { Id = FreshBubbleId(seen) }).ToList();
        var characters = named.CharacterInstances.Select(c => seen.Add(PanelStack.Token(c)!) ? c : c with { Id = FreshCharacterId(seen) }).ToList();
        var elements = named.Elements.Select(e => seen.Add(PanelStack.Token(e)) ? e : e with { Id = FreshElementId(seen) }).ToList();
        return named with { Bubbles = bubbles, CharacterInstances = characters, Elements = elements };
    }

    private static BubbleId FreshBubbleId(ISet<string> seen)
    {
        var id = BubbleId.New();
        seen.Add("b:" + id.Value);
        return id;
    }

    private static CharacterInstanceId FreshCharacterId(ISet<string> seen)
    {
        var id = CharacterInstanceId.New();
        seen.Add("c:" + id.Value);
        return id;
    }

    private static ElementId FreshElementId(ISet<string> seen)
    {
        var id = ElementId.New();
        seen.Add("e:" + id.Value);
        return id;
    }
}
