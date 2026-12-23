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

`FigureTurn` (ProjectModel) has all the numbers and curves. Nothing is stored and hardly anything needs
art of its own (§3): everything is derived from the front view's figure and the front's art.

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
- **Its shoulder stays behind all the same** when only the forearm and hand are over the body and the
  elbow is out to the side - a hand on a hip (`FigureTurn.FarShoulderBehind`,
  `BodyFigure.IsFarShoulderBehind`). The arm is still one layer, in front: `CharacterRenderer.HiddenUpperArm`
  takes out of it, skin and clothes alike, what of the upper arm lies over the torso *as painted* (a
  jacket hides more than a bare chest) but none of the forearm, so clicks there find the body. That arm
  has no seam: the torso's edge runs across it, as when it hangs behind. With the elbow over the body
  too (arms folded) the whole arm has come round, and its shoulder with it.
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
  the trailing side (`ArtSource.FromBack`). Of an old whole hairstyle (slot `hair`) only the parts
  behind the head are: its front keeps its parting.
- **A sticker with its own `three-quarter.svg` is drawn as it is**, unwarped. That's the escape hatch
  for something that doesn't turn well. Import a file tagged `data-stanley-view="three-quarter"`,
  or put one in the sticker's folder. *Draw your own* with the stage turned opens the front, which
  the turned view follows, unless there's turned art to open (`StickerAsset.ViewToDraw`).
- **The library's Cap has turned art**, one per style: sliding a brim about can't make it stick out ahead
  or behind. Its seams and strap are the front's, slid as they would be; only the brims are drawn
  (a flat peak turned 35 degrees). A brimmed hat of one's own needs the same.
- **Views added to a library sticker reach the comics that wear it already**: an unmodified copy whose
  front is still the library's borrows a view it lacks (`StickerArtPieces.ShippedSince`). The comic's
  files don't change.

- **A hood that's up has an inside.** A face turned in it, or a big head on a thin neck (Chibi, Child),
  doesn't fill its opening. What's left shows the hood's own cloth, a quarter darker, painted behind
  the whole figure (`StickerArtPieces.Lining`): the hole in the hood's art that the middle of the head
  shows through, so any hood has it without art of its own, the copies in existing comics too, and
  it follows the hood's colour and fabric. It's painted where nothing else is, so it must not count as
  something the head or neck joins on to (`FigureItem.IsLining`), or the chin loses its line over it.
  Side on a hood's art has no such hole: its opening is ahead of it.

## 4. Poses

- `PosePresetDefinition` takes optional `Turned` goals. Without them the front's are used, which
  suit most; Walk, Run, Sit and Point have their own, close to the side view's.
- In a stride the near leg steps forwards, over the far one: the near hip is behind on the page. With hips
  close together for the legs' length nobody sees where they cross; short legs far apart (most shape
  characters, a chibi, a child) made an X. So where they would cross further than a quarter of the way
  down, `PosePresets.GoalsFor` has the far leg step forwards instead (`PoseGoals.OtherLegFirst`), as long
  a stride; the arms stay, clear of the body. Only presets do this: a kept pose, or a side-on stride of one's own turned
  partly, keeps the leg that was forwards in front, and may cross on such a body.
- `CharacterPosing.Turn`: a gallery preset becomes the same preset in the new view. A pose of one's
  own, to or from turned, goes through `TurnPartly`: every hand and foot keeps its height and its
  direction, nearer in where the body is narrower, elbows and knees keep their bend, a lean shows
  less than side on. (Front to side is still `Translate`.)
