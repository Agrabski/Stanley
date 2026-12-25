using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stanley.Editing;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Sharing;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>How something in a shared file stands to My Assets.</summary>
public enum SharedItemState
{
    New,

    /// <summary>My Assets has just this: there's nothing to do, or to ask.</summary>
    Same,

    /// <summary>My Assets has another version of it.</summary>
    Different
}

public enum SharedItemChoice
{
    Skip,
    Add,
    Replace,
    KeepBoth
}

/// <summary>One thing in a shared file, beside the one My Assets has if it has another version, and what's to be done with it.</summary>
public sealed partial class SharedItem : ObservableObject
{
    private readonly Action _changed;

    internal SharedItem(AssetPreview incoming, AssetPreview? kept, SharedItemState state, string detail, Action changed)
    {
        (Incoming, Kept, State, Detail, _changed) = (incoming, kept, state, detail, changed);
        // Keeping both loses nothing either way, whoever just clicks on.
        Choice = state switch
        {
            SharedItemState.New => SharedItemChoice.Add,
            SharedItemState.Different => SharedItemChoice.KeepBoth,
            _ => SharedItemChoice.Skip
        };
    }

    public AssetPackMember Member => Incoming.Member;
    public string Name => Incoming.Name;
    public AssetPreview Incoming { get; }

    /// <summary>My Assets' version; null if it has none, or one that can't be read.</summary>
    public AssetPreview? Kept { get; }

    public SharedItemState State { get; }

    /// <summary>What's different, in a few words; empty when a look says it all.</summary>
    public string Detail { get; }

    public bool HasDetail => Detail.Length > 0;

    public string KindText => Incoming.KindText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAdded), nameof(IsReplace), nameof(IsKeepBoth), nameof(IsSkip))]
    public partial SharedItemChoice Choice { get; set; }

    partial void OnChoiceChanged(SharedItemChoice value) => _changed?.Invoke();

    /// <summary>A new thing's tick.</summary>
    public bool IsAdded
    {
        get => Choice == SharedItemChoice.Add;
        set => Choice = value ? SharedItemChoice.Add : SharedItemChoice.Skip;
    }

    public bool IsReplace { get => Choice == SharedItemChoice.Replace; set { if (value) Choice = SharedItemChoice.Replace; } }
    public bool IsKeepBoth { get => Choice == SharedItemChoice.KeepBoth; set { if (value) Choice = SharedItemChoice.KeepBoth; } }
    public bool IsSkip { get => Choice == SharedItemChoice.Skip; set { if (value) Choice = SharedItemChoice.Skip; } }
}

/// <summary>What <see cref="AssetImport.Add"/> put in My Assets.</summary>
/// <param name="Name">The pack's name, the one thing's, or "3 things".</param>
/// <param name="Members">Where each thing from the file is now - under a new id if both were kept - leaving out what was skipped.</param>
public sealed record AddedAssets(string Name, int Count, IReadOnlyList<AssetPackMember> Members, AssetPackId? Pack);

/// <summary>
/// An opened <c>.stpack</c> file before anything of it is kept (docs/asset-packs.md §10.3,
/// AssetImportView.axaml): what's in it, and a question for each thing My Assets has another
/// version of. Nothing is written until <see cref="Add"/>, which writes all of it or nothing.
/// </summary>
public sealed class AssetImport : ObservableObject
{
    private readonly MyAssetsLibrary _library;
    private readonly SharedAssets _assets;
    private IReadOnlyList<SharedItem> _items = [];

    public AssetImport(MyAssetsLibrary library, SharedAssets assets, string fileName)
    {
        (_library, _assets, FileName) = (library, assets, fileName);
        Compare();
    }

    public string FileName { get; }

    public string Title => _assets.Pack?.Name ?? (_items.Count == 1 ? _items[0].Name : Path.GetFileNameWithoutExtension(FileName));

    public IReadOnlyList<SharedItem> Items => _items;

    /// <summary>The ones there's a question about.</summary>
    public IReadOnlyList<SharedItem> Different => _items.Where(i => i.State == SharedItemState.Different).ToList();
    public IReadOnlyList<SharedItem> New => _items.Where(i => i.State == SharedItemState.New).ToList();
    public IReadOnlyList<SharedItem> Same => _items.Where(i => i.State == SharedItemState.Same).ToList();
    public bool HasDifferent => Different.Count > 0;
    public bool HasNew => New.Count > 0;
    public bool HasSame => Same.Count > 0;

    public string SourceText => IsNothingNew ? T("From {0}.", FileName) : T("From {0}. Nothing is added until you say so.", FileName);

    /// <summary>About the pack, if it has one.</summary>
    public string PackText => _assets.Pack is null || IsNothingNew ? ""
        : ExistingPack is { } mine ? mine.Name == _assets.Pack.Name ? T("You have this pack already. What you add goes in it too; nothing is taken out.") : T("You have this pack already, as {0}. What you add goes in it too; nothing is taken out.", mine.Name)
        : T("A pack - it's kept together in My Assets, to add to a comic in one go.");

    public bool HasPackText => PackText.Length > 0;

    /// <summary>There's nothing in it that isn't in My Assets already.</summary>
    public bool IsNothingNew => _items.All(i => i.State == SharedItemState.Same) && !PackChanges;

    private AssetPack? ExistingPack => _assets.Pack is { } pack ? _library.Packs().FirstOrDefault(p => p.Id == pack.Id) : null;

    private int Count => _items.Count(i => i.Choice != SharedItemChoice.Skip);

    private bool PackChanges
    {
        get
        {
            if (_assets.Pack is not { } pack)
                return false;
            var mine = ExistingPack;
            return _items.Any(i => pack.Members.Contains(i.Member) && Ends(i) && (mine is null || i.Choice == SharedItemChoice.KeepBoth || !mine.Members.Contains(i.Member)));
        }
    }

