using System.ComponentModel;
using System.Reflection;
using CommunityToolkit.Mvvm.Input;
using Stanley.App.Diagnostics;
using Stanley.Editors;
using Stanley.ProjectModel.Sharing;

namespace Stanley.App;

/// <summary>
/// The open comic and My Assets staying in step (docs/asset-packs.md §6.4): how many of the
/// things it uses have a newer version there, saving to it what's being changed everywhere,
/// and the note after a write, whose Undo reaches My Assets - the comic's own doesn't.
/// </summary>
public sealed partial class MainWindowViewModel
{
    /// <summary>How long the note about a write to My Assets stays before going away by itself.</summary>
    public static readonly TimeSpan MyAssetsNoticeDuration = TimeSpan.FromSeconds(15);

    private MyAssetsUpdates? _myAssetsUpdates;
    private MyAssetsWrite? _lastMyAssetsWrite;
    private IDisposable? _pendingMyAssetsNoticeHide;
    private bool _savingEverywhere;
    private string? _everywhereProblem;

    /// <summary>The comic uses something that has a newer version in My Assets - a quiet mark beside its name, which opens File › My Assets.</summary>
    public bool HasMyAssetsUpdates => _myAssetsUpdates?.HasItems ?? false;

    public string MyAssetsUpdatesText => _myAssetsUpdates?.Text ?? "";

    public int MyAssetsUpdatesCount => _myAssetsUpdates?.Items.Count ?? 0;

    public bool HasMyAssetsNotice => _lastMyAssetsWrite != null;

    public string MyAssetsNoticeText => _lastMyAssetsWrite?.Text ?? "";

    public bool CanUndoMyAssets => _lastMyAssetsWrite?.Undo != null;

    public IRelayCommand UndoMyAssetsCommand { get; }
    public IRelayCommand DismissMyAssetsNoticeCommand { get; }

    /// <summary>Looks for changes made to My Assets from outside - called when the window comes to the front.</summary>
    public Task CheckMyAssetsAsync() => MyAssets?.CheckForChangesAsync() ?? Task.CompletedTask;

    private void FollowMyAssets(EditorSession? session)
    {
        if (_myAssetsUpdates != null)
        {
            _myAssetsUpdates.PropertyChanged -= OnMyAssetsUpdatesChanged;
            _myAssetsUpdates.Dispose();
        }
        _myAssetsUpdates = session != null && MyAssets != null ? new MyAssetsUpdates(session, MyAssets) : null;
        if (_myAssetsUpdates != null)
            _myAssetsUpdates.PropertyChanged += OnMyAssetsUpdatesChanged;
        if (MyAssetsPage != null)
        {
            MyAssetsPage.Updates = _myAssetsUpdates;
            MyAssetsPage.Comic = session is null ? null : _navigator?.Packs;
        }
        OnMyAssetsUpdatesChanged(null, new PropertyChangedEventArgs(nameof(MyAssetsUpdates.HasItems)));
    }

    // ---------------------------------------------------------------- shared files (docs/asset-packs.md §10.3)

    private const string ShareFileTypeName = "Stanley assets";

    private void InitializeAssetSharing()
    {
        if (MyAssetsPage is not { } page)
            return;
        page.PickFileToSave = name => _dialogs.PickExportFileAsync("Share from My Assets", name, AssetShareFile.Extension, ShareFileTypeName);
        page.PickFileToOpen = () => _dialogs.PickOpenFileAsync("Add from file", AssetShareFile.Extension, ShareFileTypeName);
        if (_launcher is { } launcher)
            page.ShowInFolder = path => launcher.ShowInFolderAsync(path);
        page.StanleyVersion = (typeof(MainWindowViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "").Split('+')[0];
        page.FileFailed += (what, e) => AppLog.Error($"Shared file: {what}", e);
        page.AddedToComic += () => IsBackstageOpen = false;
    }

    /// <summary>A .stpack file dropped on the window, or double-clicked: File › My Assets, showing what's in it.</summary>
    public async Task OpenShareFileAsync(string path)
    {
        if (MyAssetsPage is not { } page)
            return;
        ShowBackstage(BackstagePage.MyAssets);
        await page.OpenFileAsync(path);
    }

    private void OnMyAssetsUpdatesChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(HasMyAssetsUpdates));
        OnPropertyChanged(nameof(MyAssetsUpdatesText));
        OnPropertyChanged(nameof(MyAssetsUpdatesCount));
    }

    private void ShowMyAssetsNotice(MyAssetsWrite write)
    {
        _pendingMyAssetsNoticeHide?.Dispose();
        DismissExportNotice(); // the same corner
        SetMyAssetsNotice(write);
        _pendingMyAssetsNoticeHide = _scheduler?.Schedule(MyAssetsNoticeDuration, DismissMyAssetsNotice);
    }

    private void DismissMyAssetsNotice()
    {
        _pendingMyAssetsNoticeHide?.Dispose();
        _pendingMyAssetsNoticeHide = null;
        SetMyAssetsNotice(null);
    }

    private void SetMyAssetsNotice(MyAssetsWrite? write)
    {
        _lastMyAssetsWrite = write;
        OnPropertyChanged(nameof(HasMyAssetsNotice));
        OnPropertyChanged(nameof(MyAssetsNoticeText));
        OnPropertyChanged(nameof(CanUndoMyAssets));
    }

    private void UndoMyAssets()
    {
        var write = _lastMyAssetsWrite;
        DismissMyAssetsNotice();
        try
        {
            write?.Undo?.Invoke();
        }
        catch (Exception e) when (IsFileProblem(e))
        {
            AppLog.Error("Couldn't undo a write to My Assets.", e);
            ShowProblem($"Couldn't undo that in My Assets: {e.Message}");
        }
    }

    /// <summary>Before the comic is written, so what it records about My Assets is up to date. A problem there never stops the comic from being saved.</summary>
    private void SaveEverywhere()
    {
        _everywhereProblem = null;
        _savingEverywhere = true;
        try
        {
            _characters?.SaveEverywhere();
        }
        finally
        {
            _savingEverywhere = false;
        }
    }

    /// <summary>After the save's own message, which would have replaced it.</summary>
    private void TellEverywhereProblem()
    {
        if (_everywhereProblem is { } problem)
            ShowProblem(problem);
        _everywhereProblem = null;
    }

    private void OnKeepFailed(string message)
    {
        if (_savingEverywhere)
            _everywhereProblem = message; // no File view popping up over the page because of an AutoSave
        else
            ShowError(message);
    }
}
