using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Sharing;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>
/// Giving things to someone else and taking theirs (docs/asset-packs.md §6.4, §10.3): Share…
/// saves what's picked, or a pack, as one <c>.stpack</c> file; opening one shows what's in it
/// (<see cref="Import"/>, in the page's place) before anything is kept.
/// </summary>
public sealed partial class MyAssetsPageViewModel
{
    /// <summary>Asks where to save a file, given a name for it; null if cancelled. Set by the window.</summary>
    public Func<string, Task<string?>>? PickFileToSave { get; set; }

    /// <summary>Asks for a file to open; null if cancelled. Set by the window.</summary>
    public Func<Task<string?>>? PickFileToOpen { get; set; }

    /// <summary>Shows a file in its folder; null where that can't be done.</summary>
    public Func<string, Task>? ShowInFolder { get; set; }

    /// <summary>The version a shared file says it was made with.</summary>
    public string StanleyVersion { get; set; } = "";

    /// <summary>What went wrong with a file, in full, for the log.</summary>
    public event Action<string, Exception>? FileFailed;

    /// <summary>What was just added went on to the comic, which is behind this page.</summary>
    public event Action? AddedToComic;

    /// <summary>The open comic, for adding to it what was just added here; null with none open.</summary>
    [ObservableProperty]
    public partial ComicPacks? Comic { get; set; }

    partial void OnComicChanged(ComicPacks? value) => NotifyNotice();

    public IAsyncRelayCommand ShareSelectionCommand { get; private set; } = null!;

    /// <summary>Shares a pack (the open one, given none) with everything in it.</summary>
    public IAsyncRelayCommand<MyAssetPack?> SharePackCommand { get; private set; } = null!;
    public IAsyncRelayCommand AddFromFileCommand { get; private set; } = null!;

    /// <summary>Puts the open file's things in My Assets, as chosen.</summary>
    public IRelayCommand AddImportCommand { get; private set; } = null!;
    public IRelayCommand CancelImportCommand { get; private set; } = null!;
    public IAsyncRelayCommand ShowSharedFileCommand { get; private set; } = null!;
    public IRelayCommand AddToComicCommand { get; private set; } = null!;
    public IRelayCommand DismissNoticeCommand { get; private set; } = null!;

    private void InitializeSharing()
    {
        ShareSelectionCommand = new AsyncRelayCommand(() => ShareAsync(SelectedMembers), () => HasSelection);
        SharePackCommand = new AsyncRelayCommand<MyAssetPack?>(
            pack => (pack ?? OpenPack) is { } shared ? ShareAsync(shared.Pack.Members, shared.Pack) : Task.CompletedTask,
            pack => (pack ?? OpenPack) is { Count: > 0 });
        AddFromFileCommand = new AsyncRelayCommand(async () =>
        {
            if (PickFileToOpen is { } pick && await pick() is { } path)
                await OpenFileAsync(path);
        });
        AddImportCommand = new RelayCommand(AddImport, () => Import is { CanAdd: true });
        CancelImportCommand = new RelayCommand(() => Import = null);
        ShowSharedFileCommand = new AsyncRelayCommand(() => _sharedFile is { } file && ShowInFolder is { } show ? show(file) : Task.CompletedTask);
        AddToComicCommand = new RelayCommand(AddToComic);
        DismissNoticeCommand = new RelayCommand(() => Tell(null));
    }

    // ---------------------------------------------------------------- giving

    /// <summary>Saves <paramref name="members"/> - and <paramref name="pack"/>, if it's a pack that's shared - as a file wherever the user says.</summary>
    public async Task ShareAsync(IReadOnlyList<AssetPackMember> members, AssetPack? pack = null)
    {
        Tell(null);
        var assets = _library.ToShare(members, pack);
        if (assets.Count == 0 || PickFileToSave is not { } pick)
            return;
        if (await pick(SuggestedFileName(assets)) is not { } path)
            return;
        if (!AssetShareFile.HasExtension(path))
            path += "." + AssetShareFile.Extension;
        try
        {
            Tell(T("Saving {0}…", Path.GetFileName(path)));
            var version = StanleyVersion;
            await Task.Run(() => AssetSharing.Write(path, assets, version));
            Tell(T("Saved {0}. Send it to anyone who has Stanley: they drop it on the window, or use Add from file… here.", Path.GetFileName(path)), sharedFile: path);
        }
        catch (ShareFileException e)
        {
            Fail($"{path}: {e.Reason}", T(e.Message), e);
        }
        catch (Exception e) when (MyAssetsLibrary.IsUnreadable(e))
        {
            Fail(path, T("Couldn't save {0}: {1}", Path.GetFileName(path), e.Message), e);
        }
    }

