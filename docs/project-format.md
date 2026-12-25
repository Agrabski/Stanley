# Project format version — which Stanley a comic needs

**Status: implemented.** A comic's folder says which version of the project format
it needs, and a Stanley that meets a later one than its own opens the comic to look
at but writes nothing to it. This covers the version number itself, when it is
written, what every writer checks, and what the GUI and the CLI do with a comic
from a newer Stanley. It doesn't cover what's *in* the format
(`docs/character-and-project-plan.md` and the docs of each feature) or `.stpack`
share files, which have their own number (`AssetShareFile.Format`,
`docs/asset-packs.md` §10.3). See `CLAUDE.md` for the project's overall priorities.

## 1. The problem

Stanley ships a Stable and a Nightly channel, and a comic lives in a git repository
several people share - so an older Stanley regularly meets a comic a newer one
wrote. Reading it is half fine and half not (§2), but *saving* it is always wrong:
a save rewrites every panel, page and character of the open issue from what this
build read, so whatever it didn't know is gone, with no message, in a diff nobody
reads line by line.

## 2. What an older build does with what it doesn't know

Checked by `ProjectFormatTests` (the last two tests), so this section stays true:

- **An unknown property is skipped on reading and so dropped on writing.** The
  source-generated `StanleyJsonContext` has no `UnmappedMemberHandling` and no type
  keeps extension data, which is System.Text.Json's default: ignore. The file reads
  as if the property weren't there, and `ProjectJson.Write` writes only what the
  type has.
- **An unknown enum value fails the whole file** with a `JsonException`
  (`CamelCaseEnumConverter` is a `JsonStringEnumConverter`), as does an unknown
  `kind` of a polymorphic type (a new kind of panel element).

Preserving unknown fields through a round trip (`[JsonExtensionData]` on every
type, in sorted position, through every `with` copy in the editors) was not
attempted: the version gate is the protection.

## 3. The version

- **`ProjectFormat`** (`Stanley.ProjectModel/ProjectFormat.cs`) is the whole policy:
  `Changes` is the list of versions with a line each on what it brought,
  `Current` is the last one's number, `First` is 1.
- **It's stored in the manifest only**: `stanley.json`'s `formatVersion`
  (`SeriesManifest.FormatVersion`). One number for the whole comic - issues, pages,
  panels, characters, `objects/`, the title page - because one save touches most of
  them and they're only ever read together.
- **Absent means 1.** No comic from before versions existed changes on disk, and
  while `Current` is 1 nothing writes the property at all (`ProjectFormat.Stamp` is
  null), so today's comics and today's older builds are untouched by this.
- **`ProjectFormat.ReadVersion`** reads just that one property with `JsonDocument`,
  not through `SeriesManifest` - a later version may have changed the manifest past
  what this build can deserialize. A version that isn't a whole number from 1 up is
  a damaged manifest (`JsonException`).

### 3.1 When to raise it

Add a line to `ProjectFormat.Changes` - that *is* raising it - in the same change
that makes Stanley save something **an older build would lose or misread if it
saved the comic again**: a new property anywhere in the project files, a new value
of an enum, a new kind of element, a new file or folder that a save prunes or that
other files point into. Don't for a change older builds are unaffected by (a new
CLI command, a rendering fix, a file older builds never read or delete). Then add a
row to the table in §6.

### 3.2 When it's written: always on save

`ProjectRepository.SaveManifest` stamps `ProjectFormat.Stamp` on whatever manifest
it's given, and every save of a comic (`ComicProject.Save` → `WritePages`) writes
the manifest. So **a comic becomes the newest version the first time a newer
Stanley saves it**, whether or not it uses anything new; just opening it changes
nothing.

The alternative - raise it only when the comic really uses something newer - was
rejected. It needs a detector per feature, over every file of every issue (a save
only has one issue loaded), kept right forever; one detector forgotten or wrong and
the gate is silently open again, which is the failure this exists to prevent.
Always-on-save can't be got wrong. Its price is that a comic follows the newest
Stanley anyone on it saves with: a Nightly user's save locks Stable users out of
editing (not out of looking, §5) until the next Stable. That is said plainly to the
user who's locked out, and it's the cheaper mistake - their work is intact.

It's never lowered: a build can only save a comic of its own version or older, and
then it stamps its own.

