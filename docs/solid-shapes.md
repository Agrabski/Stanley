# 3D shapes

**Status: implemented** (issue #137). Flat drawings that look solid - "3D shapes" on screen,
*solids* in the code.

## 1. What the user gets

The Shapes menu (canvas top bar; Insert › 3D shape on the ribbon) has Box, Cylinder, Cone, Sphere,
Pyramid and Prism under the flat shapes. Drag one out, or click for a 25 mm one; Shift keeps its
sides equal. The inspector's **3D shape** section, for the selected one or the next, switches the
kind and - like a character's Front / Side - where it's **seen from**, in a grid of small pictures
laid out the way you'd move round it: from above on top, from the left on the left, straight on in
the middle. Fill, outline, layer, order, turning, resizing and copying are any shape's.

- One fill colours it all: the top lighter, the sides and the underside darker, round ones with a
  hard-edged comic shadow. With no fill (how the pen starts) it's just its lines, and see-through.
- Straight on, an unfilled box is a rectangle and a sphere a circle. That's what they look like
  from there, and it's useful next to the same thing at an angle.
- **Convert to shapes** leaves a group of ordinary shapes that looks the same. Ungroup it to edit
  points or colour one face. One undo step; there's no way back to angles but undo.

## 2. The model

`SolidElement(Id, Layer, Bounds, Shape, View, Style)`, `"kind": "solid"` in the file. Its faces are
**never stored**: `SolidShapes.Draw` (Stanley.ProjectModel/Geometry) works them out, so improving
the drawing improves old comics, and a change of angle is a one-word diff.

- `SolidShapes.Draw(kind, view, box)` is pure and fills the box exactly from every angle, at any
  proportions (tested). It returns the outline, the faces lighter or darker than the front, and
  the edges inside.
- **It isn't a projection of a 3D model.** The depth is a fraction of the box's *shorter* side, so a
  tower doesn't get a roof as stretched as it is. From a corner it's the plain way of drawing a
  cube (far edges parallel to near ones); from one side only, the far edge is drawn in a little,
  or two rectangles side by side would be all there is to see.
- Flat-sided ones share `Polyhedron`: corners on a front and a back rectangle, a face showing if its
  corners still run clockwise, an edge drawn if both its faces show, the rest being the outline. A
  new one is only a list of corners and faces in `Corners`. Round ones are drawn by hand.
- Round solids have three views, not nine (`SolidShapes.Views`). `View` keeps what was picked and
  `Shown` maps it, so box → cylinder → box comes back to the same angle.

## 3. Drawing

`SolidElements.Shapes` turns one into `ShapeElement`s, and both the renderer (drawing and hit
testing) and `SolidEditing.ToShapes` use it, so a converted solid can't look different. The order
matters:

1. the whole silhouette filled with the front's colour, the other faces over it - so no hairline of
   background shows between faces when there's no outline;
2. then the lines: the silhouette, and each inner edge **once**. Outlining face by face would draw
   shared edges twice (dashes run together) and stick mitred corners out past the silhouette.

The converted group keeps the solid's **id**, so a panel's hand-arranged `Stack` and group links
need nothing done.

## 4. The editor

- One tool, `PageEditorTool.Solid`, with `PageEditorViewModel.NewSolidKind` saying what it draws;
  the rest is in `PageEditorViewModel.Solids.cs`. `IsShapeContext` is true for solids too, which is
  what gives them the Shape section and tab; `HasSelectedShape` still means a flat one with points.
- `SolidPickers` (kinds and angles) is shared by the inspector and the ribbon's Shape tab;
  `SolidPicture` draws every icon from `SolidShapes` itself.
- The choices are rebuilt only when the kind or angle changes (`RaiseSolidChanged` has a key of its
  own): new buttons on every colour change would drop the one under the pointer.

## 5. Not done

- Any angle at all, dragged round. A real projection would be needed, and nine named views are
  easier to match between panels.
- How deep a box is, and which side the light comes from, are fixed.
