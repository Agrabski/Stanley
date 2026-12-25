using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Threading;

namespace Stanley.Editors;

/// <summary>
/// Reads the app's messages out (docs/accessibility.md §6): the line saying what a file
/// operation just did (<c>TextBlock.message</c>, <c>TextBlock.titleMessage</c>) and the words of
/// a toast (anything in a <c>Border.toast</c>) are said through the window's
/// <see cref="LiveAnnouncer"/> when they change or appear, without the keyboard going there. A
/// problem - red to the eye, by the <c>problem</c> class - is called one in words and
/// interrupts; a notice waits its turn.
/// Registered once, with <see cref="AccessibleNames"/>; nothing to write on a new message but
/// its class.
/// </summary>
public static class Announcements
{
    private static readonly AttachedProperty<bool> WatchedProperty =
        AvaloniaProperty.RegisterAttached<TextBlock, bool>("Watched", typeof(Announcements));

    private static bool _registered;

    public static void Register()
    {
        if (_registered)
            return;
        _registered = true;
        Control.LoadedEvent.AddClassHandler<TextBlock>((text, _) => Watch(text));
        TextBlock.TextProperty.Changed.AddClassHandler<TextBlock>((text, _) =>
        {
            if (text.GetValue(WatchedProperty))
                Say(text);
        });
        // A toast showing: its words were set while it was hidden, when nobody could be told.
        Visual.IsVisibleProperty.Changed.AddClassHandler<Border>((border, e) =>
        {
            if (e.NewValue is true && border.Classes.Contains("toast"))
                foreach (var text in border.GetLogicalDescendants().OfType<TextBlock>())
                    if (text.GetValue(WatchedProperty))
                        Say(text);
        });
    }

    /// <summary>Whether <paramref name="text"/> is a message to read out: by its class, or by being in a toast.</summary>
    public static bool IsMessage(TextBlock text) =>
        text.Classes.Contains("message") || text.Classes.Contains("titleMessage")
        || text.GetLogicalAncestors().Take(4).OfType<Border>().Any(border => border.Classes.Contains("toast")) && text.Parent is not Button;

    private static void Watch(TextBlock text)
    {
        if (text.GetValue(WatchedProperty) || !IsMessage(text))
            return;
        text.SetValue(WatchedProperty, true);
        text.Classes.CollectionChanged += (_, _) => Say(text); // .problem comes and goes
        Say(text);
    }

    /// <summary>What a screen reader is told <paramref name="text"/> says: its words, called a problem if it is one.</summary>
    public static string Spoken(TextBlock text) =>
        string.IsNullOrWhiteSpace(text.Text) ? "" : (text.Classes.Contains("problem") ? SelectionSpeech.ProblemPrefix : "") + text.Text;

    private static readonly AttachedProperty<string?> SaidProperty =
        AvaloniaProperty.RegisterAttached<TextBlock, string?>("Said", typeof(Announcements));

    private static void Say(TextBlock text)
    {
        var spoken = Spoken(text);
        if (text.GetValue(SaidProperty) == spoken)
            return;
        text.SetValue(SaidProperty, spoken);
        // Said once things have settled: the class and the words change one after the other, and a toast's words before it shows.
        Dispatcher.UIThread.Post(() =>
        {
            if (text.GetValue(SaidProperty) != spoken || spoken.Length == 0 || !text.IsEffectivelyVisible)
            {
                if (!text.IsEffectivelyVisible)
                    text.ClearValue(SaidProperty); // to be said when it does show
                return;
            }
            var problem = text.Classes.Contains("problem");
            if (LiveAnnouncer.For(text) is { } announcer)
                announcer.Say(spoken, problem);
            else // a window without a voice of its own: the text itself is the live region
                AutomationProperties.SetLiveSetting(text, problem ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);
        }, DispatcherPriority.Background);
    }
}
