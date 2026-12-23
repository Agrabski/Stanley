# Align, distribute and smart guides

**Status: implemented.** Lining things up inside a panel: by a button, and by themselves as
you drag.

## 1. What the user gets

- **Align.** With a bubble, character or drawing selected - or several, Shift+clicked, of any
  mix - the inspector's Arrange section has an Align row of six buttons: left, centre, right,
  top, middle, bottom. Several things line up **with each other** (on the edge of the box around
  them all, so the outermost one doesn't move). One thing alone lines up **with its panel**:
  Centre and Middle put it in the middle of the panel. In the ribbon it's the Align button in
  Home › Arrange (a menu, beside Rotate); right-click › Align ▸ has the same.
- **Distribute.** With three or more selected a Distribute row shows: the same gap between each
  and the next, left to right or top to bottom. The two outermost stay where they are; things
  with no room for a gap overlap by the same amount instead.
- **A button that would do nothing is off** (already lined up, already evenly spaced), and a
  click is one undo step. The selection stays, so Top then Distribute is two clicks.
- **Shortcuts** (File › Options › Keyboard shortcuts, group "Arrange"): Alt+A left, Alt+H
  centre, Alt+D right, Alt+W top, Alt+V middle, Alt+S bottom - Figma's. The two Distribute ones
  have no keys until the user gives them some: Figma's are Ctrl+Alt, which is AltGr.
- **Smart guides.** Dragging a bubble, character, drawing or a multi-selection, its edges and
  middle are pulled into line with the edges and middles of everything else in its panel, and of
  the panel itself, when they come within 8 screen pixels (the same pull panels have, at any
  zoom). A thin line through what lines up shows while the drag lasts. **Alt** lets go of it,
  as for panels (except while Alt is dragging a copy off, where it stays on, as panel snapping
  does); View's **Snap** switch turns it off with the rest of the snapping.

## 2. The pieces

- **`Alignment`** (Stanley.Editing): `Align(boxes, to, panel)` and `Distribute(boxes,
  horizontally)`. Pure geometry over `Rect2D`s; the answer is an offset per box, in the order
  they came, or a failure saying why there's nothing to do. It knows nothing of bubbles or
  characters, because a character's box needs its rig (Stanley.Rendering), which Editing can't
  see.
- **`SmartGuides.Snap(moving, others, tolerance)`** (Stanley.Editing): how much further the
  drag should go on each axis, and the `GuideLine`s (a segment from one end of what lines up to
  the other) to draw. Edges go to edges and middles to middles; an edge never goes to a middle,
  which made everything sticky. The panel is just the first of `others`.
- **`PageEditorViewModel.Align.cs`**: the commands (`AlignLeftCommand`...,
  `DistributeHorizontallyCommand`...), `CanAlign` / `CanDistribute` (whether the rows show),
  `ArrangeCommandFor(shortcutId)`, `SnapToGuides` and `ActiveAlignGuides`.
- **UI**: `Inspector/Page/ArrangeSection.axaml` (rows `AlignRow`, `DistributeRow`),
  `Page/Ribbon/HomeRibbonTab.axaml` (`AlignButton`'s `MenuFlyout`), `Page/AlignMenus.cs` (the
  right-click submenu, added to the bubble, character, element and multi-selection menus in
  `PageCanvasControl.ContextMenuItems`). The shortcuts are eight lines in
  `KeyboardShortcuts.All` and one `case` in `PageCanvasControl.Run`.

## 3. Which box, and how each thing moves

- **Boxes are as seen** (`ItemBox`): a bubble's balloon without its tails
  (`AnchorRing.BoundingBox`), a character's `CharacterFrame(...).Bounds`, an element's
  `PanelElements.VisualBounds` - for anything turned, the upright box around it
  (docs/rotation.md). The same boxes the multi-selection's outlines use.
- **Things tied into a group** (a shared `Link`, `Grouping.Link`) are one unit: one box
  round them all, one offset for all of them, so they keep their places within the group. A
  selection that is exactly one such group therefore lines up with the panel, and needs three
  *units* for Distribute. A `GroupElement` is one element anyway.
- **Moving** is `MoveEach`: `MoveSelectedItems` with an offset apiece - each kind's own `Move`,
  then `KeepInside` (bubbles) or `KeepReachable` (characters, elements) against the panel. So a
  bubble lined up with a drawing that hangs out of the panel stops at the panel's edge.
- **Tails**: several things lined up take their bubbles' tails along, as dragging them together
  does. A bubble lined up **alone** keeps pointing where it did - at its speaker - as dragging it
  alone does.
- **A panel's box** is the bounding box of its outline, also for a thought cloud.

## 4. Smart guides in a drag

`PageCanvasControl.OnPointerMoved` passes the drag through `SnapToGuides(panelId, dx, dy,
snap)` before `UpdateMoveBubble` / `UpdateMoveElement` / `UpdateMoveSelection`; `snap` is the
same `SnapDistancePx / zoom` (0 with Alt) the panel drags get. A character's drag does it inside
`UpdateMoveCharacter`, after its feet have looked for the other characters' floor line: if that
snapped, the guides leave up-and-down alone (`snapY: false`).

- What's dragged is **the selection** (every drag selects what it drags; an Alt+drag selects the
  copy), boxed as one; the targets are everything else in the panel, read from `MoveBase` - where
  things were when the drag began - and kept for the drag (`_guideTargets`): a character's box
  costs a walk over its rig.
- `ActiveAlignGuides` is separate from `ActiveGuides` (panel snapping's page-wide lines, which
  the character's floor line also uses): these are segments. `EndGesture` clears both.
  `PageCanvasScene.AlignGuides` carries them to `PageCanvasDrawOperation`, drawn in the same
  colour.
- Nudging with the arrows doesn't snap.

## 5. Gotchas

- `SelectedAlignUnits` is cached on (`Working`, `CharacterSnapshot`, panel, selection): eight
  `CanExecute`s ask for the boxes on every change. Anything else a box could come to depend on
  has to join that key.
- `RaiseAlignChanged` hangs off `NotifyCommands`, like `RaiseRotationChanged`.
- A new shortcut id in the "Arrange" group must be in `ArrangeCommandFor`, or `Run` throws
  (`AlignAndGuidesTests.A_shortcut_id_finds_its_command`).
- **The ribbon's Home tab is full**: at the default window width its last button (Delete) is
  already at the edge, and anything wider pushes it off (`ClipboardAndShortcutTests`' keycap test
  notices). So Align went in as an icon beside Rotate, which became an icon too, in the room the
  word "Rotate ▾" had. Add nothing to that tab that makes a group wider.
- In a headless test an unfilled shape is only hit on its outline, and the middle of each side is
  a resize handle: `AlignUiTests` presses a quarter of the way along.

## 6. Not done

- Equal-spacing guides (the gap between this and its neighbour matching another gap).
- Aligning across panels, or panels themselves - those have the grid and `PanelSnapping`.
- Snapping while resizing or turning; only moving snaps.
