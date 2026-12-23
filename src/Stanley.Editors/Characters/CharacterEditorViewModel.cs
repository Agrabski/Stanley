using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Stanley.Editing.Abstractions;
using Stanley.EditorFramework;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>
/// Edits one character's definition - for the POC, its body: a preset gallery and five
/// sliders (height, weight, muscle, head size, shoulders/hips), plus name and skin colour.
/// Like a page, each character has its own editor, all committing into the one shared
/// <see cref="EditorHistory"/>; every placed instance draws from the definition, so an
/// edit here shows up on every page at once (live, while a slider is still being dragged).
///
/// Sliders are gestures: the view calls <see cref="BeginSliderDrag"/> on press and
/// <see cref="EndSliderDrag"/> on release, so one drag is one undo step. A value set
/// outside a drag (keyboard, a spin box) is its own undo step.
/// </summary>
public sealed partial class CharacterEditorViewModel : EditorViewModel<CharacterDefinition>, IRenamablePane
{

	public CharacterEditorViewModel(EditorHistory history, CharacterDefinition initial, CharacterLibraryViewModel? library = null)
		: base(history, initial.Name, initial)
	{
		Library = library;
		Id = $"character-{initial.Id.Value}";
		CanClose = false;
		CanFloat = false;

		_presetSkin = initial.Skin;
		ApplyPresetCommand = new RelayCommand<BodyPresetChoice>(choice =>
			{
				if (choice != null)
					SetBody(BodyPresets.Shape(choice.Preset));
			}
		);
		SetSkinCommand = new RelayCommand<SkinSwatch>(swatch =>
			{
				if (swatch != null)
					SetSkin(swatch.Color);
			}
		);
		PickCustomSkinColorCommand = new RelayCommand<Control>(control =>
			{
				if (control != null)
					ColorMenus.ShowMoreColors(control, Working.Skin, color => SetSkin(color));
			}
		);
		BackToPageCommand = new RelayCommand(() => Library?.ReturnToPage(), () => Library != null);
		InitializeLook();
		InitializeHair();
		InitializeArt();
		InitializeLooks();
		InitializeModules();
		InitializeOwnShapes();
		InitializeMyAssets();
		InitializePoints();
		PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == nameof(Working))
			{
				if (IsDraggingArt)
					RaiseArtDragged();
				else
					RaiseCharacterChanged();
			}
		};
		if (library != null)
			library.CharactersChanged += () =>
			{
				OnPropertyChanged(nameof(LineUp));
				OnPropertyChanged(nameof(ShownLineUp));
			};
	}

	/// <summary>Everything the editor shows that follows the character: its sliders, its galleries (each choice a picture of the character), the Shapes and Module tabs.</summary>
	private void RaiseCharacterChanged()
	{
		RaiseBodyChanged();
		RaiseLookChanged();
		RaiseModulesChanged();
	}

	public CharacterLibraryViewModel? Library { get; }

	public CharacterId CharacterId => Committed.Id;

	/// <summary>The body-type gallery, previewed in this character's skin colour.</summary>
	public IReadOnlyList<BodyPresetChoice> Presets =>
		BodyPresets.All.Select(p => new BodyPresetChoice(p, BodyPresetName(p), Working with { Body = BodyPresets.Shape(p), Skeleton = new([]) })).ToList();

	public IReadOnlyList<SkinSwatch> SkinSwatches => Swatches;

	public IRelayCommand<BodyPresetChoice> ApplyPresetCommand { get; }
	public IRelayCommand<SkinSwatch> SetSkinCommand { get; }
	public IRelayCommand<Control> PickCustomSkinColorCommand { get; }

	/// <summary>"Close" in the ribbon, like Word's "Close Header and Footer": back to the page being worked on.</summary>
	public IRelayCommand BackToPageCommand { get; }

	// ---------------------------------------------------------------- name

	/// <summary>Renaming is one undo step (the ribbon's box commits on Enter / leaving it).</summary>
	public string Name
	{
		get => Working.Name;
		set
		{
			var name = (value ?? "").Trim();
			if (name.Length == 0 || name == Working.Name)
			{
				OnPropertyChanged();
				return;
			}
			Apply(EditResult<CharacterDefinition>.Success(Committed with { Name = name }));
		}
	}

	/// <summary>Double-clicking the tab renames the character itself.</summary>
	string IRenamablePane.TabName { get => Name; set => Name = value; }

	// ---------------------------------------------------------------- body sliders

	/// <summary>Height relative to an average adult, in percent (100 = average adult).</summary>
	public double HeightPercent
	{
		get => Math.Round(Working.Body.Height * 100);
		set => EditBody(b => b with { Height = value / 100 });
	}

	/// <summary>Weight: 0 slim - 100 heavy.</summary>
	public double Weight
	{
		get => Math.Round(Working.Body.Build * 100);
		set => EditBody(b => b with { Build = value / 100 });
	}

	public double Muscle
	{
		get => Math.Round(Working.Body.Muscle * 100);
		set => EditBody(b => b with { Muscle = value / 100 });
	}

	/// <summary>Head size, as "heads tall" (3 chibi - 9 heroic).</summary>
	public double HeadsTall
	{
		get => Math.Round(Working.Body.HeadsTall, 1);
		set => EditBody(b => b with { HeadsTall = value });
	}

	/// <summary>Shoulders vs hips: 0 broad shoulders - 100 wide hips.</summary>
	public double Frame
	{
		get => Math.Round(Working.Body.Frame * 100);
		set => EditBody(b => b with { Frame = value / 100 });
	}

	/// <summary>How tall, either kind of body: the status bar, and the Height sliders.</summary>
	public string HeightText => $"{Math.Round(CharacterRig.Height(Working) * 100):0}%";
	public string HeadsTallText => T("{0:0.#} heads", HeadsTall);

	/// <summary>A body type's name in the UI's language; in English it's the preset's own word.</summary>
	private static string BodyPresetName(BodyPreset preset) => preset switch
	{
		BodyPreset.Toddler => T("Toddler"),
		BodyPreset.Child => T("Child"),
		BodyPreset.Teen => T("Teen"),
		BodyPreset.Adult => T("Adult"),
		BodyPreset.Heavy => T("Heavy"),
		BodyPreset.Strong => T("Strong"),
		BodyPreset.Heroic => T("Heroic"),
		BodyPreset.Elderly => T("Elderly"),
		BodyPreset.Chibi => T("Chibi"),
		_ => preset.ToString()
	};

	public double MinHeightPercent => BodyShape.MinHeight * 100;
	public double MaxHeightPercent => BodyShape.MaxHeight * 100;
	public double MinHeadsTall => BodyShape.MinHeadsTall;
	public double MaxHeadsTall => BodyShape.MaxHeadsTall;

	public void BeginSliderDrag() => BeginGesture();

	public void EndSliderDrag()
	{
		CommitGesture();
		if (IsModular)
			OnPropertyChanged(nameof(CreatureChoices));
	}

	/// <summary>Applies <paramref name="edit"/> (which sets one value) to the body: a live preview inside a slider drag, otherwise one undo step.</summary>
	private void EditBody(Func<BodyShape, BodyShape> edit)
	{
		var body = edit(Working.Body).Normalized();
		if (body == Working.Body)
			return;
		var result = EditResult<CharacterDefinition>.Success(Working with { Body = body });
		if (IsGestureActive)
			UpdateGesture(result);
		else
			Apply(result);
	}

	public void SetBody(BodyShape body) =>
		Apply(EditResult<CharacterDefinition>.Success(Committed with { Body = body.Normalized() }));

	public void SetSkin(ColorValue color)
	{
		var slots = new SortedDictionary<string, ColorValue>(Committed.ColorSlots) { [CharacterDefinition.SkinSlot] = color };
		Apply(EditResult<CharacterDefinition>.Success(Committed with { ColorSlots = slots }));
	}

	private void RaiseBodyChanged()
	{
		Title = Working.Name;
		OnPropertyChanged(nameof(Name));
		OnPropertyChanged(nameof(HeightPercent));
		OnPropertyChanged(nameof(Weight));
		OnPropertyChanged(nameof(Muscle));
		OnPropertyChanged(nameof(HeadsTall));
		OnPropertyChanged(nameof(Frame));
		OnPropertyChanged(nameof(HeightText));
		OnPropertyChanged(nameof(HeadsTallText));
		if (Working.Skin != _presetSkin)
		{
			_presetSkin = Working.Skin;
			OnPropertyChanged(nameof(Presets));
		}
	}

	private ColorValue _presetSkin;

	// ---------------------------------------------------------------- view

	/// <summary>Whether the other characters stand faded beside this one, for comparing heights.</summary>
	public bool ShowLineUp
	{
		get;
		set
		{
			if (SetProperty(ref field, value))
				OnPropertyChanged(nameof(ShownLineUp));
		}
	} = true;

	/// <summary>Which way the stage shows the character (and the line-up): only a preview, not part of the character.</summary>
	public ViewAngle PreviewAngle
	{
		get;
		set
		{
			if (!SetProperty(ref field, value))
				return;
			OnPropertyChanged(nameof(IsFrontPreview));
			OnPropertyChanged(nameof(IsTurnedPreview));
			OnPropertyChanged(nameof(IsSidePreview));
			RaisePreviewPoseChanged();
		}
	} = ViewAngle.Front;

	public bool IsFrontPreview { get => PreviewAngle == ViewAngle.Front; set => PreviewAngle = value ? ViewAngle.Front : PreviewAngle; }
	public bool IsTurnedPreview { get => PreviewAngle == ViewAngle.ThreeQuarter; set => PreviewAngle = value ? ViewAngle.ThreeQuarter : PreviewAngle; }
	public bool IsSidePreview { get => PreviewAngle == ViewAngle.Profile; set => PreviewAngle = value ? ViewAngle.Profile : PreviewAngle; }

	/// <summary>What the stage draws beside the character: the line-up, or nobody.</summary>
	public IReadOnlyList<CharacterDefinition> ShownLineUp => ShowLineUp ? LineUp : [];

	/// <summary>The project's other characters, for the line-up.</summary>
	public IReadOnlyList<CharacterDefinition> LineUp =>
		Library?.InOrder.Where(c => c.Id != CharacterId).ToList() ?? [];

	public string Hint => _message ??
		DrawShapeHint ??
		ExpressionWarning ??
		(SelectedStickerWarning is { } gaps ? T("{0}: {1}", SelectedStickerName, gaps) : null) ??
		PointsHint ??
		ModuleHint ??
		T("Pick a body type and fine-tune it with the sliders; dress them {0}, and click something they wear to adjust it. Every panel this character is in updates as you go.", Where(T("on the Look tab"), T("under Look")));

	/// <summary>Where something is: on the ribbon's tabs (<paramref name="ribbon"/>) or in the canvas layout's inspector (<paramref name="canvas"/>).</summary>
	internal string Where(string ribbon, string canvas) => Library?.UsesInspector == true ? canvas : ribbon;

	private string? _message;

	/// <summary>Shows <paramref name="message"/> in the status bar instead of the usual hint (an import's report, say); null goes back to the hint.</summary>
	public void ShowMessage(string? message)
	{
		if (_message == message)
			return;
		_message = message;
		OnPropertyChanged(nameof(Hint));
	}

	internal static readonly IReadOnlyList<SkinSwatch> Swatches =
	[
		new(N("Porcelain"), ColorValue.FromHex("#fbe3d3")),
		new(N("Light"), CharacterDefinition.DefaultSkin),
		new(N("Tan"), ColorValue.FromHex("#d9a47c")),
		new(N("Olive"), ColorValue.FromHex("#c08a5b")),
		new(N("Brown"), ColorValue.FromHex("#94603b")),
		new(N("Dark"), ColorValue.FromHex("#5e3a24")),
		new(N("Grey"), ColorValue.FromHex("#c7cbd1")),
		new(N("Green"), ColorValue.FromHex("#9ccc8a")),
		new(N("Blue"), ColorValue.FromHex("#8fb8e8")),
	];
}