using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stanley.Editing;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>
/// A character and My Assets staying in step (docs/asset-packs.md §6.4): the mark on its row in
/// the Characters pane, and the note in its editor. <see cref="CharacterLibraryViewModel"/>
/// works all of it out and does it.
/// </summary>
public sealed partial class CharacterItem
{
	/// <summary>How this comic's copy stands to the one in My Assets.</summary>
	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(ShowsStar), nameof(StarOpacity), nameof(StarTip), nameof(IsChangedJustHere), nameof(ShowsMyAssetsBar))]
	public partial KeptState KeptState { get; internal set; }

	/// <summary>My Assets' newer version beside this one, while there is one to decide about.</summary>
	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(ShowsStar), nameof(HasUpdate), nameof(ShowsMyAssetsBar))]
	public partial AssetUpdate? Update { get; internal set; }

	public bool HasUpdate => Update != null;

	/// <summary>The star gives way to the "Updated" mark.</summary>
	public bool ShowsStar => IsKept && !HasUpdate;

	public double StarOpacity => KeptState == KeptState.ChangedHere ? 0.4 : 1;

	public string StarTip => KeptState == KeptState.ChangedHere
		? T("Kept in My Assets, but changed just in this comic - right-click to save it there too")
		: T("Kept in My Assets - you can add this character to any comic");

	/// <summary>Just changed, for the first time since it matched My Assets: the bar asks whether that's just here or everywhere. Leaving it unanswered means just here.</summary>
	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(IsChangedJustHere), nameof(ShowsMyAssetsBar), nameof(MyAssetsQuestion))]
	public partial bool IsAskingWhere { get; internal set; }

	/// <summary>The user chose Everywhere: until the comic is closed or they stop it, saving the comic saves the character to My Assets too.</summary>
	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(IsChangedJustHere), nameof(ShowsMyAssetsBar), nameof(EverywhereText))]
	public partial bool IsChangingEverywhere { get; internal set; }

	/// <summary>The bar's quiet line, once the question is answered or was never asked.</summary>
	public bool IsChangedJustHere => KeptState == KeptState.ChangedHere && !IsAskingWhere && !IsChangingEverywhere;

	public bool ShowsMyAssetsBar => HasUpdate || IsAskingWhere || IsChangingEverywhere || IsChangedJustHere;

	public string MyAssetsQuestion => T("{0} is kept in My Assets. Make changes", Name);

	public string EverywhereText => T("Changes to {0} also go to My Assets when the comic is saved", Name);

	public IRelayCommand SaveToMyAssetsCommand { get; private set; } = null!;
	public IRelayCommand JustHereCommand { get; private set; } = null!;
	public IRelayCommand EverywhereCommand { get; private set; } = null!;
	public IRelayCommand StopEverywhereCommand { get; private set; } = null!;

	private void InitializeMyAssetsCommands()
	{
		SaveToMyAssetsCommand = new RelayCommand(() => Editor.Library?.KeepInMyAssets(this));
		JustHereCommand = new RelayCommand(() => Editor.Library?.ChangeJustHere(this));
		EverywhereCommand = new RelayCommand(() => Editor.Library?.ChangeEverywhere(this));
		StopEverywhereCommand = new RelayCommand(() => Editor.Library?.StopChangingEverywhere(this));
	}
}
