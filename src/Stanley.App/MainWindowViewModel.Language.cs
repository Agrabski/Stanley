using Stanley.App.Diagnostics;
using Stanley.Localization;
using static Stanley.Localization.Loc;

namespace Stanley.App;

/// <summary>One line of File › Options › Language: a language under its own name, or (a null <see cref="Code"/>) the operating system's.</summary>
public sealed record LanguageChoice(string? Code, string Name);

// File › Options › Language (docs/localisation.md §4): an app-level setting like the layout's, read once at
// start-up (Program), so a change here shows the next time Stanley starts - and says so the way Layout does.
public sealed partial class MainWindowViewModel
{
    private readonly string? _languageAtStart;

    /// <summary>"System default" (said in the language showing), then every language Stanley has, each in its own.</summary>
    public IReadOnlyList<LanguageChoice> LanguageChoices => field ??=
        [new LanguageChoice(null, T("System default")), .. Languages.All.Select(l => new LanguageChoice(l.Code, l.Name))];

    public LanguageChoice SelectedLanguage
    {
        get => LanguageChoices.FirstOrDefault(c => c.Code == _settings.Language) ?? LanguageChoices[0];
        set
        {
            // A ComboBox hands back null while its list is being swapped: not a choice.
            if (value is null || value.Code == _settings.Language)
                return;
            _settings.Language = value.Code;
            AppLog.Info($"UI language set to {value.Code ?? "the system's"} (applies on restart).");
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsLanguageRestartPending));
            RestartCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>The language picked in Options isn't the one this window started with: it takes a restart.</summary>
    public bool IsLanguageRestartPending => _settings.Language != _languageAtStart;
}