    private static string SuggestedFileName(SharedAssets assets)
    {
        var first = AssetPreview.Of(assets).First().Name;
        var name = assets.Pack?.Name ?? (assets.Count == 1 ? first : T("{0} and {1} more", first, assets.Count - 1));
        // Not only what this system minds: the file is going to someone else's.
        var plain = string.Concat(name.Select(c => char.IsControl(c) || "/\\:*?\"<>|".Contains(c) ? ' ' : c)).Trim(' ', '.');
        return $"{(plain.Length == 0 ? T("Stanley assets") : plain.Length > 80 ? plain[..80].Trim() : plain)}.{AssetShareFile.Extension}";
    }

    // ---------------------------------------------------------------- taking

    /// <summary>The shared file that's open, shown in the page's place; null for none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsImporting))]
    [NotifyCanExecuteChangedFor(nameof(AddImportCommand))]
    public partial AssetImport? Import { get; set; }

    public bool IsImporting => Import != null;

    partial void OnImportChanged(AssetImport? oldValue, AssetImport? newValue)
    {
        if (oldValue != null)
            oldValue.PropertyChanged -= OnImportChoices;
        if (newValue != null)
            newValue.PropertyChanged += OnImportChoices;
    }

    private void OnImportChoices(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => AddImportCommand.NotifyCanExecuteChanged();

    private int _opening;

    /// <summary>Opens a shared file to look at. One that's damaged, or worse, says so on the page, and changes nothing.</summary>
    public async Task OpenFileAsync(string path)
    {
        Import = null;
        Tell(null);
        var name = Path.GetFileName(path);
        try
        {
            Tell(T("Opening {0}…", name));
            var opening = ++_opening;
            var assets = await Task.Run(() => AssetSharing.Read(path));
            if (opening != _opening)
                return; // another was opened meanwhile
            Tell(null);
            _library.CheckForChanges();
            Import = new AssetImport(_library, assets, name);
        }
        catch (ShareFileException e)
        {
            Fail($"{path}: {e.Reason}", T("{0}: {1}", name, T(e.Message)), e);
        }
        catch (Exception e) when (MyAssetsLibrary.IsUnreadable(e))
        {
            Fail(path, T("Couldn't open {0}: {1}", name, e.Message), e);
        }
    }

    private void AddImport()
    {
        if (Import?.Add() is not { } added)
            return;
        Import = null;
        // What came in is what's shown next: its pack, or everything.
        if (added.Pack is { } id && _packs.FirstOrDefault(p => p.Id == id) is { } pack)
            Show(pack);
        else
            Show(MyAssetsFilter.All);
        _added = added;
        Tell(added.Count switch
        {
            0 => T("{0} added to My Assets.", added.Name),
            _ when added.Pack != null => Tn(added.Count, "{1}: {0} thing added to My Assets.", "{1}: {0} things added to My Assets.", added.Name),
            _ => T("{0} added to My Assets.", added.Name)
        }, keepsAdded: true);
    }

    private AddedAssets? _added;

    private void AddToComic()
    {
        if (_added is not { } added || Comic is not { } comic)
            return;
        if (comic.AddAll(added.Name, added.Members) > 0)
        {
            Tell(null);
            AddedToComic?.Invoke();
        }
        else
            Tell(T("This comic has them already - or the page has no panel to put them in."));
    }

    // ---------------------------------------------------------------- what happened

    private string? _sharedFile;

    /// <summary>What was just saved or added, on the page itself - the window's own notes are behind it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string? Notice { get; private set; }

    public bool HasNotice => Notice != null;

    public bool CanShowSharedFile => _sharedFile != null && ShowInFolder != null;

    /// <summary>What came from a file can go straight on to the comic - characters and groups: the galleries of the other kinds list them already.</summary>
    public bool CanAddToComic => Comic != null && _added is { } added && added.Members.Any(m => ComicPacks.GoesInAComic(m.Kind));

    private void Tell(string? text, string? sharedFile = null, bool keepsAdded = false)
    {
        Problem = null;
        _sharedFile = sharedFile;
        if (!keepsAdded)
            _added = null;
        Notice = text;
        NotifyNotice();
    }

    private void Fail(string forLog, string text, Exception e)
    {
        Tell(null);
        Problem = text;
        FileFailed?.Invoke(forLog, e);
    }

    private void NotifyNotice()
    {
        OnPropertyChanged(nameof(CanShowSharedFile));
        OnPropertyChanged(nameof(CanAddToComic));
    }
}