    /// <summary>Whether it - or the one that's there - is in My Assets once this is done.</summary>
    private static bool Ends(SharedItem item) => item.State != SharedItemState.New || item.Choice == SharedItemChoice.Add;

    public bool CanAdd => Count > 0 || PackChanges;

    public string AddText => Count > 0 ? T("Add {0} to My Assets", Count) : PackChanges ? T("Add the pack to My Assets") : T("Add to My Assets");

    /// <summary>What went wrong adding it; null when nothing did.</summary>
    public string? Problem
    {
        get;
        private set => SetProperty(ref field, value);
    }

    private void Compare()
    {
        var mine = AssetPreview.Of(_library.ToShare(_assets.Members)).ToDictionary(m => m.Member); // what My Assets has of the same
        _items = AssetPreview.Of(_assets).GroupBy(t => t.Member.Kind)
            .SelectMany(kind => kind.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase))
            .Select(incoming =>
            {
                var kept = mine.GetValueOrDefault(incoming.Member);
                var state = kept is null && !_library.IsTaken(incoming.Member) ? SharedItemState.New
                    : kept != null && kept.Fingerprint() == incoming.Fingerprint() ? SharedItemState.Same
                    : SharedItemState.Different;
                var words = state != SharedItemState.Different ? "" : kept is null ? T("The one in My Assets can't be read") : Difference(kept, incoming);
                return new SharedItem(incoming, kept, state, words, NotifyChoices);
            }).ToList();
        OnPropertyChanged(string.Empty);
    }

    private static string Difference(AssetPreview mine, AssetPreview theirs)
    {
        if (mine.Character is { } here && theirs.Character is { } there)
            return AssetSync.Differences(SharedForm.Of(here), SharedForm.Of(there)) is { Count: > 0 } parts ? T("Different: {0}", string.Join(", ", parts.Select(p => T(p)))) : "";
        return mine.Name == theirs.Name ? "" : T("Yours is called {0}", mine.Name);
    }

    private void NotifyChoices()
    {
        OnPropertyChanged(nameof(CanAdd));
        OnPropertyChanged(nameof(AddText));
    }

    /// <summary>
    /// Does what was chosen. Null - with <see cref="Problem"/> saying why - if it couldn't be
    /// done, or if My Assets has changed since the questions were asked, which are then asked again:
    /// nothing is replaced that wasn't shown.
    /// </summary>
    public AddedAssets? Add()
    {
        Problem = null;
        var asked = _items;
        _library.CheckForChanges();
        Compare();
        if (!_items.Select(Shown).SequenceEqual(asked.Select(Shown)))
        {
            Problem = T("My Assets has changed since you opened this file. Have another look, then add it again.");
            return null;
        }
        foreach (var (item, before) in _items.Zip(asked))
            item.Choice = before.Choice;

        var now = new Dictionary<AssetPackMember, AssetPackMember>();
        Dictionary<AssetKind, HashSet<string>> names;
        try
        {
            names = AssetPreview.Of(_library.Everything()).Concat(AssetPreview.Of(_assets)).GroupBy(t => t.Member.Kind)
                .ToDictionary(kind => kind.Key, kind => kind.Select(t => t.Name).ToHashSet(StringComparer.CurrentCultureIgnoreCase));
        }
        catch (Exception e) when (MyAssetsLibrary.IsUnreadable(e))
        {
            Problem = T("Couldn't read My Assets, so nothing was added: {0}", e.Message);
            return null;
        }
        var adding = new List<AssetPreview>();
        foreach (var item in _items)
        {
            if (Ends(item))
                now[item.Member] = item.Member;
            if (item.Choice == SharedItemChoice.Skip)
                continue;
            var added = item.Choice == SharedItemChoice.KeepBoth ? item.Incoming.Another(Free(item.Name, names[item.Member.Kind])) : item.Incoming;
            adding.Add(added);
            now[item.Member] = added.Member;
        }

        AssetPack? pack = null;
        if (_assets.Pack is { } shared && PackChanges)
        {
            var members = shared.Members.Where(now.ContainsKey).Select(m => now[m]).ToList();
            pack = ExistingPack is { } mine
                ? mine with { Members = mine.Members.Union(members).ToList() }
                : shared with { Name = _library.NextPackName(shared.Name), Members = members };
        }
        try
        {
            _library.SaveShared(AssetPreview.Gather(adding, pack), _items.Where(i => i.Choice == SharedItemChoice.Replace).Select(i => i.Member).ToHashSet());
        }
        catch (Exception e) when (MyAssetsLibrary.IsUnreadable(e))
        {
            Problem = T("Couldn't write to My Assets, so nothing was added: {0}", e.Message);
            return null;
        }
        var name = pack?.Name ?? ExistingPack?.Name ?? (adding.Count == 1 ? adding[0].Name : Tn(adding.Count, "{0} thing", "{0} things"));
        return new AddedAssets(name, adding.Count, _items.Where(i => now.ContainsKey(i.Member)).Select(i => now[i.Member]).ToList(), pack?.Id ?? ExistingPack?.Id);

        // The version the question showed: the kept one's fingerprint, not just whether there is one.
        static (AssetPackMember, SharedItemState, string?) Shown(SharedItem item) => (item.Member, item.State, item.Kept?.Fingerprint());
    }

    /// <summary>"Alice (2)", "Alice (3)"... - the first that's free, which it then isn't any more.</summary>
    private static string Free(string name, HashSet<string> taken)
    {
        for (var n = 2; ; n++)
        {
            if (taken.Add($"{name} ({n})"))
                return $"{name} ({n})";
        }
    }
}
