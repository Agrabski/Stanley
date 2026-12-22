# Faces and limbs of no character

A sun with a face (#63), a cupboard with eyes (#82), a tyre with arms and legs (#83): the parts of
a character, put on anything.

- **Insert ▾ › Faces and limbs** (canvas layout; Insert › Faces, limbs on the ribbon) offers whole
  faces, single features, an arm, a leg, and hands, feet, heads and bodies as shapes.
- With a shape, picture or group selected, what's picked goes **on it**: a face in its middle, sized to it,
  an arm at its right side and the next at its left, legs under it, all in its layer. Whatever is
  inserted next goes there too (`PageEditorViewModel._lastPlaced`), so nobody has to go back and select it.
- The inspector's Face section picks the expression (presets and "Mix your own", as for a character), each
  feature's design or none, the eyes' distance, one eye, colours. The Limb section picks the
  hand or foot, style, skin, outline and sizes. A limb is bent on the page by its green dots.

## 1. Why elements, not a character with parts hidden

The other way was a `CharacterInstance` showing only some of its parts. Elements won:

- Moving, resizing by any edge, turning, layers, groups, copy, Alt+drag, My Assets: elements have
  them all already. Characters **can't be grouped with shapes**, are sized about their feet
  and stand on a ground point - none of which means anything for a mouth.
- A character has to be **made** first: it would show up in the Characters pane and in
  `characters/`, and need a body editor that edits only a mouth.
- What a character would have given - drawing and posing - is shared anyway: a face is painted by
  `FigureRenderer`, a limb by `ModularRig`. Neither is drawn twice.

The cost is that a loose face can wear only the **library's** designs, not one drawn by the user for a
character (see §5).

## 2. Faces: `FaceElement`

`kind: "face"`. `Features` maps a face slot to a design's name in the sticker library
(`"eyes": "round"`); which slots are there decides everything: the frame, the mixer's rows, the name in the
Layers pane. The library is embedded in the app, so nothing is copied into the comic; an unknown
name (a newer version's) draws the slot's first design and keeps the name. `Expression`, `Colors`,
`EyeSpacing`, `OneEye` and `Flipped` are absent when default.

- **Drawing** (`FaceRenderer`): builds a `FigureDrawing` of a plain stand-in wearing the features on the
  template body, where template units are figure units times 1000, and paints only the items with an `Owner` -
  the skin has none. So blush, tongue, eyelids and every variant come out as on a character, for free. Built
  drawings are cached by look. This is why Stanley.Rendering references Stanley.StickerLibrary.
- **The box** holds a fixed part of a face per feature (`FaceFrames`, template units), **not the measured ink**:
  otherwise a grin would resize the element. `Every_feature_design_fits_its_frame_in_every_expression`
  checks the library against it - a new design that sticks out needs a bigger frame, but that moves
  faces in existing comics, so prefer changing the art. The widest grin's corners, a
  blush and a tongue may stick out.
- **Changing features or the eyes' distance changes the frame**, so `FaceEditing.Reframed` resizes `Bounds` to keep
  what's left exactly where it was (turned and flipped faces included). Never change `Features`,
  `EyeSpacing` or `OneEye` with a bare `with`.
- A corner drag keeps the shape, an edge drag stretches (a wide face for a bus).
- One eye borrows the split-eyes machinery (docs/sticker-system.md §21): it's worn on one `Side` with no
  spacing, which centres it. Its expression and colour are stored under plain `"eyes"` and copied to the
  sided keys only for drawing.

## 3. Arms and legs: `LimbElement`

`kind: "limb"`. Three joints on the page (`Root`, `Joint`, `Tip`) and a `LimbForm` (a `LimbModule` in
millimetres) - unlike a character's pose there are no angles, as there's no body to measure them from.
`ModularRig.FreeLimb` draws it with the same code as a shape character's limbs (docs/shape-characters.md), so a
new limb style shows up here too.

- The hand or foot always turns with the lower bone (a character's foot stays flat on the floor; here
  there's no floor). A Stick is a thin tube, since a character's stick width means nothing in millimetres.
- **Posing** (`LimbEditing`): the hand reaches (`Reach`, two-bone IK, elbow on the side it was), the elbow
  swings the whole limb (`Swing`), bones keep their lengths - as `CharacterPosing` does. Drags always start from
  `Committed`, or the elbow's side could flip on the way.
- `Bounds` is computed from the joints, so changing anything moves the centre a `Rotation` turns about. Everything
  that changes a joint or a size goes `Baked` → edit → `FromBaked`, which keeps the rest where it's seen.
- Resizing is always in proportion, thickness and hand included; the outline's weight stays.
- Fill and Outline are the ordinary Shape Fill and Shape Outline (`ShapeStyleTarget.Limb`), so Home's work too.
  The last colours used are what the next limb, hand or foot gets.

A hand, foot, head or body on its own is a plain `ShapeElement` made from the shape library: it needs no posing, and
this way its points can be edited.

## 4. The UI's one tile

Every gallery here is an `ElementGallery` of `ElementChoice`s: a name, an element to draw (`ElementPreview`) and the
command a click runs. The lists are built when first asked for and rebuilt only when the face or limb changes in a way
they show (`RaiseBodyPartsChanged`) - not while it's being moved.

## 5. Not there

- Faces are from the front only; library designs only, not ones drawn for a character.
- A limb isn't attached to what it's put on: group them to move them together. In a group it can't be bent until
  the group is taken apart.
- No clothes on a loose limb, no fingers, and no turning the hand on its wrist.
