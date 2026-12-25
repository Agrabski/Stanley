using Stanley.Localization;
using Xunit;

namespace Stanley.EditorFramework.Tests;

/// <summary><see cref="Guarded"/> in another language (docs/localisation.md §3): the user is told in theirs, the log stays in English.</summary>
[Collection("Guarded.Log")]
public sealed class GuardedLanguageTests : IDisposable
{
    private static readonly Catalogue Polish = Catalogue.FromJson("pl", """
        {
          "Couldn't {0}: {1}": "Nie udało się {0}: {1}",
          "share that": "tego udostępnić",
          "open {0}": "otworzyć pliku {0}"
        }
        """);

    private readonly Action<string, Exception>? _before = Guarded.Log;
    private readonly List<string> _logged = [];
    private readonly List<string> _told = [];

    public GuardedLanguageTests() => Guarded.Log = (message, _) => _logged.Add(message);

    public void Dispose() => Guarded.Log = _before;

    [Fact]
    public async Task The_user_is_told_in_their_language_and_the_log_in_English()
    {
        using var polish = Loc.Scope(Polish);

        await Guarded.RunAsync(() => throw new InvalidOperationException("brak dysku"), Loc.N("share that"), _told.Add);

        Assert.Equal(["Nie udało się tego udostępnić: brak dysku"], _told);
        Assert.StartsWith("Couldn't share that:", Assert.Single(_logged));
    }

    [Fact]
    public async Task What_fills_the_phrase_in_goes_to_both()
    {
        await Guarded.RunAsync(() => throw new InvalidOperationException("gone"), Loc.N("open {0}"), _told.Add, "crew.stpack");
        using (Loc.Scope(Polish))
            await Guarded.RunAsync(() => throw new InvalidOperationException("gone"), Loc.N("open {0}"), _told.Add, "crew.stpack");

        Assert.Equal(["Couldn't open crew.stpack: gone", "Nie udało się otworzyć pliku crew.stpack: gone"], _told);
        Assert.All(_logged, line => Assert.StartsWith("Couldn't open crew.stpack:", line));
    }

    [Fact]
    public async Task A_phrase_with_braces_and_nothing_to_fill_them_is_said_as_it_is()
    {
        await Guarded.RunAsync(() => throw new InvalidOperationException("gone"), "read {title}", _told.Add);

        Assert.Equal(["Couldn't read {title}: gone"], _told);
    }
}
