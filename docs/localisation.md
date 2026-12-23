# The UI's language (localisation)

**Status: the layer and the app shell are done; the editors and the core are being converted.**
Stanley's users are Polish, its source is English. This is how a text gets from one to the other,
and what to do when you add one.

## 1. What the user gets

Stanley comes up in the operating system's language when it has it (Polish today), otherwise in
English. File › Options › Language says *System default / English / Polski* - each language under
its own name, so it can be found by someone who can't read the one showing - and, like the layout
beside it, a change applies the next time Stanley starts (a note says so, with *Restart now*).
Only the UI is translated: what's written in a comic is the user's.

## 2. The pieces

- **`Stanley.Localization`** (no dependencies; every project gets it through `Stanley.ProjectModel`
  or `Stanley.Editing.Abstractions`) holds `Loc`, `Catalogue`, `PluralRules`, `Languages` and
  `SystemLanguage`. gettext's idea: **the English text is the key**. A text with no translation reads
  in English, so a missing entry can never break anything.
- **Catalogues** are plain JSON, English to Polish, keys sorted, embedded in
  `Stanley.Localization` by a wildcard (a new file needs no project edit) and merged on load:
  `src/Stanley.Localization/Languages/pl/<area>.json`. **One file per area of the source**, so
  people translating different areas never edit the same file:

  | catalogue | source it covers |
  |---|---|
  | `app.json` | `src/Stanley.App` |
  | `editors-page.json` | `src/Stanley.Editors/Page`, `Inspector/Page`, `Layers`, `Toolbar/Page*` |
  | `editors-characters.json` | `src/Stanley.Editors/Characters`, `Inspector/Character`, `Toolbar/Character*` |
  | `editors-shared.json` | the rest of `src/Stanley.Editors` (its root, `Assets`, the two inspectors' shells) |
  | `core.json` | `Stanley.Editing`, `.Editing.Abstractions`, `.EditorFramework`, `.ProjectModel`, `.Rendering`, `.StickerLibrary` |

  The table is `Areas.All` in `tests/Stanley.Localization.Tests`. The files are only a way to
  share the work: at run time they're one dictionary. A text may be in two of them (both areas say
  "Cancel") as long as the two agree - a test holds that - so add what your area shows to your
  area's file without looking in the others.
- **`{l:T}`** is the XAML side: `TExtension` in Stanley.EditorFramework (the lowest project with
  Avalonia; namespace `Stanley.Localization`, so `xmlns:l="using:Stanley.Localization"`).
- **The language is set once**, in `Program.RunGui`, before any UI exists:
  `Loc.Use(Languages.Resolve(settings.Language, SystemLanguage.Detect()))`. Nothing re-reads a
  text afterwards, which is why a change takes a restart. `AppSettings.Language` is a code
  (`Language=pl`), absent for System default.
- **The system's language**: Stanley is built with `InvariantGlobalization`, so
  `CultureInfo.CurrentUICulture` says nothing. `SystemLanguage` asks the way each system answers:
  `LANGUAGE` / `LC_ALL` / `LC_MESSAGES` / `LANG` on Linux, `GetUserDefaultUILanguage` on Windows,
  `defaults read -g AppleLanguages` on macOS (the last two are unit-tested on canned answers only -
  Stanley ships for Linux). For the same reason numbers and dates in texts are done by hand:
  `Catalogue.Numbers` gives Polish its decimal comma inside `T(...)`, `Loc.ShortDateTime` its dates.

## 3. Adding a text

**C#** - `using static Stanley.Localization.Loc;`, then:

```csharp
ShowNotice(T("Saved to {0}", path));                    // {0}, {1}… filled after translating
Tn(pages, "{0} page", "{0} pages")                      // counted: Polish has three forms
Tc("verb", "Open")                                      // one English word, two Polish ones
Guarded.Run(() => ShareAsync(), N("share that"), Tell)  // marked here, translated where it's shown
```

**XAML** - `xmlns:l="using:Stanley.Localization"` on the root, then:

```xml
<Button Content="{l:T 'Delete'}" ToolTip.Tip="{l:T 'Can\'t be undone'}" />
<TextBlock Text="{Binding Folder, StringFormat={l:T 'Kept in {0}'}}" />
<TextBlock Text="{Binding Count, StringFormat={l:T '\{0} pages'}}" />
<MenuItem Header="{l:T 'Open', Context=verb}" />
```

