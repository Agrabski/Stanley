# Turning things

**Status: implemented** (issue #138).

## 1. What the user gets

A selected character, shape, text, picture or group shows a round handle over the middle of its
box: drag it round. It goes by whole degrees and settles on the right angles; Shift keeps to
every 15°, Alt lets go of the right angles. The inspector's Rotate row (and Home › Arrange ›
Rotate) has the angle to type, a quarter turn either way and Straighten; right-click › Rotate
the same, plus Upside down. Panels, bubbles and speed lines don't turn, and a multi-selection
doesn't as one - group it first.

## 2. The model

`PanelElement.Rotation` and `CharacterPlacement.Rotation`: degrees clockwise, -180 to 180
(`RotatedRect.Normalize`), absent from the file at 0. **Everything else about the thing is
stored as it lies unturned.** So text still wraps in an upright box, straightening gives back
exactly what was drawn, and a file from before rotation means what it did.

- An element turns about the middle of `PanelElements.Bounds`, its unturned box.
  `PanelElements.Frame` is that box with the turn on it (a `RotatedRect`, with `ToLocal` and
  `ToPage`), `VisualBounds` the upright box around it as seen. Use `VisualBounds` for "how much
  room does it take up / is it still on the panel", `Frame` for handles and hit tests, `Bounds`
  only for resizing.
- A group has a turn of its own over its children's. Its `Bounds` go round the children's
  `VisualBounds`.
- A character's turn is about `Ground` - figure space's origin, so `ToPage`/`ToFigure` and the
  renderer's matrix are the whole of it, and posing, handles and silhouettes follow by
  themselves. The *user* sees it spin about its middle: `CharacterPlacementEditing.SetRotation`
  moves the ground point round to make that so. A page delta (not a point) has to be taken
  through `ToFigure` from the ground point, as `CharacterPosing.MoveHips` does.

## 3. Changing something that's turned (`ElementRotation`)

- **Its box**: the pivot is the box's middle, so any change of size swings the whole thing.
  `KeepAnchored` slides it back so that what didn't move in the unturned frame doesn't on the
  page. `ElementEditing.Resize` and `TextEditing`'s growing and fitting go through it; so must
  anything new that sets `Bounds`. A canvas drag has its delta turned into the frame first.
- **Its points**: `Baked` works the turn into the anchors, `FromBaked` takes it back out. Edit
  Points shows, hit-tests and edits `PageEditorViewModel.PointShape`, the baked shape, so
  `ShapePointEditing` knows nothing about turns.
- **A group taken apart, or kept in My Assets** (which keeps only the children): `HandedDown`
  gives the group's turn to its children.
- **A group stretched unevenly** with turned children in it: each child's own width and height
  stretch as much as the group does along the way they point. Truly right would be a skew, which
  a box can't hold.

Resizing a *panel* scales its picture evenly, so turns simply stay.

## 4. Drawing

`ElementRenderer.Draw` turns the canvas and draws the unturned thing; `Hits` turns the point
the other way. The selection box and its handles are drawn the same way
(`PageCanvasDrawOperation.Turn`), and the inline text editor gets a matching render transform, so
turned text is typed turned.
