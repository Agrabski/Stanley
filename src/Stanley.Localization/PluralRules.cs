namespace Stanley.Localization;

/// <summary>Which form of a counted phrase a language uses for a number (the CLDR's rules, for whole numbers).</summary>
public static class PluralRules
{
    /// <summary>How many forms a counted phrase has in <paramref name="language"/>.</summary>
    public static int Count(string language) => language switch
    {
        "pl" => 3,
        _ => 2
    };

    /// <summary>
    /// The index of the form for <paramref name="count"/>. Polish has three: 1 strona, then 2-4 strony
    /// (and 22-24, 32-34... but not 12-14), then stron for everything else (0, 5-21, 25-31...).
    /// Any other language is taken to have English's two.
    /// </summary>
    public static int Form(string language, long count)
    {
        var n = Math.Abs(count);
        return language switch
        {
            "pl" => n == 1 ? 0 : n % 10 is >= 2 and <= 4 && n % 100 is not (>= 12 and <= 14) ? 1 : 2,
            _ => n == 1 ? 0 : 1
        };
    }
}
