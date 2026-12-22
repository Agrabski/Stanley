using Stanley.App.Documents;
using Xunit;

namespace Stanley.App.Tests;

/// <summary>Changed keyboard shortcuts (#139) in the settings file.</summary>
public class ShortcutSettingsTests
{
    [Fact]
    public void Changed_shortcuts_are_kept_and_ones_put_back_leave_the_file()
    {
        var path = Path.Combine(Path.GetTempPath(), "stanley-settings-" + Guid.NewGuid().ToString("N"));
        try
        {
            File.WriteAllLines(path, ["AutoSave=False", "Shortcut.FromALaterVersion=Ctrl+L"]);
            var settings = new AppSettings(path);
            settings.SetShortcuts(["Save", "Redo", "Pan"], new Dictionary<string, string> { ["Redo"] = "Ctrl+U, F9", ["Pan"] = "" });

            var again = new AppSettings(path);
            Assert.Equal("Ctrl+U, F9", again.Shortcuts["Redo"]);
            Assert.Equal("", again.Shortcuts["Pan"]);
            Assert.False(again.AutoSave);

            again.SetShortcuts(["Save", "Redo", "Pan"], new Dictionary<string, string>());
            Assert.Equal(["AutoSave=False", "Shortcut.FromALaterVersion=Ctrl+L"], File.ReadAllLines(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
