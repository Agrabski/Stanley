# Generated scenery

**Status: implemented** - plants (issue #133) and buildings (#135).

## 1. What the user gets

Insert › Scenery is a gallery of things Stanley draws by itself. A click puts exactly the drawing
the tile shows in the selected panel, near its bottom, behind the characters, beside whatever
scenery stands there already; the tile then moves on to another one, so a few clicks make a wood of
different trees or a street of different houses. Selected, it has a section in the inspector (the ribbon's Scenery tab): **Shuffle**
for a different one with the same settings, Kind, its colours, and Fullness for a plant or Floors, Width,
Roof, Walls and Windows for a building - the last three picked from tiles showing this very building
with each. A colour can be left on Automatic for the shuffle to pick. Every change draws it again where it is.

It's an ordinary group of ordinary shapes. It moves, resizes, turns, copies, goes in My Assets and
sits in the Layers pane like any group, and Ungroup ("Take apart into shapes") is the escape hatch:
from then on it's shapes to edit by hand.

## 2. The model

`GroupElement.Recipe` (`GeneratorRecipe`: `PlantRecipe` or `BuildingRecipe`, told apart by `"generator"`) says what the
group's children were drawn from; absent from the file for every other group. **The children are
the drawing.** Nothing is generated when a file is opened or a page is drawn: a comic looks the same
in a later version that draws trees differently, until somebody changes a setting. That also means:

- A group's children can't be edited without ungrouping it, which drops the recipe - so redrawing
  never loses hand edits. **Anything new that edits a shape inside a group must clear `Recipe`.**
- My Assets keeps the recipe with the children (`ObjectGroup.Recipe`, absent for a drawn group), so a
  tree put back from there still has its settings. One kept before that was so comes back as a plain group.
- Grouped with other things it's a child of that group: its settings are back when the outer group
  is taken apart.

`Color` / `Accent` are null for Automatic. `GeneratorNames` says what they colour in each kind.

A `BuildingRecipe` may ask for what its kind can't have (a hand-edited file, a kind just changed):
`Generators.Fitting` brings it to the nearest, and size, palette and drawing all go through it.
`Generators.Building` is a building as they come, everything picked by the seed - what the gallery
offers; Shuffle by contrast changes only the seed. The settings its look doesn't use are kept
(a skyscraper's walls), for when it becomes a house again.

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
- `BuildingSketcher` lays out floors and bays (`Plan`) and puts the same parts together for every
  kind but the skyscraper. Loose bricks and stones only go where `_taken` says nothing else is.

**Size never depends on the seed**, only on the settings. That's what lets `Change` keep the box
exactly for a shuffle, and grow or shrink it (from the middle of its foot, keeping any stretch the
user gave it) for a setting that makes the thing itself bigger. `ToShapes` stretches what was drawn
to that size, so a drawing must come out near it by itself - a test holds every kind to it over a
few hundred seeds.

Another *kind* can be far bigger, so `Change` can be told to keep it within the panel; sliders don't
do that, or dragging Floors up and back would leave a smaller building than it began with.

**Few shapes**: a window's glazing bars are spurs in its own outline (out and back along the same
line), a roof's tiles and a skyscraper's grid one zigzag line whose turns run along the edges, a
big block's shutters one shape per floor. The largest of all, eight floors by five, is about 100
shapes and 370 KB of JSON; a typical house 45 shapes.

**Lines**: `Sketch.PenMm` - a character's 0.45 mm for something 60 mm tall, finer when small and
bolder when big. `ElementEditing.Resize` sends a group with a recipe to `Generators.Resize`, which
rescales the pen along with the points (other shapes keep theirs) and, unlike for other groups,
lets pieces go under 1 mm - a berry shouldn't stop a bush getting smaller.

**Shade** is one see-through dark blue (`Sketch.Shade`), light a see-through white. Laid over the
inked shape, shade can share its outline exactly: the ink under it stays black and any colour
under it works, including one changed by hand later.

A bare tree's boughs are one outline, walked up one side of every branch and down the other. Boughs
that cross make a tangle, so a dozen trees are tried and the one with fewest crossings drawn.

## 4. In the view model

`PageEditorViewModel.Generators.cs` serves both layouts (`ScenerySection`, `SceneryRibbonTab`);
`SetRecipe` is the one way a setting gets to the page. The Floors and Width sliders' ends depend on
the building, and **an Avalonia slider whose ends pass its old value writes the squeezed value
back**, which edited whatever was just selected - `ShowBuildingSize` widens the ends, moves the
value, then closes them in. Do the same for any other slider with changing ends.

## 5. Adding a kind

Add it to the enum (names go in files - never rename one), then (for a building also `Floors`,
`Bays`, `RoofsFor`, `Typical` and `PlanOf`) `Size`, `Palette` and a drawing
method in the sketcher, and its names in `GeneratorNames`. The galleries, the inspector and most of
`GeneratorsTests` pick it up from the enum. Then **look at it**: draw a sheet of eight seeds by four
settings, small and large. Keep it to a few dozen shapes and under about 250 points - an indented
JSON point is 16 lines. The drawings are original; don't port or trace anybody's.
