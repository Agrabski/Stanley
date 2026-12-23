using System.Text.RegularExpressions;
using Xunit;

namespace Stanley.EditorFramework.Tests;

/// <summary><see cref="Guarded"/>: what an event handler that awaits is run through, so that nothing it throws takes the app down.</summary>
[Collection("Guarded.Log")]
public sealed partial class GuardedTests : IDisposable
{
    private readonly Action<string, Exception>? _before = Guarded.Log;
    private readonly List<(string Message, Exception Exception)> _logged = [];
    private readonly List<string> _told = [];

    public GuardedTests() => Guarded.Log = (message, exception) => _logged.Add((message, exception));

    public void Dispose() => Guarded.Log = _before;

    [Fact]
    public async Task What_a_handler_throws_after_waiting_is_logged_and_told_not_thrown()
    {
        await Guarded.RunAsync(async () =>
        {
            await Task.Yield();
            throw new InvalidOperationException("the disk went away");
        }, "add the picture", _told.Add);

        Assert.Equal(["Couldn't add the picture: the disk went away"], _told);
        var (message, exception) = Assert.Single(_logged);
        Assert.Contains("add the picture", message, StringComparison.Ordinal);
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public async Task What_it_throws_before_waiting_for_anything_is_too()
    {
        await Guarded.RunAsync(() => throw new NullReferenceException("nothing there"), "share that", _told.Add);
        Guarded.Run(() => throw new NullReferenceException("nothing there"), "share that", _told.Add); // the form handlers use: nothing to wait on

        Assert.Equal(["Couldn't share that: nothing there", "Couldn't share that: nothing there"], _told);
        Assert.Equal(2, _logged.Count);
    }

    [Fact]
    public async Task A_handler_that_was_called_off_is_nothing_to_tell_anyone()
    {
        await Guarded.RunAsync(() => Task.FromCanceled(new CancellationToken(canceled: true)), "open that", _told.Add);
        await Guarded.RunAsync(async () =>
        {
            await Task.Yield();
            throw new OperationCanceledException();
        }, "open that", _told.Add);

        Assert.Empty(_told);
        Assert.Empty(_logged);
    }

    [Fact]
    public async Task One_that_goes_well_says_nothing()
    {
        var ran = false;

        await Guarded.RunAsync(async () =>
        {
            await Task.Yield();
            ran = true;
        }, "open that", _told.Add);

        Assert.True(ran);
        Assert.Empty(_told);
        Assert.Empty(_logged);
    }

    [Fact]
    public async Task Nowhere_to_tell_the_user_or_a_log_or_a_message_line_that_fails_is_still_no_crash()
    {
        await Guarded.RunAsync(() => throw new InvalidOperationException("first"), "do that", tell: null);
        Assert.Single(_logged);

        await Guarded.RunAsync(() => throw new InvalidOperationException("second"), "do that", _ => throw new InvalidOperationException("the view is gone"));
        Assert.Equal(3, _logged.Count); // the problem, and that it couldn't be shown
        Assert.Equal("the view is gone", _logged[^1].Exception.Message);

        Guarded.Log = (_, _) => throw new IOException("the log is full");
        await Guarded.RunAsync(() => throw new InvalidOperationException("third"), "do that", _told.Add);
        await Guarded.RunAsync(() => throw new InvalidOperationException("fourth"), "do that", _ => throw new InvalidOperationException("the view is gone"));
        Assert.Equal(["Couldn't do that: third"], _told);

        Guarded.Log = null;
        await Guarded.RunAsync(() => throw new InvalidOperationException("fifth"), "do that", _told.Add);
        Assert.Equal(2, _told.Count);
    }

    [GeneratedRegex(@"\basync\s+void\b")]
    private static partial Regex AsyncVoid();

    /// <summary>The rule <see cref="Guarded"/> is there for: an <c>async void</c> anywhere in the app is a crash waiting for its first exception.</summary>
    [Fact]
    public void No_handler_in_the_app_is_async_void()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "Stanley.slnx")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        var separator = Path.DirectorySeparatorChar;

        var offenders = Directory.EnumerateFiles(Path.Combine(directory.FullName, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{separator}obj{separator}", StringComparison.Ordinal) && !file.Contains($"{separator}bin{separator}", StringComparison.Ordinal))
            .SelectMany(file => File.ReadLines(file).Select((line, index) => (file, line, index))
                .Where(l => AsyncVoid().IsMatch(l.line) && !l.line.TrimStart().StartsWith("//", StringComparison.Ordinal)))
            .Select(l => $"{Path.GetRelativePath(directory.FullName, l.file)}:{l.index + 1}")
            .ToList();

        Assert.True(offenders.Count == 0, "Write these as async Task methods run through Guarded.Run (Stanley.EditorFramework): " + string.Join(", ", offenders));
    }
}