Then **add the Polish** under the same English to your area's catalogue, in key order. That's all.

The rules that make it work:

- **The text is one plain literal.** The tests find texts by reading the source, so no
  `$"..."`, no `"a" + "b"`, no `@"..."`, no constant: `T("Saved to {0}", path)`, never
  `T($"Saved to {path}")`. In XAML only `{l:T 'text'}` and `{l:T 'text', Context=word}`.
- **Whole sentences.** Never glue a sentence from translated halves (`which + ", " + where`):
  word order and endings differ. One `T` per sentence, with placeholders
  (`MainWindowViewModel.ExportSummary` is the example).
- **Never count with `count == 1 ? … : …`.** Use `Tn`; its catalogue entry is an array of the
  language's forms - Polish: `["{0} strona", "{0} strony", "{0} stron"]` for 1, 2-4, 5+. `{0}` is the
  count, further arguments follow as `{1}`…
- **A context only when Polish needs two words** for one English one. Its key is `"verb::Open"`.
- **XAML escapes**: `\'` for an apostrophe, `&#x0a;` for a line break, `&quot;` for a quote, and
  `\{` when the text *starts* with a brace (drop the `{}` a plain `StringFormat` needs).
- **No translating in a static initializer** (`static readonly X = T(...)`, a static list of
  choices with `T` in it). It runs once, whenever its type is first touched - before the
  language is set, or inside one test's language for every test after it. Keep the English
  there, marked `N("...")`, and translate where it's shown: `T(preset.Name)`. A view model's
  own (instance) list is fine. A test catches the static ones it can see.
- **Text from a table of data** (preset names, shortcut names, template descriptions): `N("...")`
  at the literal, `T(variable)` where it's displayed. Ids, `Name=`s built from them and anything
  compared stay on the English.
- **A log line stays English** (`AppLog`, `Guarded.Log`): it's for whoever reads the bug report.
  `Guarded.Run`'s `doing` is the one text that goes both ways - English to the log, translated to
  the user - which is what `N` and its `doingArgs` are for.

## 4. What is never translated

- Anything saved or compared: ids (`KeyboardShortcuts` ids, style, pose, sticker and slot ids),
  enum and JSON words, control `Name`s, file and folder names inside a comic, settings keys.
- Log messages, exception messages meant for developers, the command line (`stanley export`…:
  its output is read by scripts, and System.CommandLine's own help is English anyway).
- A problem the operating system reports (`e.Message` after "Couldn't save:"), and what Windows is
  told a `.stpack` file is (`ShareFileAssociation`, written by the installer's hooks before any language is set).
- **Default names** take a decision each:
  - One the code *recognises* later stays English in the file and is translated only where it's
    shown - `ComicProject.UntitledTitle` is compared against in several places, so the saved
    title stays "Untitled comic"; `ComicProject.DisplayTitle` is what captions show (the title bar, the
    save prompt, the suggested folder name). File › Info's Title box shows what's saved, since typing there saves it.
  - One that's only ever *shown* and never stored (a page's automatic "Page 3", a layer's
    "Panel 1") is an ordinary `T`.
  - One that's stored and never recognised again ("Character 2", a new pack's name) is written
    in the UI's language when it's made and is the user's text from then on - never translate
    it back or again on load.
  - A suggested file name for an export ("My comic - page 3.png") is translated: it's a
    suggestion in a save dialog, outside the comic.
- The languages' own names in the Language box, and "Stanley".

## 5. Adding a language