- `MirrorPose`: as from the front, but two legs or arms both reaching the same way go on doing so.
- **Dragging** works in figure space exactly as from the front: the turned figure's limbs are as long
  as the front's (only the shoulders and hips are closer in, and the arms hang straighter,
  `FigureTurn.ArmSpread`), so the solver needs nothing turned. What differs is which way a straight
  limb bends (`CharacterPosing.NaturalBend`, #188): knees forward, as the feet point; the near elbow
  back; the far elbow out ahead, as `PosePresets.Outward` has it. See "Bending at the elbow" in
  docs/character-authoring-poc.md before changing any of it.

## 5. Known limits

- The brim of a hat of one's own points at the reader still, only shifted, unless it has turned art (§3).
- Hair on the far side is a copy of the near side's, squeezed.
- Shapes with nothing but a front outline (a horn on one side) only get narrower.
- The nose is the front's: the head has no profile bump.
- Nothing about a cover or a print is the turned view's own: a sleeve's or trouser leg's hem (#189,
  docs/sticker-system.md §4.1) and the cost of dragging a print (#190, its §19.1) were reported on a turned
  character built from shapes, where they show most - thick limbs, and the drawing with the most pieces to
  build - but were the same from the front and on a slider body, and are fixed and tested for all of them.

## 6. Tests

`TurnedFigureTests` (ProjectModel) and `TurnedCharacterTests` (Rendering) each hold a fingerprint of
the **front and side** taken before this view existed. If one fails, a change meant for the turned
view leaked into the others; only change the number when those views are changed on purpose.

## 7. A head seen from another side than its body (#110)

`PoseData.HeadView` (`"headView": { "angle": "front" }`, plus `"flipped": true` when it looks back
the other way than the body faces) turns the head on its own: at the reader from a body side on, or
over a shoulder. It's left out of the file, and null, when the head goes with the body.

- **One question decides everything: whose view?** `BodyFigure.AngleOf(region)` and
  `IsMirrored(region)` answer with the head's for `BodyRegion.Head` and the body's for every other
  region. The renderer picks a sticker's art and its mapping by the region its slot is on, so hair,
  hats, glasses, ears, faces, blush and a **hood that's up** turn with the head, while a hood that's
  down, scarves, collars, clothes and the tail stay with the body. Ask these, never `figure.Angle`,
  in anything that draws or maps by view.
- **The joints don't move.** The neck, the tilt handle and every bone are the body's
  (`BodyRig.HeadAt` builds only the head's outline, with a nose bump side on), so poses, handles and
  limb layers need to know nothing about it.
- **A style with a side swaps its art when that's mirrored**: a cap's brim to the character's right wears
  the "left" art on a head looking back, where the left side is the near one
  (`StickerArtPieces.LookingBack`; variants named `left`/`right`, or ending so). A side-swept fringe
  likewise stays over the eye it's over.
- **Looking back mirrors only what's drawn side on** (`ArtSource.LookBack`). Front art on a partly
  turned head is turned the other way instead, so a parting or an eye patch stays on its own side.
  Text stays readable. Hair behind the head trails on the side it looks away from; with a side-on body
  and a head facing the reader, over the back.
- **It's where the head looks, not part of the pose**: turning the body, gallery poses, Reset and Flip
  keep it (Flip mirrors the whole figure, head included). Only Mirror on a front body turns it
  round. Pose recognition ignores it.
- **Bodies built from shapes**: a head's outline is one shape, so it's flipped when it looks back side
  on and otherwise only its face turns. One that is all head, or has none, has nothing to turn it
  against: `CharacterRig.CanTurnHead` is false, the choice isn't offered and a head view does nothing.
- **In the UI** directions are the page's (`HeadTurning`, `HeadDirection`), while the file's `flipped`
  is relative to the body. `HeadLook` is the one control: the inspector's Head row, and behind the
  ribbon's Head button; the right-click menu has the same six under Head.

- **A hood that's up lies on the body's shoulders, not the head's**: its front art is cut for shoulders
  seen from the front, so on a side-on body it's drawn in below the chin (`RegionMapping.Gather`,
  `FigureTurn.SideShouldersAt`), to about half as wide at the hem. That goes for any art worn as a hat
  that reaches below the chin; hair and beards hang free, so they keep their width.

Limits: a raised near arm can lie over a face that looks at the reader.

`HeadViewTests` and `HeadViewRenderingTests` pin that a head view the same as the body's draws exactly
what none does.
