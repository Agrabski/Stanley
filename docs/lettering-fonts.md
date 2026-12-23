# Lettering fonts - the ones Stanley ships, and a comic's own

**Status: implemented.** Bundled comic fonts, the font box's headings, and fonts kept with the
comic. Not done: sharing fonts in `.stpack` files, a comic-font default for new bubbles (§6).

## 1. What the user gets

- The font box (Home/Bubble/Text tabs' Font group; the inspector's Lettering rows) lists fonts
  under three headings, each name in its own face:
  **Comes with Stanley** (Inter, the default, then seven comic fonts, each noted with what it's
  for: dialogue, handwriting, shouting, sound effects, titles, typewriter, horror),
  **In this comic** (only when the comic carries some) and **On this computer**.
- A comic lettered in a font from the computer **takes a copy of the font with it**: on save the
  font's files go into the comic's `fonts/` folder, with a green note the first time. Cloned or
  copied to a computer without the font, the comic letters the same.
- A font whose maker forbids copies isn't copied, and a red note says why, once a session. A
  comic that wants a font that's nowhere (not bundled, not in `fonts/`, not installed) says
  which when it's opened; it's drawn in Inter and the name is kept, as before.

Nothing to configure: no dialog, no option.

## 2. The bundled fonts (`Stanley.Rendering/Fonts/`, `BundledFonts`)

| Family | For | Licence | Faces |
| --- | --- | --- | --- |
| Comic Neue | dialogue | OFL-1.1 | regular, bold, italic, bold italic |
| Patrick Hand | handwriting | OFL-1.1 | regular |
| Bangers | shouting | OFL-1.1 | regular |
| Luckiest Guy | sound effects | Apache-2.0 | regular |
| Anton | titles | OFL-1.1 | regular |
| Special Elite | typewriter | Apache-2.0 | regular |
| Butcherman | horror | OFL-1.1 | regular |

Inter (the default) still comes from the Avalonia.Fonts.Inter package, not from here.

- The files are the unmodified `.ttf`s from `github.com/google/fonts` (`ofl/<name>/`,
  `apache/<name>/`), each in its own folder **beside the licence text that came with it**
  (`OFL.txt` / `LICENSE.txt`). Both are embedded in Stanley.Rendering as
  `Stanley.Fonts/<Folder>/<File>`; `THIRD-PARTY-NOTICES.md` at the repo root lists them.
- **Rules for adding one** (`BundledFontsTests` holds them): SIL OFL 1.1 or Apache-2.0 only;
  its licence file beside it; **every face must have the whole Polish alphabet**
  (ą ć ę ł ń ó ś ź ż and capitals - the users are Polish); the font's own family name must be
  the `BundledFonts.Family.Name`. Add the folder, one line in `BundledFonts.Families`, a row
  here and in the notices file. Don't rename or edit a font file: several have a Reserved Font
  Name, which the OFL only lets an unmodified copy keep.
- Dropped for lacking Polish letters: Creepster, Permanent Marker, Bowlby One, Lilita One.
  Butcherman stands in for Creepster.
- The one-weight display fonts have no bold or italic: `Lettering.Font` fakes them (embolden,
  skew), as it does for any such font. Whether the inline editor's bold of such a font matches
  the page's exactly hasn't been compared.

## 3. Fonts kept with the comic

```
MyComic/
  fonts/
    Wild Words/                 # the family name the bubbles and texts store
      Wild Words-Regular.ttf    # <family>-<Regular|Bold|Italic|BoldItalic>.<ttf|otf|ttc>
      Wild Words-Bold.ttf
```

