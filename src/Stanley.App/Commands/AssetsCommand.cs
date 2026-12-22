using System.CommandLine;
using System.Globalization;
using System.Text;
using Stanley.App.Documents;
using Stanley.Editors;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Sharing;

namespace Stanley.App.Commands;

/// <summary>
/// The <c>stanley assets</c> commands - <c>list</c>, <c>export</c> and <c>import</c>
/// (docs/asset-packs.md §10.6) - do for scripts what File &gt; My Assets' Share... and Add from
/// file... do in the window, through the same <see cref="AssetSharing"/> and <see cref="AssetImport"/>.
/// </summary>
internal static class AssetsCommand
{
    private const string PackKind = "pack";

    /// <summary>What <c>--kind</c> takes and the kind column says.</summary>
    private static readonly string[] Kinds = [.. Enum.GetValues<AssetKind>().Select(KindName), PackKind];

    private static string KindName(AssetKind kind) => AssetPreview.TextOf(kind).ToLowerInvariant().Replace(' ', '-');

    public static Command Build()
    {
        var command = new Command("assets", "List, export or import what's kept in My Assets.");
        command.Add(BuildList());
        command.Add(BuildExport());
        command.Add(BuildImport());
        return command;
    }

    private static Option<string?> FolderOption() => new("--folder")
    {
        Description = "Another My Assets folder than the one Stanley uses (File > Options)."
    };

    private static Option<string[]> KindOption(string description)
    {
        var option = new Option<string[]>("--kind") { Description = description };
        option.AcceptOnlyFromAmong(Kinds);
        return option;
    }

    // ---------------------------------------------------------------- list

    private static Command BuildList()
    {
        var kindOption = KindOption("Only this kind. Can be given more than once.");
        var folderOption = FolderOption();

        var command = new Command("list", "List what's in My Assets: kind, name, id and the packs it's in, one thing per line, separated by tabs.");
        command.Add(kindOption);
        command.Add(folderOption);

        command.SetAction(parseResult => WithLibrary(parseResult.GetValue(folderOption), mayBeNew: false, library =>
        {
            foreach (var entry in Entries(library, parseResult.GetValue(kindOption)))
                Print(entry.Kind, entry.Name, entry.Id, string.Join(", ", entry.InPacks));
            return 0;
        }));

        return command;
    }

    /// <summary>One line of the list: a thing, or a pack.</summary>
    private sealed record Entry(string Kind, string Name, string Id, IReadOnlyList<string> InPacks, AssetPackMember? Member, AssetPack? Pack);

    private static List<Entry> Entries(MyAssetsLibrary library, string[]? kinds)
    {
        var packs = library.Packs();
        return AssetPreview.Of(library.Everything())
            .Select(t => new Entry(KindName(t.Member.Kind), t.Name, t.Member.Id, packs.Where(p => p.Members.Contains(t.Member)).Select(p => p.Name).ToList(), t.Member, null))
            .Concat(packs.Select(p => new Entry(PackKind, p.Name, p.Id.Value, [], null, p)))
            .Where(e => kinds is not { Length: > 0 } || kinds.Contains(e.Kind))
            .ToList();
    }

    // ---------------------------------------------------------------- export