A folder `Languages/<code>/` with catalogues (copy `pl`'s files and translate the values), a line
in `Languages.All`, its rule in `PluralRules` (how many forms, which for a number), a case in
`SystemLanguage.FromWindowsLanguageId`, and in `Catalogue.NumbersOf` / `Loc.ShortDateTime` if
it writes numbers or dates another way. The guard-rail tests check every language folder's files,
but only Polish for completeness - add the new code to `Every_text_an_area_shows_has_its_Polish`
when it's meant to be complete.

## 6. The guard rails

`tests/Stanley.Localization.Tests` (quick; run it after touching any text):

```
dotnet test --project tests/Stanley.Localization.Tests/Stanley.Localization.Tests.csproj
```

- `Xaml_texts_go_through_the_markup_extension` - no literal `Text`, `Content`, `Header`,
  `ToolTip.Tip`, `Watermark`, `PlaceholderText`, `AutomationProperties.Name`, `Title`, `Label`,
  `NoneLabel`, `MoreLabel`, `OnContent`… (`SourceStrings.TextAttributes`), no wordy
  `StringFormat='…'`, no text between tags, in any `.axaml` under `src/` - except the files listed
  in **`untranslated-xaml.txt`**, the baseline of files not converted yet.
- `The_baseline_lists_only_files_that_still_need_converting` - **the baseline only shrinks**:
  convert a file, delete its line (whole paths, one a line, so two people's deletions merge).
- `Every_text_an_area_shows_has_its_Polish(area)` - every `T`/`Tc`/`Tn`/`N`/`{l:T}` key found in
  an area's source has an entry. Passes trivially for an area with nothing converted.
- Plural entries have all three forms; a translation keeps its placeholders, its leading and
  trailing spaces and its `…`; catalogues are sorted and agree where they overlap; no entry is
  left for a text the source no longer shows (reword the English and the key changes - move the
  entry); no static translates.
- **Dumping what's missing**: `STANLEY_UNTRANSLATED=1 dotnet test --project tests/Stanley.Localization.Tests/…`
  writes `untranslated-<area>.json` beside the test binaries - every key without Polish, as
  entries ready to fill in and merge into the catalogue.
- `SourceStrings` is the shared scanner (C# calls, XAML extensions, XAML literals); `Areas` maps
  files to catalogues; `CatalogueFiles` reads the JSON as written.
- `tools/convert_xaml.py` there rewrites the literal attributes of the `.axaml` files it's given
  to `{l:T '…'}` (escapes, `StringFormat`, Setters, the `xmlns:l`) and with `--dry` lists what it
  would touch. Text between tags (`<Button>File</Button>`) it only reports - move that into
  `Content=`. It goes when the baseline is empty.

**Tests read English, on any machine**: the language is English until `Loc.Use` is called, and
only `Program.RunGui` calls it. A test that wants to see Polish wraps itself in
`using var polish = Loc.Scope(Languages.Polish);` - an `AsyncLocal`, so the tests running beside
it don't notice (`LocalisationUiTests` opens the whole window that way; with
`STANLEY_SNAPSHOTS=<folder>` set it also saves pictures of the window and each File page in
Polish, to look the layout over). App-wide styles (`RibbonStyles.axaml`, `CanvasStyles.axaml`)
are loaded once per test run, in English, whatever a later scope says.

## 7. Converting an area (while there's still a baseline)

1. `python3 tests/Stanley.Localization.Tests/tools/convert_xaml.py <files>`; fix what it reported.
2. Go through the area's C# for texts a user reads - notices, problems, tooltips set in code,
   menu headers, names in tables - and put them through `T` / `Tn` / `N` as §3 says. Things to
   look for: `$"…"` with words, `count == 1 ?`, `ToLowerInvariant()` on a name inside a
   sentence, a `static` list of named choices, a name that's also an id or is compared.
3. Take the converted files out of `untranslated-xaml.txt`.
4. `STANLEY_UNTRANSLATED=1` to get the list, translate it into the area's catalogue (§8), run the
   guard rails.
5. Look at it: Polish runs about a third longer. `STANLEY_SNAPSHOTS` in `LocalisationUiTests`
   (add your views to it) shows clipping; the ribbon's Home tab is already tight at 1360 px.

Existing tests assert English and keep passing untouched - if one fails, a text changed, which a
conversion shouldn't do.

## 8. Writing the Polish

The Polish a native speaker expects from desktop software - Office's and Windows' words where
there's an obvious one (Plik, Edycja, Widok, Zapisz jako…, Cofnij, Ponów, Wytnij, Kopiuj, Wklej).

- **Commands** are imperatives: Zapisz, Usuń, Eksportuj…, Zmień nazwę. **What happened** is
  impersonal: Zapisano w…, Dodano zeszyt nr 2, Nie udało się zapisać: …. A **dialog's title** is
  a noun: Zapisywanie komiksu, Eksportowanie jako PDF. No „proszę”, no formal „Państwo”; address
  the user sparingly and directly (wybierz, Twoje - capitalised as Polish does).
- **Typography**: „cudzysłowy”, … (one character) and a spaced en dash – where English has
  " - "; `…` at the end of a command still means a dialog follows. Decimal comma comes by itself.
- `Couldn't {0}: {1}` (`Guarded`) is „Nie udało się {0}: {1}”, so every `doing` phrase is an
  infinitive with its object in the genitive: „otworzyć upuszczonego pliku”, „tego udostępnić”.
- Tab and menu names quoted inside a sentence are the translated ones, with ›: Plik › Eksportuj,
  Narzędzia główne › Grupuj.

**Glossary** (the issue tracker's own words where it has them):

| English | Polish | |
|---|---|---|
| comic | komiks | |
| issue | zeszyt | „zeszyt nr 2”; never „numer” alone |
| page / title page | strona / strona tytułowa | |
| panel | kadr | |
| gutter | odstęp (między kadrami) | |
| margin / bleed | margines / spad | |
| layout (of panels) | układ kadrów | „Układ” as the tab's name |
| layout (ribbon or canvas) | układ okna | Wstążka, Płótno |
| speech bubble / tail | dymek / ogonek | |
| thought cloud | chmurka myśli | |
| caption box | ramka narracji | |
| character | postać | pl. postacie |
| pose / expression | poza / mina | |
| sticker | naklejka | |
| shape | kształt | |
| text (element) / field | tekst / pole | |
| picture | obraz | |
| speed lines | linie ruchu | |
| scenery | sceneria | |
| pattern / background | wzór / tło | |
| layer / Layers pane | warstwa / panel Warstwy | |
| Characters pane, Pages pane | panel Postacie, panel Strony | |
| inspector | inspektor | |
| group / ungroup | grupa, Grupuj / Rozgrupuj | |
| My Assets | Moje zasoby | „w Moich zasobach” |
| Keep in My Assets | Zachowaj w Moich zasobach | |
| pack | zestaw | |
| template | szablon | |
| comic strip / webcomic | pasek komiksowy / komiks internetowy | |
| File view | widok Plik | |
| Home / Insert / Layout / View tab | Narzędzia główne / Wstawianie / Układ / Widok | Office's names |
| Look (tab) | Wygląd | |
| Draw your own… / Edit drawing… | Narysuj własną… / Edytuj rysunek… | |
| Options | Opcje | |
| AutoSave | Autozapis | On / Off: Wł. / Wył. |
| keyboard shortcut | skrót klawiszowy | |
| export | eksport, Eksportuj | |
| update | aktualizacja | |
| Restart now | Uruchom ponownie | |
| selection, what's selected | zaznaczenie | |
| snap | przyciąganie | |
| guides | prowadnice | |
| zoom in / out | Powiększ / Pomniejsz | |
| front / back | przód / tył | „Na wierzch”, „Na spód” for To front / To back |
| fill / outline | wypełnienie / kontur | |
| font | czcionka | |
| folder | folder | not „katalog” |
| Screen / Web / Print / Fine print (export quality) | Ekran / Internet / Druk / Druk wysokiej jakości | |
| object group (My Assets) | grupa obiektów | |
| thing (kept, of any kind) | element | „Dodano do Moich zasobów: …” |
| yours / the one in the file (versions) | Twoja wersja / wersja z pliku | |
| Keep both / Replace mine / Skip | Zachowaj oba / Zastąp moją wersję / Pomiń | |
| Update / Keep as is | Aktualizuj / Zostaw bez zmian | |
| weight / dashes (of a line) | grubość / kreski | |
| Theme / Standard / Recent Colors | Kolory motywu / Kolory standardowe / Ostatnio używane kolory | Office's |
| bold / italic | pogrubienie / kursywa | |
| lettering (shortcut group) | liternictwo | |
| arrange (shortcut group) | rozmieszczanie | |
| align left… / distribute | Wyrównaj do lewej… / Rozłóż w poziomie, w pionie | |
| front / side / turned view | widok z przodu / z boku / z ukosa | |
| box, cylinder, cone, sphere, pyramid, prism | prostopadłościan, walec, stożek, kula, ostrosłup, graniastosłup | |
| behind / with body / in front (a limb) | z tyłu / z ciałem / z przodu | |
| town house / cottage / apartments / skyscraper | kamienica / domek / blok mieszkalny / wieżowiec | |
| module / part (of a shape character) | część | „część „ręce”” - the part's name in quotes, so no sentence needs its case |
| socket | mocowanie / punkt mocowania | „Edytuj mocowania” |
| style (of a sticker) | styl | a hood „W górę” / „W dół” |
| tier (of panels) | rząd | „Trzy rzędy” |
| sound effect | efekt dźwiękowy | |
| print (on clothes) | nadruk | |
| look (of a character) | wygląd | „Nowy wygląd”, „Wygląd 2”; the default one is „Domyślny” |
| slot (what a sticker is worn in: Hat, Top…) | kategoria | „Zdejmij wszystko z tej kategorii”, „Jak kategoria” |
| wardrobe | szafa | |
| wear / take off / remove (a sticker) | załóż / Zdejmij / Usuń | |
| hairstyle / fringe / streaks | fryzura / grzywka / pasemka | |
| dye / tips / roots | farba / końcówki / nasada | |
| fabric / texture / tile | materiał / tekstura / kafelek | |
| accent (a scheme's second colour) | akcent | |
| body type | typ sylwetki | |
| piece (of hair, of a limb) | element | a limb's two: człony |
| creature | stwór | |
| Front / Turned / Side (the view) | Przód / Ukos / Bok | „Widok z przodu / z ukosa / z boku” |
| forward / back (order in a slot) | Do przodu / Do tyłu | the key is `order::Back` |
| speech / shout / whisper / thought bubble | Mowa / Krzyk / Szept / Myśl | the Layers pane says „Dymek mowy” |
| radio / wobbly / burst bubble | Radio / Drżący / Wybuch | |
| caption | narracja | „Ramka narracji” for the bubble kind |
| tail (of a bubble) | ogonek | Dodaj ogonek, Usuń ogonek |
| thought cloud | chmurka myśli | |
| speed lines | linie ruchu | |
| scenery | sceneria | Shuffle: Losuj; Fullness: Gęstość |
| freeform (shape) | dowolny kształt | |
| edit points; smooth / corner point | Edytuj punkty; gładki / narożny | |
| 3D shape | kształt 3D | Convert to shapes: Zamień na kształty |
| bring forward / send backward | Przesuń do przodu / Przesuń do tyłu | |
| foreground / background (layer) | pierwszy plan / tło | |
| border (of a panel) | obramowanie | |
| gutter / margin | odstęp / margines | |
| pose / expression | poza / mina | Mix your own: Złóż własną |
| flip / mirror | Odbij / Odbij lustrzanie | |
| limb, arm, leg | kończyna, ręka, noga | Faces and limbs: Twarze i kończyny |
| align / distribute | Wyrównaj / Rozłóż | |
| resize together | Zmieniaj rozmiar razem | |
| fit to text | Dopasuj do tekstu | |
| page numbers / title page | numery stron / strona tytułowa | |

In the character editor a part's name inside a sentence (`ModuleNames.Noun`, `ModuleNames.The`) is always
filled in as a nominative - „Kształt części ({0})”, „Dodaj część: {0}” - because one English word can't be
declined; write new sentences there the same way. Where something is (`CharacterEditorViewModel.Where`) is a
whole phrase of its own - „na karcie Wygląd” / „w sekcji Wygląd” - that a sentence takes as `{0}`.

Where a label has less room than its English (a ribbon button, an inspector row's 44 px label), give that
one place a `short` context instead of widening it - `{l:T 'Align', Context=short}` is „Równaj”, the menus'
plain `Align` stays „Wyrównaj” (so far: `Pan`, `Shape Fill`, `Shape Outline`, `Title page`, `Align`). The
same goes for a word that is two things in Polish: `panels::Layout` (Układ, the tab and the inspector's
header) beside the app's `Layout` (Układ okna), `noun::Group` (Grupa) beside the command (Grupuj),
`align::Centre`, `text::Plain`, `walls::Plain`.

## 9. Texts from under the UI (the `core` catalogue)

`Stanley.Editing`, `.ProjectModel`, `.Rendering` and `.StickerLibrary` have no window, but most of what
they say ends up in one. What each kind does:

- **Why an edit was refused** (`EditResult.Failure`) is translated where it's made:
  `Failure(T("A panel must be at least {0}x{0}mm.", MinPanelSizeMm))`. Nothing reads an `Error` but the
  status line. The same for a message a user gets as an exception's (`ProjectFormat.NewerMessage`,
  `ShareFileException.DamagedMessage` - properties, not constants, so they read in the language of the
  moment; `PageImageTooLargeException`, whose `what` ("Page 3", "The strip") the caller hands over
  already translated; `MyAssets.SaveTogether`). A `ShareFileException.Reason`, an
  `SvgTooMuchException` and every "No … with id" are for the log and stay English.
- **A name made by a method** is translated in it, since everything that calls it shows it:
  `BubbleStylePresets.Name` / `Description`, `TextStylePresets.Name` / `Description`,
  `PanelShapeEditing.Name`, `TitlePages.Name` / `Description`, `AssetSync.Differences`.
- **A name in a static table** stays English there, marked `N("...")`, and is put through `T(name)` where
  it's shown: `PosePresets`, `ExpressionPresets`, `PanelLayoutPresets`, `ComicTemplates` (name and
  description), `StickerSlots` (`Label`), `Hairstyles`, `CreaturePresets`, `BundledFonts` (`Use`),
  `ModulePart.Noun()`, `ParsedArt.Report`'s lines. `BodyParts.Label` is one too, though a method: its
  callers sort by its English words.
- **A part's noun in a sentence** (`T("This character has no {0}.", T(part.Noun()))`): Polish would need
  the noun in another case each time, so the translations name the part in quotes - „Ta postać nie ma
  części „ręce”.” - and one nominative does for all of them.
- **What's saved into a comic** is the user's from then on. A new title page's words
  (`TitlePages.DefaultWords`) and a blank text print's name are written in the UI's language when they're
  made and never looked at again; `{title}` and `{issue}` are fields, not words. `TextPrints.DefaultText`
  ("HELLO") is left alone.
- **What a page draws** (a folio, a title) is the comic, not the UI: `Stanley.Rendering` translates only
  its messages.

**Names in the library's data.** The starter library's stickers are named in their `sticker.json`
("Hoodie"), its shapes and pattern tiles by their file names (`rounded-square.json`, `floral.svg`), a
sticker's styles and a face's expressions by their variant keys (`up`, `halfClosed`). No `T("...")`
spells any of them out, and a comic stores the English (a worn copy's `Name`, a pose's
`Expression` keys). They're translated only where shown, each **said of something**, because one
English word takes different endings in Polish (long sides are „Długie”, a long back „Długi”):

| what | shown through | catalogue key |
|---|---|---|
| a library sticker | `LibrarySticker.DisplayName`, `StickerLibrary.DisplayName(sticker)` | `<slot>::<name>` - `top::Hoodie` |
| a sticker's style | `LookEditing.StyleName(variant)` | `style::Up` |
| an expression of a face slot, ears or a tail | `ExpressionPresets.VariantName(slot, variant)` | `eyes::Half closed`, `tail::Auto` |
| a library shape, a shape category | `LibraryShape.DisplayName`, `ShapeLibrary.DisplayName(name)` | `shape::Rounded square`, `shape::Organic` |
| a library pattern tile | `StickerLibrary.PatternName(fileName)` | `pattern::Floral` |

`StickerLibrary.DisplayName(sticker)` is the one to use for a sticker a character wears: only an
unmodified library copy still under the library's name is translated; a sticker of the user's own, a
renamed one, and everything in My Assets read as written. The others pass through anything the
catalogue hasn't got (a style or a face of the user's own: "Brim back", "My mouth 2").

The guard rails find these keys by asking: `LibraryNames` in the test project (which is why it
references Stanley.Editing and Stanley.StickerLibrary) runs those same functions in English over the
library and the expression vocabulary, and `SourceStrings.In` adds what they answer to what it reads from
the source. So a new library sticker, style, shape or tile fails `Every_text_an_area_shows_has_its_Polish(core)`
until `core.json` has it, and an entry for one that's gone fails as any stale entry does.
