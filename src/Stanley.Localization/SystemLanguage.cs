using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Stanley.Localization;

/// <summary>
/// The language the operating system's own UI is in. Stanley is built with invariant globalization,
/// so <c>CultureInfo.CurrentUICulture</c> says nothing; this asks the system the way each one answers.
/// </summary>
public static class SystemLanguage
{
    /// <summary>The system UI language's two-letter code (<c>pl</c>, <c>en</c>), or null when it can't be told.</summary>
    public static string? Detect()
    {
        try
        {
            if (OperatingSystem.IsWindows())
                return FromWindowsLanguageId(GetUserDefaultUILanguage());
            return FromEnvironment(Environment.GetEnvironmentVariable)
                ?? (OperatingSystem.IsMacOS() ? FromMacDefaults() : null);
        }
        catch (Exception)
        {
            return null; // never worth failing to start over
        }
    }

    /// <summary>
    /// From a POSIX locale environment, in gettext's order: <c>LANGUAGE</c> (a colon-separated list, the first
    /// counts), then <c>LC_ALL</c>, <c>LC_MESSAGES</c>, <c>LANG</c>. <c>C</c> and <c>POSIX</c> name no language.
    /// </summary>
    public static string? FromEnvironment(Func<string, string?> variable)
    {
        foreach (var name in (string[])["LANGUAGE", "LC_ALL", "LC_MESSAGES", "LANG"])
        {
            var value = variable(name);
            if (string.IsNullOrWhiteSpace(value))
                continue;
            if (FromLocaleName(value.Split(':')[0]) is { } language)
                return language;
        }
        return null;
    }

    /// <summary>The language of a locale name: <c>pl_PL.UTF-8</c>, <c>pl-PL</c>, <c>pl</c> are all <c>pl</c>.</summary>
    public static string? FromLocaleName(string? locale)
    {
        if (string.IsNullOrWhiteSpace(locale))
            return null;
        var end = locale.AsSpan().Trim().IndexOfAny("_-.@");
        var language = (end < 0 ? locale.Trim() : locale.Trim()[..end]).ToLowerInvariant();
        return language.Length is 2 or 3 && language.All(char.IsAsciiLetter) ? language : null;
    }

    /// <summary>From a Windows LANGID: its low ten bits are the language. Only the ones Stanley comes in are named.</summary>
    public static string? FromWindowsLanguageId(int languageId) => (languageId & 0x3FF) switch
    {
        0x15 => Languages.Polish,
        0x09 => Languages.English,
        _ => null
    };

    /// <summary>macOS doesn't give a windowed app a locale environment; its preferred languages are in the user defaults (<c>("pl-PL", "en-GB")</c>).</summary>
    public static string? FromMacLanguages(string defaultsOutput)
    {
        var first = defaultsOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Trim('(', ')', ',', '"', ' '))
            .FirstOrDefault(line => line.Length > 0);
        return FromLocaleName(first);
    }

    private static string? FromMacDefaults()
    {
        using var process = Process.Start(new ProcessStartInfo("/usr/bin/defaults", ["read", "-g", "AppleLanguages"])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        });
        if (process is null)
            return null;
        var output = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(1500))
        {
            process.Kill();
            return null;
        }
        return FromMacLanguages(output.Result);
    }

    [DllImport("kernel32.dll")]
    private static extern ushort GetUserDefaultUILanguage();
}
