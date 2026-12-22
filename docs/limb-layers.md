# Limb layers — one arm in front, the other behind

**Status: implemented** (issue #22). A placed character can have an arm, a leg or its
head lifted out of it into a place of its own in the panel's stack, so a box lies
between its hands and two people's arms go round each other. Builds on
`docs/layers-panel.md`; read §3 there first.

## 1. The problem, from the user's side

Someone seen from the side holds a box: one hand has to be over it and the other under
it, but a character was one layer. In a hug, each one's arm has to be over the other's body.
Nobody should have to know about layers to get either.

## 2. Decisions

- **A lifted limb is one more token in `Panel.Stack`** - `c:<CharacterInstanceId>/rightArm`
  (`head`, `leftArm`, `rightArm`, `leftLeg`, `rightLeg`) - and nothing else. No field on the
  character says "my arm is lifted", so there's nothing to keep in step: deleting the
  character, turning it, posing it, or changing its body needs no code, and a limb the
  stack doesn't name is part of the body. Files that don't use it are unchanged; an older
  build skips the token and draws the arm on the body.
- **The character stays one thing.** Only what's in front of what is per limb. Selecting,
  moving, sizing, turning, posing, deleting and copying never see it.
- **Nothing changes until something lies between.** Lifting an arm into the place it had
  anyway draws the same pixels; the joint is a seam, not a cut.
- **Offered as "Behind / With body / In front"**, not as layers. Legs and the head are
  behind a checkbox: arms are what's nearly always wanted.

## 3. Taking a figure apart — `BodyFigure.Divided`

`StackItem.Part` (`BodyPart?`) is the limb; null is the character, or what's left of it.
`PanelStack.Division(order, index)` gives a character's pieces back to front, null standing
for the rest of the body, and null altogether for one in one piece.
`BodyFigure.Divided(division)` returns the figure with its layers in that order. Both rigs
say how through `BodyFigure.Parts` (`FigureParts`): which parts there are, where each joins
the body (`Joints`, seams as in `FigureLayer.Seams`), and for a side view - where the legs are
one shape with the torso - the same shapes sorted by leg (`SideLegs`).

- **The later of limb and body has the joint** among its seams. Limb in front: on the limb.
  Limb behind: on the torso, in `FigureLayer.Joints` *by part*, because such a seam is with
  that part alone - as a plain seam, a hand held behind the back rubbed out the hem of the
  shirt it was behind. A leg behind is a plain seam (that's how the front view always was).
- The far arm of a side or turned view gets none when it's behind: it always was, with the back's
  outline between them. (Turned, a pose that brings its hand in over the body puts it in front,
  its shoulder still tucked behind the torso: `docs/turned-view.md` §2. An arm lifted *in front* by hand
  comes whole, shoulder too, or it would end in mid-air on whatever's held to the chest.)
- A leg lifted *in front* of what's worn over it (trousers under a shirt) joins only what
  still shows of its own layer (`FigureRenderer.Showing`), or its top would have no outline.
- A body of separate pieces (`ModularBody.Separate`) has no joints, and a head is only a
  part where there's a torso to leave behind.

## 4. Drawing — `FigurePiece` and `between`

`PageRenderer.DrawPanels` draws each stack item; for a divided character it passes
`FigurePiece(Division, Part)`. The whole drawing is built once per division (it's in the
cache key), its items tagged by part, and each piece paints its own.

A seam leaves ink out, which is right only while the body shows there. So the page also
passes `between`: an action drawing whatever lies between limb and body. Where that covers
the joint, the outline left out is painted back, clipped to it (`SrcIn` layers) - a box over
the shoulder gets the arm's whole edge. With nothing between, `between` is null and none of
that runs. PDF export copes (a test and a look).

Stickers go with the part they're on (`StickerCovers.LayerOf`): sleeves, gloves, what a hand
holds. **What's drawn behind the whole body (`PartDepth.Back`: long back hair, a tail, wings)
stays with the body** even when the head is lifted.

## 5. Moving things — `PanelStackEditing`

- `PlaceLimb(panel, character, part, others, inFront)` - beyond all of `others` *and* its own
  body; `PlaceLimbNextTo` - right next to one thing. Both lift the limb if it isn't.
- `PutLimbBack` joins it on; when the order is then the usual one, `Stack` goes back to null.
- `Move`/`MoveTo` of the *character*: to front / to back takes every piece as a block; a step
  is past the next thing that isn't its own; a body never passes its own limbs (they're
  carried along). A *limb* moves freely.
- `Arranged` sets drawings' `ElementLayer` by **bodies** only: a box between body and arm is
  in front of the character.
- A new thing goes in front of a limb that reaches over its predecessor, so a new bubble
  isn't under a raised arm.
- Copies: `OrderAmong` / `CopiesStacked` keep the arrangement *among the copied things*
  (`Stack` on `CharacterClipping` and `SelectionClipping`), only when a limb is lifted. When
  not everything pasted (a character missing), it's dropped.

## 6. The UI

- **Canvas inspector › Character**, under Order: `LimbOrder`, a row per arm ("Near arm" /
  "Far arm"; from the front "Arm on the left / right", by where it is on the page) with
  Behind, With body, In front. The ribbon's Character tab opens the same control from
  Arrange › **Arms…**.
- What the buttons mean (`PageEditorViewModel.PutLimb`): in front of, or behind, its own body
  and everything it *touches* (sampled on a 40×40 grid). Bubbles stay over it. Behind leaves
  scenery alone (`IsScenery`: covers the whole limb, is bigger than the character, or is
  generated scenery or speed lines). The drawing's layer flag can't tell: **a drawn shape
  starts out behind the characters**, box to hold or not.
- **Right-click a limb, or its dot**: "Near arm in front of the shape" / "Far arm behind Ben",
  naming what it touches; a submenu when there are several; "Put the near arm back with the
  body". A dot is about its own limb even where another lies over it. (Right-clicking a hand's
  dot used to open the *panel's* menu.)
- **Layers pane**: a lifted limb is a row of its own, indented, named with its character,
  dragged and moved like any row; the arrow on it puts it back. It sits where it is in the
  stack, not under its character - that's the point of the list. Picking it selects the
  character on the page while the pane's buttons act on the limb
  (`LayersViewModel.PickedLimb`).

## 7. Limits and gotchas

- Whole limbs only: no hand apart from its arm, so fingers can't go round the far edge of a cup
  the forearm is behind.
- Near/far means the character's right/left arm. Turning a character from side to front keeps
  the same arm lifted.
- One limb has one place: it can't be over a thing at the hand and under it at the elbow.
- `PartOf`/`IsInFront` on `BodyFigure` only mean something once it's divided.
- Tests: `DividedFigureTests`, `LimbLayerRenderingTests`, `LimbLayersTests` (whose `Snapshot`
  writes a contact sheet with `STANLEY_UI_SNAPSHOTS` set), `LimbLayersUiTests`.
