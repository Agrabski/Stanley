using System.Reflection;

namespace Stanley.App;

internal static class AppVersion
{
    /// <summary>This Stanley's version, as a shared file says what it was made with: "1.2.3", without the commit.</summary>
    public static string Current =>
        (typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "").Split('+')[0];
}
