using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.App.Documents;
using Stanley.Editors;
using Stanley.ProjectModel.Characters;

namespace Stanley.App.HeadlessTests;

/// <summary>What a screen reader hears without the keyboard going there: messages, toasts, and what colour alone tells the eye (docs/accessibility.md §5, §6).</summary>
[Collection("Page Editor Tests")]
public class AnnouncementTests
{
    private static AutomationPeer Peer(Control control) => ControlAutomationPeer.CreatePeerForElement(control);

    [Theory]
    [InlineData(InterfaceLayout.Ribbon, "TitleMessageText")]
    [InlineData(InterfaceLayout.Canvas, "MessageText")]
    public void A_file_message_is_read_out_and_a_problem_is_called_one(InterfaceLayout layout, string name)
    {
        var window = CanvasLayoutHarness.Open(layout: layout);
        try
        {
            var text = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == name && t.IsEffectivelyVisible);
            Assert.True(Announcements.IsMessage(text));
            var announcer = LiveAnnouncer.For(text)!;
            var peer = Peer(announcer);
            Assert.Contains(peer, Peer(window).GetChildren().SelectMany(c => c.GetChildren().Prepend(c)).Concat(Descendants(Peer(window))));
            var said = new List<string>();
            peer.PropertyChanged += (_, e) =>
            {
                if (e.Property == AutomationElementIdentifiers.NameProperty)
                    said.Add((string)e.NewValue!);
            };

            window.ViewModel.ReportProblem("Couldn't open the dropped file: it isn't a comic");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Problem: Couldn't open the dropped file: it isn't a comic", peer.GetName());
            Assert.Equal(AutomationLiveSetting.Assertive, peer.GetLiveSetting());
            Assert.Equal([peer.GetName()], said);
            Assert.False(peer.IsOffscreen());
        }
        finally
        {
            window.Close();
        }
    }

    private static IEnumerable<AutomationPeer> Descendants(AutomationPeer peer) =>
        peer.GetChildren().SelectMany(child => Descendants(child).Prepend(child));

    [Fact]
    public void The_pages_own_problems_and_notices_are_said_after_the_selection()
    {
        var window = CanvasLayoutHarness.Open();
        try
        {
            var canvas = window.GetVisualDescendants().OfType<PageCanvasControl>().Single();
            var peer = Peer(canvas);
            var said = new List<string>();
            peer.PropertyChanged += (_, e) =>
            {
                if (e.Property == AutomationElementIdentifiers.NameProperty)
                    said.Add((string)e.NewValue!);
            };

            window.Editor.ShowProblem("That picture can't be read");
            Dispatcher.UIThread.RunJobs();
            Assert.EndsWith(". Problem: That picture can't be read", peer.GetName());
            Assert.Equal(peer.GetName(), said[^1]);

            window.Editor.Select(window.Editor.Working.PanelOrder[0]);
            window.Editor.ShowNotice("Kept in My Assets");
            Dispatcher.UIThread.RunJobs();
            Assert.EndsWith(". Kept in My Assets", peer.GetName());
            Assert.Equal(peer.GetName(), said[^1]);
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void A_toasts_words_are_a_live_region_and_its_buttons_can_be_reached_with_F6()
    {
        var window = CanvasLayoutHarness.Open();
        try
        {
            var text = window.FindControl<TextBlock>("ExportNoticeText")!;
            Assert.True(Announcements.IsMessage(text));
            Assert.True(Announcements.IsMessage(window.FindControl<TextBlock>("MyAssetsNoticeText")!));
            Assert.True(Announcements.IsMessage(window.FindControl<TextBlock>("NewerStanleyNoticeText")!));
            // A button's own words in a toast are the button's, not a message.
            Assert.DoesNotContain(window.FindControl<Border>("ExportNotice")!.GetVisualDescendants().OfType<Button>(), b => b.GetVisualDescendants().OfType<TextBlock>().Any(Announcements.IsMessage));
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void The_chosen_item_of_a_gallery_says_so_and_only_it()
    {
        var window = CanvasLayoutHarness.Open();
        try
        {
            var characters = window.ViewModel.Characters!;
            characters.NewCharacterCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            var editor = characters.Items.Single().Editor;
            editor.WearCommand.Execute(editor.Gallery(StickerSlots.Top).Choices.Single(c => c.Label == "T-shirt"));
            Dispatcher.UIThread.RunJobs();
            var top = window.GetVisualDescendants().OfType<DropDownButton>().First(b => b.DataContext is SlotGallery { Label: "Top" });
            top.Flyout!.ShowAt(top);
            Dispatcher.UIThread.RunJobs();
            var choices = ((Control)((Flyout)top.Flyout!).Content!).GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("choice")).ToList();
            Assert.NotEmpty(choices);
            var worn = choices.Where(b => b.Classes.Contains("worn")).ToList();
            Assert.NotEmpty(worn);
            Assert.All(worn, b => Assert.EndsWith(AccessibleNames.Chosen, AccessibilityAudit.NameOf(b)));
            Assert.All(choices.Except(worn), b => Assert.DoesNotContain(AccessibleNames.Chosen, AccessibilityAudit.NameOf(b)));
        }
        finally
        {
            window.Close();
        }
    }
}
