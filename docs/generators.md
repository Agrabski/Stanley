# Generated scenery

**Status: implemented** - plants (issue #133).

## 1. What the user gets

Insert › Scenery is a gallery of things Stanley draws by itself. A click puts exactly the drawing
the tile shows in the selected panel, near its bottom, behind the characters, beside whatever
scenery stands there already; the tile then moves on to another one, so a few clicks make a wood of
different trees. Selected, it has a section in the inspector (the ribbon's Scenery tab): **Shuffle**
for a different one with the same settings, Kind, Fullness and its colours, each of which can be
left on Automatic for the shuffle to pick. Every change draws it again where it is.

It's an ordinary group of ordinary shapes. It moves, resizes, turns, copies, goes in My Assets and
sits in the Layers pane like any group, and Ungroup ("Take apart into shapes") is the escape hatch:
from then on it's shapes to edit by hand.

## 2. The model

`GroupElement.Recipe` (`GeneratorRecipe`: `PlantRecipe`, told apart by `"generator"`) says what the
group's children were drawn from; absent from the file for every other group. **The children are
the drawing.** Nothing is generated when a file is opened or a page is drawn: a comic looks the same
in a later version that draws trees differently, until somebody changes a setting. That also means:

- A group's children can't be edited without ungrouping it, which drops the recipe - so redrawing
  never loses hand edits. **Anything new that edits a shape inside a group must clear `Recipe`.**
- What My Assets keeps is the children (`ObjectGroup`), so a tree put back from there is a plain
  group with no settings. The one on the page it was kept from still has its own.
- Grouped with other things it's a child of that group: its settings are back when the outer group
  is taken apart.

`Color` / `Accent` are null for Automatic. `GeneratorNames` says what they colour in each kind.

## 3. The engine (Stanley.Editing/Generators)

- `Generators` is the public side: `SizeOf`, `Create` (into a box), `Place` (into a panel),
  `Change`, `Shuffle`, `ColorsOf`. Pure functions.
- `SeededDice` is all the chance there is: a hand-rolled hash of (seed, part, index), never
  `System.Random`. Ask for a number by what it's for (`dice.At(part, index)`) rather than by taking
  the next one, so another branch or window doesn't reshuffle everything after it. The part numbers
  are only names within one drawing; reusing one ties two things together.
- `Sketch` is the paper: pieces back to front, in units where a tree is about 100 tall, standing on
  y = 0. `ToShapes` fits it into a box on the page, rounded to 0.01 mm. Child ids follow from the
  group's (`<group>_<n>`), so a redraw's diff is only what changed.
- `Outline` is the pen (`Line`, `Bow`, `Curve`, `Arc`, or `Through` a list of points).
- `Foliage` turns overlapping discs into one scalloped ring, and its shaded side: the leaves less
  the same leaves moved towards the light.
- `PlantSketcher` has one method per kind, plus `Size` and `Palette`.

**Size never depends on the seed**, only on the settings. That's what lets `Change` keep the box
exactly for a shuffle, and grow or shrink it (from the middle of its foot, keeping any stretch the
user gave it) for a setting that makes the thing itself bigger. `ToShapes` stretches what was drawn
to that size, so a drawing must come out near it by itself - a test holds every kind to it over a
few hundred seeds.

**Lines**: `Sketch.PenMm` - a character's 0.45 mm for something 60 mm tall, finer when small and
bolder when big. `ElementEditing.Resize` sends a group with a recipe to `Generators.Resize`, which
rescales the pen along with the points (other shapes keep theirs) and, unlike for other groups,
lets pieces go under 1 mm - a berry shouldn't stop a bush getting smaller.

**Shade** is one see-through dark blue (`Sketch.Shade`), light a see-through white. Laid over the
inked shape, shade can share its outline exactly: the ink under it stays black and any colour
under it works, including one changed by hand later.

A bare tree's boughs are one outline, walked up one side of every branch and down the other. Boughs
that cross make a tangle, so a dozen trees are tried and the one with fewest crossings drawn.

## 4. Adding a kind

Add it to the enum (names go in files - never rename one), then `Size`, `Palette` and a drawing
method in the sketcher, and its names in `GeneratorNames`. The galleries, the inspector and most of
`GeneratorsTests` pick it up from the enum. Then **look at it**: draw a sheet of eight seeds by four
settings, small and large. Keep it to a few dozen shapes and under about 250 points - an indented
JSON point is 16 lines. The drawings are original; don't port or trace anybody's.