    private static Command BuildExport()
    {
        var whatArgument = new Argument<string[]>("what")
        {
            Description = "Names or ids (from `assets list`) of things, or of one pack to export with everything in it.",
            Arity = ArgumentArity.OneOrMore
        };
        var outputOption = new Option<string>("--output", "-o")
        {
            Description = $"The .{AssetShareFile.Extension} file to write.",
            Required = true
        };
        var forceOption = new Option<bool>("--force")
        {
            Description = "Overwrite the file if there is one already."
        };
        var kindOption = KindOption("Only look among this kind, when a name isn't enough. Can be given more than once.");
        var folderOption = FolderOption();

        var command = new Command("export", $"Save things from My Assets, or a pack, as one .{AssetShareFile.Extension} file to give to someone else.");
        command.Add(whatArgument);
        command.Add(outputOption);
        command.Add(forceOption);
        command.Add(kindOption);
        command.Add(folderOption);

        command.SetAction(parseResult => WithLibrary(parseResult.GetValue(folderOption), mayBeNew: false, library =>
        {
            var path = parseResult.GetRequiredValue(outputOption);
            if (path.Length == 0 || Path.EndsInDirectorySeparator(path) || Directory.Exists(path))
                return Fail($"'{path}' is a folder. Give the file a name.");
            if (!AssetShareFile.HasExtension(path))
                path += "." + AssetShareFile.Extension;
            path = Path.GetFullPath(path);
            if (File.Exists(path) && !parseResult.GetValue(forceOption))
                return Fail($"'{path}' already exists. Pass --force to overwrite it.");

            var entries = Entries(library, parseResult.GetValue(kindOption));
            var chosen = new List<Entry>();
            foreach (var what in parseResult.GetRequiredValue(whatArgument))
            {
                var found = Find(entries, what);
                if (found.Count == 0)
                    return Fail($"There's nothing called '{what}' in My Assets, or with that id. `stanley assets list` shows what there is.");
                if (found.Count > 1)
                {
                    Fail($"'{what}' could be any of these. Give an id instead, or --kind:");
                    foreach (var candidate in found)
                        Console.Error.WriteLine(Row(candidate.Kind, candidate.Name, candidate.Id));
                    return 1;
                }
                if (!chosen.Contains(found[0]))
                    chosen.Add(found[0]);
            }
            var packs = chosen.Select(e => e.Pack).OfType<AssetPack>().ToList();
            if (packs.Count > 1)
                return Fail("A file holds one pack at most. Export each to a file of its own.");

            var pack = packs.SingleOrDefault();
            var missing = pack?.Members.Count(m => !library.Has(m)) ?? 0;
            if (pack != null && missing == pack.Members.Count)
                return Fail($"There's nothing in the pack '{pack.Name}' to export.");
            var assets = library.ToShare(chosen.Select(e => e.Member).OfType<AssetPackMember>().Concat(pack?.Members ?? []), pack);
            try
            {
                AssetSharing.Write(path, assets, AppVersion.Current);
            }
            catch (ShareFileException e)
            {
                return Fail(e);
            }
            if (missing > 0)
                Console.Error.WriteLine($"Left out {Things(missing)} the pack lists that My Assets doesn't have, or can't read.");
            Console.WriteLine(Plain($"Saved {Things(assets.Count)} to {path}"));
            return 0;
        }));

        return command;
    }

    /// <summary>What <paramref name="what"/> means: an id before a name, and a name as written before one in other capitals. Names are compared as they're listed.</summary>
    private static List<Entry> Find(List<Entry> entries, string what)
    {
        List<Entry> Named(StringComparison how) => entries.Where(e => string.Equals(Plain(e.Name), Plain(what), how)).ToList();
        return entries.Where(e => e.Id == what).ToList() is { Count: > 0 } byId ? byId
            : Named(StringComparison.Ordinal) is { Count: > 0 } exact ? exact
            : Named(StringComparison.CurrentCultureIgnoreCase);
    }

    // ---------------------------------------------------------------- import

    private static Command BuildImport()
    {
        var fileArgument = new Argument<string>("file")
        {
            Description = $"The .{AssetShareFile.Extension} file."
        };
        var replaceOption = new Option<bool>("--replace")
        {
            Description = "Where My Assets has another version of something, take the file's instead of keeping both."
        };
        var skipOption = new Option<bool>("--skip")
        {
            Description = "Where My Assets has another version of something, leave it as it is instead of keeping both."
        };
        var showOption = new Option<bool>("--show", "--dry-run")
        {
            Description = "Only show what's in the file and what importing it would do."
        };
        var folderOption = FolderOption();

        var command = new Command("import", $"Add what's in a .{AssetShareFile.Extension} file to My Assets: all of it, or - if anything is wrong with it - nothing. "
            + "Prints what was done with each thing, its kind, name and id.");
        command.Add(fileArgument);
        command.Add(replaceOption);
        command.Add(skipOption);
        command.Add(showOption);
        command.Add(folderOption);
        command.Validators.Add(result =>
        {
            if (result.GetValue(replaceOption) && result.GetValue(skipOption))
                result.AddError("Give either --replace or --skip, not both.");
        });

        command.SetAction(parseResult => WithLibrary(parseResult.GetValue(folderOption), mayBeNew: true, library =>
        {
            var file = parseResult.GetRequiredValue(fileArgument);
            SharedAssets assets;
            try
            {
                assets = AssetSharing.Read(file);
            }
            catch (ShareFileException e)
            {
                return Fail(e, Path.GetFileName(file));
            }
            catch (Exception e) when (MyAssetsLibrary.IsUnreadable(e))
            {
                return Fail($"Couldn't open '{file}': {e.Message}");
            }

            var import = new AssetImport(library, assets, Path.GetFileName(file));
            foreach (var item in import.Different)
                item.Choice = parseResult.GetValue(replaceOption) ? SharedItemChoice.Replace : parseResult.GetValue(skipOption) ? SharedItemChoice.Skip : SharedItemChoice.KeepBoth;
            return parseResult.GetValue(showOption) ? Show(import, assets.Pack) : Add(import, library);
        }));

        return command;
    }

