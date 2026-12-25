using CommunityToolkit.Mvvm.ComponentModel;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Ids;
using static Stanley.Localization.Loc;
namespace Stanley.Editors;

/// <summary>One entry in the Characters pane: a character's editor (which holds its definition and undo) plus how often it's placed.</summary>
public sealed partial class CharacterItem : ObservableObject
{

	public CharacterItem(CharacterEditorViewModel editor)
	{
		Editor = editor;
		editor.Item = this;
		InitializeMyAssetsCommands();
		editor.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == nameof(CharacterEditorViewModel.Working))
			{
				OnPropertyChanged(nameof(Name));
				OnPropertyChanged(nameof(Character));
				OnPropertyChanged(nameof(Details));
			}
		};
	}

	public CharacterEditorViewModel Editor { get; }

	public CharacterId Id => Editor.CharacterId;

	public string Name
	{
		get => Editor.Name;
		set
		{
			Editor.Name = value;
			IsEditingName = false;
		}

	}

	public CharacterDefinition Character => Editor.Working;

	/// <summary>How many panels (across every page) show this character.</summary>
	public int Usage
	{
		get;
		set
		{
			if (SetProperty(ref field, value))
				OnPropertyChanged(nameof(Details));
		}
	}

	public string Details => Usage == 0
		? T("{0:0}% tall · not placed", CharacterRig.Height(Editor.Working) * 100)
		: Tn(Usage, "{1:0}% tall · in {0} panel", "{1:0}% tall · in {0} panels", CharacterRig.Height(Editor.Working) * 100);

	public bool IsNotEditingName => !IsEditingName;

	/// <summary>Kept in My Assets - the star on its row.</summary>
	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(ShowsStar))]
	public partial bool IsKept { get; set; }

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(IsNotEditingName))]
	public partial bool IsEditingName { get; set; }
}