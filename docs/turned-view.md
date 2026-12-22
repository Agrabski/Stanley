# The turned (three-quarter) view

A character partly turned away, between the front and the side: both eyes show, the face has
moved to the side it looks to, the far arm is half hidden (#140). Users see **Turned**; code and
files say `ViewAngle.ThreeQuarter` / `"viewAngle": "threeQuarter"`, which the format always had.

## 1. Where it is

- **Canvas layout**: the inspector's Character section, View: **Front / Turned / Side**, with **Face
  the other way** under it. Also Q (beside F and S), and right-click › Turned view. The body
  editor's bar and status bar have the same three.
- **Ribbon**: Character › View and the Body and Shapes tabs' View group.
- It faces the page's right; mirrored it faces left, as the side view does. There's no second value
  for the other way. New characters still start from the front.
- A turned character stays turned when it's given a pose from the gallery
  (`PosePresetDefinition.ViewFor`); the gallery previews that.

## 2. It's the front, turned - not a third drawing

`FigureTurn` (ProjectModel) has all the numbers and curves. Nothing is stored and nothing needs
art: everything is derived from the front view's figure and the front's art.

- **The body** (`BodyRig.BuildFront(turned: true)`): same heights as the front. Each row of the
  torso is a slab as wide as the front's and as deep as the side view's, turned 40°
  (`FigureTurn.Row`), so a belly shows on the side it faces. Shoulders and legs are closer in, both
  feet point to +x, the head sits a little forward.
- **Shapes** (`ModularRig`): there's no depth to go by, so the torso is just narrower
  (`TurnedWidth`; `WidthShown` turns a width drawn or dragged in this view back into the shape's own).
  A creature standing on its hands is up to 2% taller, since the arms hang straighter.
- **Skeleton overrides**: a three-quarter layout if the file has one, else the front's, scaled in.
- **The far arm** is the lowest layer, behind the body, *unless its hand is brought in over the
  body or head* (`FigureTurn.FarArmInFront`): folded arms and hands on hips need it in front.
  It's worked out from the pose, like the rest; the limb layers (docs/limb-layers.md) overrule it.
  `BodyFigure.UsualOrder` / `IsFarArmBehind` say which it is. Behind, it joins nothing: the back's
  outline runs between it and the body, as side on. Its area must stay out of the masks later
  layers' outlines are cut by (`FigureRenderer`), or the torso loses its line where the sleeve passes.
- The character's right is the near side, so limbs are called near and far (`BodyParts.Label`).

## 3. What's worn

Covers follow the figure as ever. Art drawn for the front goes through the front template, then is
slid sideways across the head or torso (`ArtSource`, `RegionMapping.Warp`, `FigureTurn.Across`):
the middle moves by the push, the outline hardly at all, so what's on the far side is squeezed and
what's on the near side stretched. How big a push depends on what it is:

| | Push |
|---|---|
| Face slots | `FacePush`, and 0.9 as wide (`FaceWidth`) |
| Hair | the same at the face, none at the crown (`FacePushAt`) |
| Hair behind the head | a little the other way (`BehindHead`) |
| Hats | `HatPush`; ears less than hair |
| Torso art, prints | `ChestPush` |

- Pinned vector art on the head or torso goes through the same slide; a PNG or typed text can't
  bend, so it gets one squeeze for its middle.
- **A tail, and a hair piece that hangs behind and to one side** (a ponytail, a braid), is flipped to
  the trailing side (`ArtSource.FromBack`).
- **A sticker with its own `three-quarter.svg` is drawn as it is**, unwarped. That's the escape hatch
  for something that doesn't turn well. Import a file tagged `data-stanley-view="three-quarter"`,
  or put one in the sticker's folder. *Draw your own* with the stage turned opens the front, which
  the turned view follows, unless there's turned art to open (`StickerAsset.ViewToDraw`).

## 4. Poses

- `PosePresetDefinition` takes optional `Turned` goals. Without them the front's are used, which
  suit most; Walk, Run, Sit and Point have their own, close to the side view's.
- `CharacterPosing.Turn`: a gallery preset becomes the same preset in the new view. A pose of one's
  own, to or from turned, goes through `TurnPartly`: every hand and foot keeps its height and its
  direction, nearer in where the body is narrower, elbows and knees keep their bend, a lean shows
  less than side on. (Front to side is still `Translate`.)
- `MirrorPose`: as from the front, but two legs or arms both reaching the same way go on doing so.

## 5. Known limits

- A cap's brim points at the reader still, only shifted; it needs turned art to stick out ahead.
- Hair on the far side is a copy of the near side's, squeezed. An old whole hairstyle with a ponytail
  keeps it where the front has it.
- Shapes with nothing but a front outline (a horn on one side) only get narrower.
- The nose is the front's: the head has no profile bump.

## 6. Tests

`TurnedFigureTests` (ProjectModel) and `TurnedCharacterTests` (Rendering) each hold a fingerprint of
the **front and side** taken before this view existed. If one fails, a change meant for the turned
view leaked into the others; only change the number when those views are changed on purpose.