    private static int Show(AssetImport import, AssetPack? pack)
    {
        foreach (var item in import.Items)
        {
            Print(item.State == SharedItemState.Same ? "same" : item.Choice switch
            {
                SharedItemChoice.Add => "add",
                SharedItemChoice.Replace => "replace",
                SharedItemChoice.KeepBoth => "keep both",
                _ => "skip"
            }, KindName(item.Member.Kind), item.Name, item.Member.Id, item.Detail);
        }
        if (pack != null)
            Console.WriteLine(Plain($"Pack: {pack.Name}. {import.PackText}"));
        Console.WriteLine("This only shows what's in the file: nothing was added.");
        return 0;
    }

    private static int Add(AssetImport import, MyAssetsLibrary library)
    {
        var added = import.CanAdd ? import.Add() : null;
        if (import.Problem is { } problem)
            return Fail(problem);
        // Every item is somewhere now - nothing new is ever skipped here - so the two go side by side.
        var now = added?.Members ?? import.Items.Select(i => i.Member).ToList();
        foreach (var (item, member) in import.Items.Zip(now))
        {
            var name = item.Choice == SharedItemChoice.KeepBoth ? AssetPreview.Of(library.ToShare([member])).FirstOrDefault()?.Name ?? item.Name : item.Name;
            Print(item.State == SharedItemState.Same ? "same" : item.Choice switch
            {
                SharedItemChoice.Add => "added",
                SharedItemChoice.Replace => "replaced",
                SharedItemChoice.KeepBoth => "kept both",
                _ => "skipped"
            }, KindName(member.Kind), name, member.Id);
        }
        if (added?.Pack is { } id && library.Packs().FirstOrDefault(p => p.Id == id) is { } pack)
            Console.WriteLine(Plain($"Pack: {pack.Name}"));
        Console.WriteLine(added is null ? "Nothing to add."
            : Plain(added.Count == 0 ? $"Added the pack to {library.RootDirectory}" : $"Added {Things(added.Count)} to {library.RootDirectory}"));
        return 0;
    }

    // ---------------------------------------------------------------- the folder, and saying things

    /// <summary>Runs <paramref name="action"/> on My Assets. A folder that isn't there or can't be read is a message, not an empty list.</summary>
    /// <param name="folder">The one asked for; null for the one Stanley uses.</param>
    /// <param name="mayBeNew">The default folder comes into being with the first thing kept, so not being there yet is fine. One the user chose should be there: it may be on a drive that isn't.</param>
    private static int WithLibrary(string? folder, bool mayBeNew, Func<MyAssetsLibrary, int> action)
    {
        try
        {
            var settings = new AppSettings(AppPaths.SettingsFile);
            var root = Path.GetFullPath(folder ?? settings.MyAssetsDirectoryInUse);
            var isDefault = folder is null && settings.MyAssetsDirectory is null;
            if (File.Exists(root))
                return Fail($"'{root}' isn't a folder.");
            if (!Directory.Exists(root) && !(mayBeNew && isDefault))
                return Fail(isDefault ? $"Nothing has been kept in My Assets yet: '{root}' doesn't exist." : $"The My Assets folder '{root}' doesn't exist.");
            var library = new MyAssetsLibrary(root);
            library.CheckReadable();
            LetteringFonts.Install(); // things are drawn once to check them; this is only the font, not Avalonia's windowing
            return action(library);
        }
        catch (Exception e) when (MyAssetsLibrary.IsUnreadable(e))
        {
            return Fail($"Couldn't use My Assets: {e.Message}");
        }
    }

    private static string Things(int count) => count == 1 ? "1 thing" : $"{count} things";

    private static void Print(params string[] columns) => Console.WriteLine(Row(columns));

    private static string Row(params string[] columns) => string.Join('\t', columns.Select(Plain));

    private static int Fail(string message)
    {
        Console.Error.WriteLine(Plain(message));
        return 1;
    }

    private static int Fail(ShareFileException e, string? file = null) => Fail($"{(file is null ? "" : file + ": ")}{e.Message} ({e.Reason})");

    /// <summary>
    /// <paramref name="text"/> on one line, without what a terminal would act on: names come from strangers'
    /// files, and an escape sequence can rewrite what's on the screen. Invisible characters go too, as
    /// some turn the text around - except the joiners that emoji and several scripts are written with.
    /// </summary>
    internal static string Plain(string text)
    {
        var plain = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            switch (Rune.GetUnicodeCategory(rune))
            {
                case UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator:
                    plain.Append(' ');
                    break;
                case UnicodeCategory.Format when rune.Value is not (0x200C or 0x200D):
                    break;
                default:
                    plain.Append(rune.ToString());
                    break;
            }
        }
        return plain.ToString();
    }
}
