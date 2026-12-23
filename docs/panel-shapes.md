# Panel shapes — slanted splits, the shape gallery and Edit Outline

**Status: implemented.** A panel no longer has to be a rectangle: it can be split in
two along a slanted line, given a shape from a small gallery, or have its outline
edited point by point. This doc covers how such panels are made, what every layout
operation does with them, and where the code is. Thought clouds (`PanelKind.Cloud`)
are older and only mentioned where they differ; what a panel's *contents* do when it
resizes is docs/panel-layout.md; the point editor itself is docs/shape-editing.md.
See `CLAUDE.md` for the project's overall priorities.

## 1. What the user gets

- **Split › Slanted** (two buttons beside the straight splits: side by side, and top
  and bottom). The panel becomes two four-cornered halves with a slanted gutter of the
  page's gutter width between them. With a half selected, an **orange dot** shows at
  each end of the slant: drag one along the edge it sits on to lean the slant, both
  halves following. Dragging the slanted gutter itself moves the whole slant. With
  snapping on, an end dragged nearly level with the other snaps straight.
- **Shape** (a gallery: Rectangle, Rounded, Ellipse, Diamond, Hexagon, Burst). The
  panel becomes that shape, filling the box it had. **Rectangle brings any panel back.**
- **Edit Outline** (the button, right-click › Edit outline, or **double-click the
  panel's border**). The panel's outline shows its points and is edited exactly like a
  drawn shape's (docs/shape-editing.md §2): drag a point, press the outline to add
  one, drag a round handle to bend the curve, double-click a point for smooth/corner,
  Delete removes the point (never the panel), arrows nudge it, Enter or Esc is done.

All three are in the ribbon's Panel tab (Split and Shape groups), the canvas layout's
Panel section (Split, Shape and Outline rows) and the panel's right-click menu.

## 2. Decisions

- **Every panel still tiles the grid by its box**, whatever its outline. "Its box" is
  `AnchorRing.BoundingBox` of the outline's *points* - what `PanelLayoutEditing`,
  `PanelGutters`, `PanelSnapping`, `MoveMargin`, the layout presets and
  `PanelContentScale` have always read. So gutters, snapping, moving, resizing, Ctrl+drag
  on a gutter and re-tiling all work on a shaped panel as on a rectangle, with no
  second layout model. Only thought clouds float. The alternative - shaped panels leave
  the grid like clouds - was rejected: an ellipse in a three-tier page should still
  follow its tier when a gutter is dragged.
- **What the outline does when the box changes** (`PanelShapeEditing.Resized`, called
  from the one place a panel resizes, `PanelLayoutEditing.Resize`):
  - a **gallery shape** (and a cloud) is *made again* at the new box
    (`PanelShapes.For(kind, bounds)`), never stretched - a rounded panel's corners keep
    their radius, a burst its spikes;
  - a **slanted half** keeps its slant where it is on the page (`PanelShapes.Slanted`):
    moved, it's carried along; where one edge of the box moved, only the corners lying
    on that edge go with it (the others are pushed along only once the edge reaches
    them); anything else - a re-tile, both sides moving - stretches it. So dragging a
    half's far side doesn't swing the slant, and dragging the gutter above or below
    both halves keeps them facing each other;
  - a **hand-edited outline** is stretched to the new box (`AnchorRing.Rescale`),
    carried along exactly when the box only moved.
- **Contents never move for a shape change.** Picking a shape, dragging a slant and
  editing the outline only change what clips the picture - like a split, unlike a
  resize. (Bubbles are still kept inside the box by `KeepInside` where a slant drag
  shrinks it; a slanted half made a gallery shape is the exception, below.)
- **Nothing links two slanted halves in the file.** Each is an ordinary panel with
  `kind: slanted` and four corners (top left, top right, bottom right, bottom left -
  the order matters). `PanelSlants.Find` finds a slant again from geometry: two
  slanted halves whose facing sides start and end level (within 0.5mm) and lie between
  0 and 20mm apart. So a half can be moved, resized, deleted, copied or reshaped on its
  own; the slant and its dots are simply there while the two still face each other,
  and a first drag puts an uneven gap right again. A slant dragged level is still a
  slant to `Find` (its dots stay, to lean it again), but the canvas treats its gutter
  as an ordinary one (`PanelGutters`), so it takes the run of panels lined up with it.
- **The gutter is measured square to the slant** (`PanelSlant.Gap`). Along the edge
  the slant ends on, the halves are further apart the more it leans (`Halves`), so
  the white band looks the same width as every other gutter on the page.
- **Split and shapes:**
  - the straight splits work on a gallery shape and give two of the same shape;
  - the slanted split works on a rectangle only;
  - a slanted half and a hand-edited outline can't be split at all - the buttons are
    off and their tooltip says "make it a rectangle first" (`SplitColumnsTip` ...).
- **Rectangle (or any gallery shape) on a slanted half** gives it the biggest upright
  box *inside* its four corners, its contents fitted into that by an ordinary resize
  (`PanelShapeEditing.SetKind`). Its box overlaps the half across the slant, so "fill
  the box it had" would spread it over its neighbour.
- **Re-tiling straightens slanted halves** (`PanelShapeEditing.Straightened`, from
  `ApplyLayoutPreset`): each gets a cell of its own, and a slant with nothing across it
  would just leave a wedge of bare paper. Gallery shapes and hand-edited outlines keep
  their shape in their new cell.
- **The first real edit of an outline makes the panel `custom`** - whatever it was
  (rectangle, ellipse, slanted half). An edit that changes nothing leaves it alone.
  The outline stays closed, at least three points, its box at least
  `MinPanelSizeMm` each way and on the page (`PanelShapeEditing.EditOutline` fails
  otherwise, so a drag just stops there).
- **A thought cloud keeps its shape**: no gallery, no Edit Outline (its scallops are
  regenerated from `kind: cloud`, and that kind is what makes it float).
- **All of it is layout**, so a locked layout allows none of it: commands off, no
  dots, no border to double-click.

## 3. The file

Only `Panel.Kind` and `Panel.Shape` are involved; nothing was added to the record.
`PanelKind` gained `rounded`, `ellipse`, `diamond`, `hexagon`, `burst`, `slanted`,
`custom`. A rectangular panel is written exactly as before (no `kind`), so existing
comics don't churn and old ones load unchanged. A comic using the new kinds won't
open in a Stanley from before them (the enum converter rejects unknown names).

## 4. How it fits together

- **`PanelShapes`** (`Stanley.ProjectModel`): the `bounds -> outline` generators and
  `For(kind, bounds)` / `IsGenerated(kind)`; `Slanted(shape, from, to)` for a half.
  **Every generator's point box must be exactly the bounds given** - a move reads the
  size back from it, so a shortfall would shrink the panel a little each time (the
  cloud's `Lobes` comment has the story). That's why a burst's four compass spikes are
  set by hand rather than by `Math.Cos`, and `PanelShapesTests` checks every kind.
- **`PanelShapeEditing`** (`Stanley.Editing`): `Gallery`, `Name`, `SetKind`,
  `Resized`, `Straightened`, and `Outline` / `EditOutline`, which run any
  `ShapePointEditing` operation on the panel's outline as a closed `ShapeElement`.
- **`PanelSlants`** (`Stanley.Editing`): `Split`, `Find` / `Of` / `FindAt`
  (`PanelSlant`: the two halves, orientation, the middle line's ends, the gap) and
  `Move`, which re-derives both halves' facing corners.
- **`PageEditorViewModel.PanelShapes.cs`**: the commands and their tooltips,
  `SelectedPanelSlants`, the `BeginDragSlant` / `UpdateDragSlant` gesture (absolute
  from `Committed`, like every drag), `PanelShapeChoices`, and the Edit Outline mode
  (`_editingOutlinePanel`, `IsEditingOutline`).
- **Edit Outline is `IsEditingPoints` with another shape.** While it's on,
  `PointShape` is the panel's outline, `PointSource` (PageEditorViewModel.Points.cs)
  is what the point members count, and `EditShapeInPanel` / `BeginInsertPoint` send
  the edit to `EditOutlineOfPanel` instead of an element. The canvas already passes
  `SelectedElementIndex` (-1 here) along with every point gesture and never looks at
  it itself, so its point hit-testing, drags, keys, right-click menu and
  `DrawPointEditing` needed no changes. `CanCloseShape` / `CanOpenShape` are false:
  they ask for a selected shape.
- **`PanelShapeHits`** (`Stanley.Editors`): `Contains` (inside the *outline* for a
  shaped panel - two slanted halves' boxes overlap, and the corner of an ellipse's box
  isn't in it; a rectangle and a cloud keep their box), `BorderEdges` (a press within
  the edge band of a shaped panel's outline resizes the edges of the third of the box
  it's in) and `CornerHandles` (a slanted half is resized only by corners that are its
  own and not a slant's end). The canvas's `PanelAt`, `StackedAt` and panel-body loop
  go through `Contains`; the draw operation draws the same `CornerHandles`.
- **`PageCanvasControl.PanelShapes.cs`**: `SlantEndAt` (before the panel corners, only
  for the selected half), `SlantBodyAt` (after `StackedAt`, just before the ordinary
  gutters), `PanelCornerAt`, `BorderPanelAt` (the double-click), `DragKind.DragSlant`
  and the right-click items. `PageCanvasDrawOperation` draws the dots
  (`DrawSlantHandles`), the outline's points, and a shaped panel's hover and
  borderless frames as its outline (`DrawPanelFrame`).
- **Rendering needed nothing**: `PageRenderer.DrawPanels` always clipped to
  `panel.Shape`'s path and stroked the border along it (`Panel.BorderStyle` included),
  and export draws through it.
- **UI**: `PanelShapePicker` (shared by both layouts), `PanelRibbonTab` (Split and
  Shape groups), `Inspector/Page/PanelSection` (Split, Shape, Outline rows). Icons:
  `SlantedColumnsIcon`, `SlantedRowsIcon`, `PanelShapeIcon`; Edit Outline reuses
  `EditPointsIcon`.

## 5. Gotchas

- **The box is the points' box, not the curves'.** A hand-edited outline whose curve
  bows past its points draws a little outside the box gutters and snapping use (and
  may reach past the page). Making panels use `AnchorRing.CurveBounds` everywhere
  would mean every generator and every `BoundingBox(panel.Shape.Anchors)` call
  agreeing on it; not done.
- **A slanted pair's boxes overlap**, so anything that asks "which panel is this point
  in" must use `PanelShapeHits.Contains`, not the box. `PanelGutters` skips overlapping
  boxes (a negative gap), which is why the pair forms no ordinary gutter while it leans.
- **Bubbles and elements are kept inside the box**, not the outline (`KeepInside`,
  `KeepReachable`): in an ellipse a bubble can sit in the box's corner and be clipped
  away. It's still there, and selectable from the Layers pane.
- **Dragging the edge above or below a slanted pair changes the slant's angle a
  little** (its ends stay put while the pair gets taller), and with it the gutter's
  width square to the slant. The next drag of a dot puts it back to the width it finds.
- **`PanelShapeChoice.Picture` is made lazily**: an Avalonia `StreamGeometry` needs a
  running platform, which view-model unit tests don't have.
- **`PanelShapeChoices` returns the same list** until another shape is current -
  it's re-raised with every edit, and a fresh list would rebuild the gallery each time.
- The inspector names the shape under its gallery (`PanelShapeName`): "Slanted" and
  "Your own outline" have no gallery button to show as pressed.

## 6. Tests

- `tests/Stanley.ProjectModel.Tests/PanelShapesTests.cs`: every generator's box, the
  slanted resize rules, the JSON.
- `tests/Stanley.Editing.Tests/PanelShapeEditingTests.cs`, `PanelSlantsTests.cs`: the
  gallery, Edit Outline, resize/move/split/gutters per kind; splitting, finding and
  dragging a slant.
- `tests/Stanley.Editors.Tests/PanelShapesViewModelTests.cs`: commands, tooltips, undo
  steps, lock, re-tile, copy/paste, the outline mode beside shape point editing.
- `tests/Stanley.Rendering.Tests/PanelShapeRenderingTests.cs`: clipping and the border.
- `tests/Stanley.App.HeadlessTests/PanelShapesUiTests.cs`: both layouts, the dots'
  drag, picking a half by its outline, the double-click, the right-click menu.

## 7. Not done yet

- **Slanting an existing gutter** between two ordinary panels (only a split makes a
  slant), and splitting a slanted half again.
- **A hover highlight for a slanted gutter** (the cursor changes; ordinary gutters also
  light up).
- **Keeping bubbles inside the outline** rather than the box.
- **Thought clouds** in the gallery, or with an editable outline.
- **Bubbles' outlines** point by point (docs/shape-editing.md §6).
