namespace Stanley.EditorFramework;

/// <summary>
/// Runs the body of an event handler that awaits something. Such a handler has to be
/// <c>async void</c>, and an exception leaving one goes to no caller: it lands on the UI thread's
/// dispatcher and takes the whole app down, for a failed drop or file picker. Here it's logged
/// and the user is told instead, in whatever line the view shows its problems in, and the app
/// carries on. So: no <c>async void</c> anywhere else - write the handler as an
/// <c>async Task</c> method and hand it to <see cref="Run"/>.
/// </summary>
public static class Guarded
{
    /// <summary>
    /// Where a failure is written down: a line on what was being done, and the exception. Set
    /// once by the app at startup (to its log; this project is below the one that has it).
    /// </summary>
    public static Action<string, Exception>? Log { get; set; }

    /// <summary>
    /// Runs <paramref name="body"/>; nothing it throws, before or after its first await, leaves here.
    /// </summary>
    /// <param name="doing">What it does, to follow "Couldn't": "add the dropped picture".</param>
    /// <param name="tell">Shows the user a problem ("Couldn't add the dropped picture: ..."); called where the handler was, on the UI thread.</param>
    public static void Run(Func<Task> body, string doing, Action<string>? tell) => _ = RunAsync(body, doing, tell);

    /// <summary><see cref="Run"/>, for a caller that waits for it to finish. Never throws, and never ends cancelled or faulted.</summary>
    public static async Task RunAsync(Func<Task> body, string doing, Action<string>? tell)
    {
        try
        {
            await body();
        }
        catch (OperationCanceledException)
        {
            // Called off, by the user or because what it was for went away: nothing to report.
        }
        catch (Exception e)
        {
            Report(e, doing, tell);
        }
    }

    private static void Report(Exception e, string doing, Action<string>? tell)
    {
        try
        {
            Log?.Invoke($"Couldn't {doing}: an exception left an event handler.", e);
        }
        catch (Exception)
        {
            // A log that can't be written to is no reason not to tell the user.
        }
        try
        {
            tell?.Invoke($"Couldn't {doing}: {e.Message}");
        }
        catch (Exception telling)
        {
            try
            {
                Log?.Invoke($"Couldn't show that problem ({doing}) either.", telling);
            }
            catch (Exception)
            {
            }
        }
    }
}
