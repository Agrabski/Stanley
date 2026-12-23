# Export — PDF, pictures, CBZ and long strips

**Status: implemented.** Everything about getting a comic out of Stanley: what File ›
Export and `stanley export` can make, the one code path both go through, how big the
pictures are, and what stops an export that can't work. It doesn't cover how a page is
drawn (`PageRenderer`, the element and character renderers) or sharing things between
comics (`.stpack`, `docs/asset-packs.md` §10.3). See `CLAUDE.md` for the project's
overall priorities.

## 1. What can be exported

| What (GUI name)   | `--format`             | Written                                                                 |
|-------------------|------------------------|-------------------------------------------------------------------------|
| PDF               | `pdf` (the default)    | One vector PDF, each page at its real trim size (bleed isn't drawn yet). |
| Pictures          | `png`, `jpg`, `webp`   | A folder of `page-001.png`, `page-002.png`... - or one file for one page. |
| Comic archive     | `cbz`                  | A zip of those pictures plus `ComicInfo.xml`.                           |
| Long strip        | `strip`                | One tall picture, the pages under each other.                           |

All four take **which pages** (all, or a range) and the three made of pictures take a
**quality** (a dpi) and a **picture type** (PNG, JPEG or WebP).

- **Page numbers are the navigator's**: 1 is the first page shown, which is the title page
  when the comic opens with one. A range is typed as a print dialog reads it - `1-3,7`,
  `5-` (to the end), `-3` (from the start); commas, semicolons or spaces between; an en dash
  works as a hyphen; `4-2` means 2-4. `PageRanges.TryParse` turns it into 0-based indexes
  in page order, each once, or an error in words for the person who typed it
  (`There's no page 9: the comic has 5 pages.`). `PageRanges.Describe` writes indexes back
  the short way, for the GUI's summary.
- **Picture files are numbered as in the comic**, not from 1: pages 4-5 of twelve are
  `page-004.png` and `page-005.png` (`ComicExport.PageFileName`). So exporting a range again
  overwrites the right files, and names always sort in reading order - zero-padded to three
  digits, or to as many as the comic's page count has.
- **Quality** is dpi: `ExportQuality.All` is Screen 96, Web 150, Print 300, Fine print 600,
  and the CLI takes any `--dpi` from `ExportQuality.MinDpi` (10) to `MaxDpi` (2400). With none
  chosen (`ExportOptions.Dpi` null) a webcomic keeps the pixel width it was set up with
  (`ComicFormat.ExportWidthPx`: every page exactly that wide) and anything else is 300 dpi -
  `ComicExport.PixelsPerMm` is the one place that decides. Choosing a dpi overrides the
  webcomic width. A PDF is vector; it ignores dpi.
- **A long strip** is as wide as its widest page at the chosen scale; a narrower page is
  scaled up to that width, and a page as wide as the strip keeps exactly the pixel size it
  has on its own (`PageImages.StripLayout`). Pages touch, no gap: a webcomic's pages are
  drawn to run on.
- **JPEG and WebP** are written at quality 92 (`PageImages.LossyQuality`), on white paper
  (they hold no transparency, and neither does a page).
- **`ComicInfo.xml`** is the de facto metadata file comic readers and libraries (Komga,
  Kavita, ComicRack, Tachiyomi...) read from a CBZ. Stanley writes `Series` (the comic's
  title), `Number` (the issue's number), `Title` (the issue's title, when it has one) and
  `PageCount` (the pages inside) - no more; anything else there would be a guess. The
  pictures inside are stored, not deflated again: they're compressed already.

## 2. One way out: `ComicExport`

```
src/Stanley.Rendering/PageImages.cs   # one page, or a strip, as PNG/JPEG/WebP; the size guard
src/Stanley.Editors/ComicExport.cs    # ExportSource, ExportOptions, ComicExport.Run - PDF, folder, CBZ, strip
src/Stanley.Editors/PageRanges.cs     # "1-3,7"
src/Stanley.App/MainWindowViewModel.Export.cs   # File › Export's choices and the background run
src/Stanley.App/Commands/ExportCommand.cs       # stanley export
```

`ComicExport.Run(source, options, path, progress, cancel)` is the only thing that writes an
export. Neither it nor anything under it touches Avalonia, so it runs on any thread and
with no display.

- **`ExportSource`** is a comic as an export reads it: title, issue number and title, the
  pages in reading order (`ExportPage`: bounds, `PageDocument`, folio) and a `PageArt`
  (characters, issue looks, pictures, fields - the four things `PageRenderer.Draw` takes
  beside the panels). It holds only immutable values.
  - The **window** builds one from what's being edited, unsaved changes included
    (`MainWindowViewModel.ExportSourceNow`: each page editor's `Committed`, `PageBounds`
    and `Folio`), copying the picture and look dictionaries so the editor can go on
    changing its own.
  - The **command line** builds one from disk with `ExportSource.From(ComicProject)`: the
    comic's title page first unless the issue has its own, then the issue's pages, each
    with `PageFolios.For(project.PageNumbering, index)` - the same order and numbers
    `PageNavigatorViewModel` gives them. `ComicExportTests.ASavedComic_ExportsFromDisk...`
    holds the two to the same bytes; if the navigator ever orders or numbers pages
    differently, `From` has to follow.
- **`ExportOptions`**: `Kind` (`Pdf`, `Images`, `Cbz`, `Strip`), `Pages` (0-based indexes,
  null = all), `Dpi` (null = the comic's own, §1) and `Image` (`PageImageFormat`).
- **Where `Images` goes** depends on the path: a path ending in a picture extension is one
  file, allowed for one page only; anything else is a folder, made if need be.
  `ComicExport.WritesFolder` is the GUI's rule for which dialog to show (several pages: a
  folder); the CLI always makes a folder unless `-o` names a picture file.
- **Files are written whole or not at all** (`WriteFile`): into `<name>.part` beside the
  target, moved over it when finished, deleted on any failure or cancel. So a failed export
  never leaves half a PDF, and never spoils the file that was there. A folder of pictures
  keeps the pages written before a cancel.
- **Progress** is `ExportProgress(Done, Total)` in pages, reported before the first page
  and after each one; **cancel** is checked at the same points. (A PDF counts a page as it
  is handed to Skia's writer, which draws it before asking for the next.)
- The old `ComicProject.ExportPdf` / `ExportPng` and `PageRenderer.ExportPng...` are still
  there for the tests that use them; nothing in the app calls them now. New export work
  belongs in `ComicExport`.

### 2.1 The guard on absurd sizes

A picture's size is known before a byte is allocated, so `PageImages.Check` refuses what
can't work, with `PageImageTooLargeException` (an `IOException`, so every existing "couldn't
write the file" handler shows its message):

- more than `MaxPixels` (150 million, about 600 MB while it's drawn; A4 at 600 dpi is 35
  million),
- a side over `MaxSidePx` (65,535: what a JPEG can hold and about what viewers open), or
  over 16,383 for WebP (the format's own limit),
- less than a pixel.

The message says the size and what to do: `The strip would be 2480 × 105240 px, too long
for one picture (the most is 65535 px on a side). Choose fewer pages or a lower quality.`
`ComicExport` checks **every page before writing the first** (`CheckSizes`), and the strip
before creating its file, so a job that can't finish doesn't start. In a strip, 17 A4 pages
fit at 300 dpi and 58 at 96 dpi; of an 800 px webcomic's 1280 px pages, 51.
If Skia still can't allocate the surface, that's the same exception.

## 3. File › Export

`Backstage.axaml`'s Export page, bound to `MainWindowViewModel.Export.cs`. Top to bottom:

- **What** (`ExportKindList`, a `ListBox` of `ExportKinds` laid out as tiles): PDF,
  Pictures, Comic archive, Long strip, each with a line saying what it's for.
- **Pages**: All (n pages) / This page (n) / Pages + a box (`ExportAllPages`,
  `ExportCurrentPage`, `ExportPageRange`, `ExportRangeText`). Typing in the box picks
  "Pages".
- **Quality** and **Picture type** (`ExportQualityBox`, `ExportImageFormatBox`), shown only
  for the kinds made of pictures (`ExportMakesPictures`). A webcomic's list starts with
  "This comic's size (800 px wide)", which is its default; everything else defaults to
  Print.
- **A summary line** (`ExportSummary`) saying what the button will make - `3 pages (1-2, 5),
  as numbered pictures in a new folder: 794 × 1123 px each.` - or, in red, what's wrong
  with the pages typed, while the button waits (`IsExportSummaryProblem`).
- **Export…** (`ExportCommand`), then the system's dialog for where.

**The defaults are "the whole comic as a PDF"**, so the button alone does what most people
want, and they come back whenever another comic or issue is opened (`RefreshExport`).
Don't add a choice whose default changes that.

Where it goes: one file through `IFileDialogs.PickExportFileAsync`; a folder of pictures
through `PickSaveLocationAsync` (a name box, starting "<title> pages", and a place - the
same dialog Save As uses), then `ComicProject.FreeFolder`, so pictures never land in among
other files ("name (2)" if the name is taken). No new member was added to `IFileDialogs`:
every test fake of it would have had to grow one.

The canvas layout's main menu (Export ▸) keeps two quick ones that ask only where -
**All pages as PDF…** and **This page as PNG…** (`ExportPdfCommand`, `ExportPngCommand`,
`ExportAsync("pdf" | "png")`), which don't read the choices above - and **More ways to
export…**, which opens this page. The File view is shared by both layouts, so nothing here
is `LayoutParityTests`' business.

### 3.1 Not freezing the window

`ExportAsync(ExportOptions)` snapshots the comic on the UI thread, then:

- **one page** is written at once, on the UI thread - it's what the old two buttons did,
  and it keeps "export, then look at the notice" synchronous for the tests that rely on
  that;
- **more than one** runs in `Task.Run`, with `IsExporting` true: the File view shows a
  progress bar, "Exporting page 3 of 12…" (also the title bar's / top bar's message) and
  **Cancel** (`CancelExportCommand`), and every export command is disabled. The window
  isn't blocked - it's a snapshot that's being drawn, so editing can go on.

Progress comes back through `UiProgress`, which posts to the `SynchronizationContext` the
export was started on, or calls straight through when there is none (unit tests, where
that makes a cancel deterministic). A headless UI test that exports several pages must
install `AvaloniaSynchronizationContext` first, as `ExportPageTests` and `SlowArtUiTests`
do - without it the `await` resumes on a pool thread and Avalonia throws.

Drawing off the UI thread is nothing new - the page canvas is a custom draw operation,
which Avalonia runs on its render thread while the UI thread draws exports and reads art -
so the renderers' shared caches (`Lettering`'s typefaces, `PictureRenderer`'s decoded
pictures) were already built for it.

### 3.2 Afterwards

Success closes the File view and shows the export notice (`ExportedPath`, Open / Show in
folder, docs/ui-shell.md §1). For a folder of pictures the path is the folder:
`SystemFileLauncher.OpenAsync` opens a directory in the file manager, and Show in folder
picks it out in its parent. A failure reopens File › Export with the reason in red
(`ShowExportProblem`); a cancel leaves "Export cancelled." Messages go through
`ShowNotice` / `ShowProblem` (#85) - and the canvas top bar's message line, which used to
be red whatever it said, now follows `IsMessageProblem` like the title bar's.

## 4. `stanley export`

```
stanley export <project> [--issue <id|number>] [--format pdf|png|jpg|webp|cbz|strip]
                         [-o <path>] [--pages 1-3,7] [--dpi N] [--image png|jpg|webp] [--force]
```

- `--format` defaults to `pdf`. `png`, `jpg` and `webp` are a picture per page; `--image`
  picks the picture type inside a `cbz` or of a `strip` (default png). A strip's or a
  single page's file name decides instead when it has a picture extension:
  `--format strip -o episode.jpg` is a JPEG.
- `-o` defaults to the comic's title in the current folder: `Moon Pie.pdf`, `Moon Pie.cbz`,
  `Moon Pie.png` (a strip), or the folder `Moon Pie pages` - not `Moon Pie`, which is likely
  the project's own folder. With more than one issue the name gets ` #<number>`. A file
  named without its extension gets it.
- A picture per page **always goes into a folder**, however few the pages, so a script
  knows what it gets; name a picture file (`-o cover.png --pages 1`) for one page as one
  file. Several pages into one picture file is an error.
- `--issue` takes an id from `stanley issue list`, or the issue's number when only one
  issue has it. Default: the comic's first issue, as `ComicProject.Open` does.
- An existing file, or a folder that isn't empty, is left alone without `--force`.
- It prints the path it wrote on stdout and exits 0; anything wrong is one line on stderr
  and exit code 1, as the other commands do. `--dpi` is ignored for a PDF rather than
  refused, so one set of flags can drive every format.
- It exports **what's saved**. Unsaved work in an open window isn't on disk.

**Fonts.** The window registers the bundled lettering font through
`AppBuilder.WithLetteringFonts()`; the CLI never builds an `AppBuilder`, so `ExportCommand`
calls `LetteringFonts.Install()` itself before drawing. It reads the font files with
Avalonia's `StandardAssetLoader` over the font package's assembly, which works without a
running Avalonia application or a display. `ExportCommandTests.ThePagesAreLettered...`
exports the same page both ways and compares the bytes. Whatever fonts Stanley comes to
bundle have to be installed by that one method for this to stay true. Fonts that aren't
bundled come from the machine in both cases, so a CI machine without a comic's font
letters it in the default - the same fallback as opening the comic on another computer.
The page number (folio) is drawn in the system's default typeface in both, as on screen.

## 5. Tests

- `tests/Stanley.Rendering.Tests/PageImagesTests.cs` - formats, sizes, the strip's layout,
  the guard.
- `tests/Stanley.Editors.Tests/PageRangesTests.cs`, `ComicExportTests.cs` - ranges; every
  kind, names, ComicInfo, dpi and the webcomic width, progress, cancel, no half files, and
  disk-versus-editor parity.
- `tests/Stanley.App.Tests/ExportCommandTests.cs` - the CLI; `MainWindowExportTests.cs` -
  the choices, the defaults, the folder dialog, the background run and its cancel.
- `tests/Stanley.App.HeadlessTests/ExportPageTests.cs` - the page itself in both layouts,
  and the main menu's way to it.

## 6. Not done

- **Bleed and crop marks** in the PDF (it's trim size only, as before).
- **Spreads** (two pages side by side) and reading direction in `ComicInfo.xml`
  (`Manga`), page types (`FrontCover`), or any metadata Stanley doesn't hold yet (writer,
  year...).
- **Other issues in one go**: an export is one issue. A script can loop over
  `stanley issue list`.
- **A gap or a background colour between a strip's pages.**
- **Remembering the last choices** per comic: they'd have to live in the project (and
  churn it in git) or in app settings; for now every comic starts from the defaults.
- An **EPUB**.
