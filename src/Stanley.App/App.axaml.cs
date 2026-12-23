using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Stanley.App.Diagnostics;
using Stanley.Editors;
using Stanley.EditorFramework;

namespace Stanley.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AccessibleNames.Register(); // before any control exists: every one gets a name for screen readers
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            desktop.MainWindow = window;

            // A double-clicked .stpack: the argument Program let through, or on macOS an event, at any
            // time - launching included, but only once the event loop runs, so not before this.
            if (desktop.Args is [var file])
                window.OpenShareFile(file);
            if (this.TryGetFeature<IActivatableLifetime>() is { } activatable)
            {
                activatable.Activated += (_, e) =>
                {
                    if (AssetSharing.OpenedFile(e) is { } opened)
                        window.OpenShareFile(opened);
                };
            }

            // The canvas layout is compact throughout, like the tools it takes after. App-wide, so
            // only here at startup (the layout only ever changes with a restart), never in tests.
            if (window.ViewModel.IsCanvasActive && Styles.OfType<FluentTheme>().FirstOrDefault() is { } fluent)
                fluent.DensityStyle = DensityStyle.Compact;

            // An event handler that failed while waiting on something (a drop, a file picker) is caught
            // and shown where it happened; the comic is still there, so it's snapshotted just in case.
            Guarded.Log = (message, exception) =>
            {
                AppLog.Error(message, exception);
                try
                {
                    window.ViewModel.WriteRecoverySnapshot();
                }
                catch (Exception snapshotError)
                {
                    AppLog.Error("Couldn't write a crash-recovery snapshot.", snapshotError);
                }
            };

            // A bug on the UI thread: log it and snapshot the open comic for crash recovery,
            // then let it crash - carrying on in an unknown state risks corrupting the save.
            Dispatcher.UIThread.UnhandledException += (_, e) =>
            {
                AppLog.Error("Unhandled exception on the UI thread.", e.Exception);
                try
                {
                    window.ViewModel.WriteRecoverySnapshot();
                    AppLog.Info("Wrote a crash-recovery snapshot before exiting.");
                }
                catch (Exception snapshotError)
                {
                    AppLog.Error("Couldn't write a crash-recovery snapshot.", snapshotError);
                }
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
