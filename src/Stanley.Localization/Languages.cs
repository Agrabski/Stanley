namespace Stanley.Localization;

/// <summary>The languages Stanley's UI comes in. Adding one: a folder of catalogues under <c>Languages/</c>, a line here and its plural rule in <see cref="PluralRules"/> (docs/localisation.md §5).</summary>
public static class Languages
{
    public const string English = "en";
    public const string Polish = "pl";

    /// <summary>Every language there is, each with its own name for itself (never translated: someone who can't read the UI has to find theirs).</summary>
    public static IReadOnlyList<(string Code, string Name)> All { get; } =
    [
        (English, "English"),
        (Polish, "Polski")
    ];

    /// <summary>Whether <paramref name="code"/> is one of <see cref="All"/>.</summary>
    public static bool IsKnown(string? code) => All.Any(l => l.Code == code);

    /// <summary>
    /// The language to show: <paramref name="chosen"/> (File › Options › Language) when it's one Stanley has,
    /// otherwise the operating system's when Stanley has that, otherwise English.
    /// </summary>
    public static string Resolve(string? chosen, string? system) =>
        IsKnown(chosen) ? chosen! : IsKnown(system) ? system! : English;
}