## 4. Nothing writes to a later version's comic

The gate is in the lowest layer, so no caller has to remember it:

- **`ProjectRepository.EnsureWritable()`** throws `NewerProjectFormatException`
  (an `IOException`, so every existing "couldn't save" path already catches and
  shows it) when the manifest on disk is from a later version. **Every public
  `Save…`/`Delete…` method calls it first** - a reflection test
  (`Every_public_method_that_writes_or_deletes_checks_the_version_first`) fails
  for one that's added without it. A folder with no manifest yet is writable.
- The answer is remembered per `ProjectRepository` instance, and `ComicProject`
  makes a new one for each save - so **a comic that became newer while it was open**
  (a `git pull` under a running Stanley) is caught on the next save too.
- `ProjectRepository.Initialize` is the one exception: `stanley init --force` and a
  recovery snapshot start a folder afresh, whatever was there.
- **`ComicProject.NeedsNewerStanley`** is set by `Open` (and carried through
  `OpenRecovered`); `Save`, `SaveAs`, `NewIssue` and `DeleteIssue` throw before
  touching anything. `SaveAs` also checks the comic's folder on disk before copying
  it, so no half-made copy is left behind. Save As is refused rather than offered as
  a way out: the copy would be the newer comic's other issues as they are plus this
  build's lossy reading of the open one, still claiming the newer version.
- **A newer comic this build can't read at all** (§2's second bullet) fails `Open`
  with `NewerProjectFormatException` and `ProjectFormat.UnreadableNewerMessage`
  rather than whichever JSON error tripped it - only when the version says newer;
  an ordinary damaged file keeps its own error.

## 5. What the user sees

The exact version of Stanley needed isn't knowable from a format number, so the
wording is always "made with a newer Stanley … update Stanley".

- **GUI** (`MainWindowViewModel`; every way in - File › Open, a recent comic, the
  issue switcher, recovered work - goes through `Load`): the comic opens, to be
  looked at and exported. A bordered note at the bottom of the window
  (`NewerStanleyNotice` in `MainWindow.axaml`, outside both layouts' chrome so it's
  in both) stays for as long as the comic is open, the caption reads "… - needs a
  newer Stanley" in both layouts' title area and File › Info's Status, and the
  message line says it once in red. `NeedsNewerStanley` then turns off: Save and
  Save As (`RefuseToWrite` - the File view opens on the reason, no dialog is shown),
  AutoSave (the switch stays off and its tooltip says why; the user's AutoSave
  preference isn't changed), the crash-recovery snapshot (it would be this build's
  lossy reading, offered back later as if it were the comic), New issue and Delete
  issue. Editing itself isn't blocked - that would mean disabling every tool - so
  changes can be made and are asked about on leaving, where only Don't Save works.
- **CLI** (`IssueCommand`): `issue add` and `issue remove` refuse with a message on
  stderr and exit code 1, before reading anything else; `issue list` lists, with a
  warning on stderr; `init` is unaffected (`--force` replaces the comic). The
  `assets` commands work on My Assets and `.stpack` files, not on a comic.

## 6. Versions

| Version | What it brought |
|---|---|
| 1 | The format as it was when versions began; a comic that names none. |
| 2 | Bubble styles radio, caption, burst and wobbly with their tails, a bubble's fill and join, stressed words (`emphasis`), bent lettering, panel shapes (rounded, ellipse, diamond, hexagon, burst, slanted, custom) and the `fonts/` folder. |

## 7. Not covered, and gotchas

- **Builds from before this** know no version and will still save over a newer
  comic. Nothing can be done about them from here; it's why the first real bump
  should wait until this has been in a Stable release.
- **My Assets** (`Documents/Stanley/My Assets`) has no version of its own. Its files
  are the same types, so a newer Stanley's kept character read and written by an
  older one has the same problem; it's per-user, not shared through git, which
  makes it rarer (two channels installed side by side).
- A new writer on `ProjectRepository` that isn't named `Save…` or `Delete…` escapes
  the reflection test: name it so, or add `EnsureWritable()` by hand.
- Tests fake a newer comic by putting `"formatVersion": 99` into its `stanley.json`
  (`MakeNewer` in `ProjectFormatTests`, `ComicProjectTests`, `NewerComicTests`).
