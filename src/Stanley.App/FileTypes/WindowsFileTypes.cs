using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using Stanley.App.Diagnostics;
using Velopack;

namespace Stanley.App.FileTypes;

/// <summary>
/// <see cref="ShareFileAssociation"/> on the real registry, for Velopack's install, update and
/// uninstall hooks. Those are killed after 15 seconds and a failing one can fail the install, so
/// these are a few registry writes and never throw: without them, dropping a file on the window
/// and Add from file… still work.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowsFileTypes
{
    private const string Classes = @"Software\Classes";

    /// <summary>Has to come before <see cref="VelopackApp.Run"/>, which runs a hook and exits when it's started for one.</summary>
    public static void AddHooks(VelopackApp velopack) => velopack
        .OnAfterInstallFastCallback(_ => Change(association => association.Register()))
        .OnAfterUpdateFastCallback(_ => Change(association => association.Register()))
        .OnBeforeUninstallFastCallback(_ => Change(association => association.Unregister()));

    private static void Change(Action<ShareFileAssociation> change)
    {
        try
        {
            if (Environment.ProcessPath is not { Length: > 0 } executable)
                return;
            change(new ShareFileAssociation(new ClassKeys(Registry.CurrentUser), new ClassKeys(Registry.LocalMachine), executable));
            SHChangeNotify(AssociationsChanged, 0, 0, 0); // Explorer keeps the old icons and programs until told
        }
        catch (Exception e)
        {
            AppLog.Initialize(AppPaths.LogsDirectory); // a hook runs before the app has
            AppLog.Warn("Couldn't change which program opens .stpack files.", e);
        }
    }

    private const int AssociationsChanged = 0x08000000; // SHCNE_ASSOCCHANGED

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, nint item1, nint item2);

    private sealed class ClassKeys(RegistryKey root) : IClassKeys
    {
        public string? Get(string key, string name = "")
        {
            using var opened = root.OpenSubKey($@"{Classes}\{key}");
            return opened?.GetValue(name) as string;
        }

        public IReadOnlyList<string> ValueNames(string key)
        {
            using var opened = root.OpenSubKey($@"{Classes}\{key}");
            return opened?.GetValueNames() ?? [];
        }

        public bool IsEmpty(string key)
        {
            using var opened = root.OpenSubKey($@"{Classes}\{key}");
            return opened is null or { ValueCount: 0, SubKeyCount: 0 };
        }

        public void Set(string key, string name, string value)
        {
            using var opened = root.CreateSubKey($@"{Classes}\{key}");
            opened.SetValue(name, value);
        }

        public void DeleteValue(string key, string name)
        {
            using var opened = root.OpenSubKey($@"{Classes}\{key}", writable: true);
            opened?.DeleteValue(name, throwOnMissingValue: false);
        }

        public void DeleteTree(string key) => root.DeleteSubKeyTree($@"{Classes}\{key}", throwOnMissingSubKey: false);
    }
}