- **Model**: nothing new in any JSON file. A bubble's / text's / print's `FontFamily` is still
  just a name; the folder is named after it (`FontFiles.SafeName` - the name, minus the few
  characters a file system won't take), so there's no index to merge.
- **Save** (`ComicProject.Save` → `ComicFonts.Keep`): the families the open issue's pages, the
  title page, the characters' prints and the kept groups are lettered in (`LetteringUse`), minus
  the bundled ones and the ones with a folder already, are looked up on the computer
  (`FontFiles.Installed`: the regular, bold, italic and bold-italic faces' files, each once, read
  through `SKTypeface.OpenStream`) and written by `ProjectRepository.SaveFont`. Each family is
  looked into once per `ComicProject` and folder, so AutoSave costs nothing after the first time.
- **Permission** (`FontFiles.Permission`): the OS/2 table's `fsType`. *Installable* (0) and
  *Editable* (0x8) fonts are copied. *Restricted* (0x2), *Preview & Print*-only (0x4 - copies
  only in finished documents, which a comic's source isn't) and *Bitmap only* (0x200) are not;
  where a font sets several of the first three, the least restrictive counts, as the OpenType
  specification says. The strictest face decides for the family. This is the font's own
  statement, not legal advice about its EULA - which is why the user is told, not asked.
- **Open** (`MainWindowViewModel.Load` → `ComicFonts.Use`, before anything is drawn):
  `ProjectRepository.LoadFonts` → `FontFiles.Faces` (every face of a file, a `.ttc`'s too) →
  `Lettering.SetComicFaces`, replacing the last comic's. A face answers to the name it gives
  itself and, when no face in the folder is called what the folder is, to the folder's name too
  (a font picked under an alias). `Use` returns the families that are still unavailable.
- **Lookup order** in `Lettering`: bundled, the comic's, the computer's. The comic's copy wins
  over an installed one, so a newer version of the font on one computer can't reflow the page.
- **Avalonia's text** (the inline editor, the font box's previews) has its own font manager:
  `LetteringFontCollection` feeds it bytes - one collection for the bundled fonts
  (`fonts:Stanley#Comic Neue`), one per set of comic font files (`fonts:StanleyComic<hash>#…`,
  shared by every comic or issue with the same files, and **never removed** - §6).
  `LetteringFonts.AvaloniaFamily` is the one place that maps a comic's family name to an
  Avalonia `FontFamily`; Avalonia knows a comic's font only by the font's own name. It hands
  out a family from our collections only after `FontManager.TryGetGlyphTypeface` has made a
  typeface for it (`Shown`), and Inter otherwise.
- **Never deleted**: only the open issue is looked at, and another issue may use the font. To
  drop one from a comic, delete its folder.
- **Git**: a new project's `.gitattributes` marks `*.ttf`, `*.otf`, `*.ttc` as `binary` and
  deliberately **not** LFS (pictures are): fonts are small and never change, and a clone made
  without git-lfs would get pointer files and letter in the wrong font. An existing comic's
  `.gitattributes` isn't touched.

## 4. Telling the user (`ComicFonts.TakeNotes`, `MainWindowViewModel.Fonts.cs`)

Through `ShowNotice` / `ShowProblem`, never a dialog: an AutoSave must not pop anything up.
Each thing is said once per session per font (`ComicFonts.Told`), so neither AutoSave nor
switching issues repeats it. A problem replaces the message line; good news joins a "Saved
to …" or fills an empty line, and never covers a problem. The title bar is short, so a message
starts with the font's name; its tooltip has the whole of it.

## 5. Without Avalonia (the CLI, exports)

- `Stanley.Rendering.BundledFonts.Register()` - SkiaSharp only; registers the seven comic
  fonts with `Lettering`. Not Inter.
- `Stanley.Editors.LetteringFonts.Install()` - Inter as the default **and** the seven; doesn't
  start Avalonia (it only reads Inter's bytes out of the package's assembly). This is the one a
  command that draws pages should call (`AssetsCommand` already does).
- `Stanley.Editors.ComicFonts.Use(project)` - then the comic's own `fonts/`; returns the
  missing families, for a command to warn about. Safe with no Avalonia application running.

## 6. Gotchas and what's left

- **Never `RemoveFontCollection`, and never give Avalonia an unproved `fonts:` family.** For a
  family in a keyed collection Avalonia doesn't fall back: `Typeface.GlyphTypeface` throws
  "Could not create glyphTypeface" out of the layout or render pass of whatever `TextBlock`
  shows it, and every later pass in the process fails with it. The first version removed the
  last comic's collection when the next comic loaded, while a font box's previews (and, in the
  tests, earlier windows nobody closed) were still set in it - 141 headless tests fell over
  after the first one that opened a comic with fonts. Hence the collections kept for the
  process's life and `Shown`. The font box's rows (`Choices`, `BoxItems`) are rebuilt on every
  `ComicFonts.Use`, also for a comic with no fonts.
- Headless tests share one process and never close their windows, so anything static about
  fonts outlives a test: `LetteringFontsUiTests` puts it back in `Dispose` (`ComicFonts.Use(null)`),
  and every new `MainWindow` loads its comic through `ComicFonts.Use` anyway. Run the **whole**
  headless project after touching fonts - a class on its own doesn't show a leak.
- **Never dispose a typeface `SKFontManager.MatchFamily` gave you.** SkiaSharp hands out one
  managed object per face; `Lettering` caches and draws with the same one, and text silently
  stops drawing.
- `Lettering` is process-wide static state. Tests that change which fonts exist share an xunit
  collection ("Lettering fonts" in Stanley.Editors.Tests) and use family names nothing else does.
- `ComicFonts.Installed` is the seam tests use to stand in for the computer's fonts (a bundled
  font's bytes under a made-up name; `FontFilesTests.WithFsType` patches the permission bits).
- Font files in a comic come from whoever made the comic. They're only handed to Skia/FreeType
  (`SKTypeface.FromData`) and Avalonia, capped at 32 MB a file and 256 files; a file that isn't
  a font (an LFS pointer) is skipped and its family reported missing.
- A comic opened from a crash-recovery snapshot reads `fonts/` from its original folder; the
  snapshot doesn't carry fonts.
- **New bubbles still start in Inter.** Making Comic Neue the default for new bubbles would
  mean storing the name on every new bubble (null must stay "Inter" for existing comics) and
  changes bubble sizes throughout the tests; left for a decision.
- `.stpack` files and My Assets don't carry fonts: a kept character whose print uses a
  computer font gets that font copied into each comic it's saved in, from the computer.
- The font box has no search or recently-used list; with many fonts installed it's a long scroll.
- Not checked on a real second computer, on Windows or macOS (Stanley only ships for Linux):
  reading an installed font's file relies on `SKTypeface.OpenStream`, tried here with fontconfig.
