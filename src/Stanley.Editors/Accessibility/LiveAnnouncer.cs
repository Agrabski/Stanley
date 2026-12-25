using System.Runtime.CompilerServices;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace Stanley.Editors;

/// <summary>
/// The one voice a window's messages are read out through (docs/accessibility.md §6): a control
/// nobody sees, whose name is the last message and which is a live region, so a screen reader
/// says each new one - at once for a problem, when it's free for a notice. A text block can't do
/// this itself: its name is its text, so it couldn't be told apart as a problem except by its
/// colour. <see cref="Announcements"/> speaks through it; a window gets one with <see cref="Attach"/>.
/// </summary>
public sealed class LiveAnnouncer : Control
{
    private static readonly ConditionalWeakTable<TopLevel, LiveAnnouncer> Announcers = new();

    private LiveAnnouncer()
    {
        Width = 1;
        Height = 1;
        Opacity = 0;
        IsHitTestVisible = false;
        Focusable = false;
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
    }

    /// <summary>What was said last.</summary>
    public string Message { get; private set; } = "";

    /// <summary>Whether that was a problem, which interrupts.</summary>
    public bool IsProblem { get; private set; }

    /// <summary>Gives <paramref name="window"/> its announcer, living (unseen) in <paramref name="root"/>, the panel that fills it.</summary>
    public static LiveAnnouncer Attach(TopLevel window, Panel root)
    {
        if (Announcers.TryGetValue(window, out var existing))
            return existing;
        var announcer = new LiveAnnouncer();
        root.Children.Add(announcer);
        Announcers.Add(window, announcer);
        return announcer;
    }

    /// <summary>The announcer of the window <paramref name="control"/> is in, if it has one.</summary>
    public static LiveAnnouncer? For(Control control) =>
        TopLevel.GetTopLevel(control) is { } top && Announcers.TryGetValue(top, out var announcer) ? announcer : null;

    /// <summary>Has a screen reader say <paramref name="message"/>. The same words twice running are said twice.</summary>
    public void Say(string message, bool isProblem)
    {
        if (string.IsNullOrWhiteSpace(message))
            return;
        var before = Message;
        Message = message;
        IsProblem = isProblem;
        // Only if anything is listening: there's a peer once a screen reader has asked for one.
        ControlAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, before == message ? "" : before, message);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(LiveAnnouncer owner) : ControlAutomationPeer(owner)
    {
        protected override string GetNameCore() => owner.Message;

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.StatusBar;

        protected override string GetClassNameCore() => "LiveAnnouncer";

        protected override AutomationLiveSetting GetLiveSettingCore() => owner.IsProblem ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite;

        protected override bool IsContentElementCore() => true;

        protected override bool IsControlElementCore() => true;

        protected override bool IsOffscreenCore() => false;
    }
}
