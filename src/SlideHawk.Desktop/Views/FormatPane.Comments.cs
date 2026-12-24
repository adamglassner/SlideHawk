using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>The comments pane and the link card.</summary>
public sealed partial class FormatPane
{
    public bool ShowResolved { get; set; }
    public int CommentCards { get; private set; }
    private TextBox? _newComment;

    /// <summary>Puts the cursor in the new-comment box.</summary>
    public void FocusNewComment() => Dispatcher.BeginInvoke(() => _newComment?.Focus(), System.Windows.Threading.DispatcherPriority.Loaded);

    private void CommentsPane()
    {
        var slide = Canvas.Slide;
        var sp = Card(Ic.Comments, "Comments");
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var close = ActionButton("Close", Ic.Dismiss, _editor.ToggleCommentsPane);
        DockPanel.SetDock(close, Dock.Right);
        top.Children.Add(close);
        var resolved = new CheckBox { Content = "Show resolved", IsChecked = ShowResolved, VerticalAlignment = VerticalAlignment.Center };
        resolved.Click += (_, _) => { ShowResolved = resolved.IsChecked == true; Show(); };
        top.Children.Add(resolved);
        sp.Children.Add(top);

        var on = Canvas.Selection.Count == 1 ? Canvas.Selection[0] : null;
        sp.Children.Add(Ui.Text(on != null ? $"New comment on {Label(on)}" : $"New comment on slide {slide.Number}", muted: true, size: 12).Also(t => { t.Margin = new Thickness(0, 0, 0, 4); t.TextTrimming = TextTrimming.CharacterEllipsis; }));
        _newComment = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 56, MaxHeight = 140, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, SpellCheck = { IsEnabled = App.Settings.SpellCheck } };
        System.Windows.Automation.AutomationProperties.SetName(_newComment, "New comment");
        var box = _newComment;
        void Post()
        {
            if (box.Text.Trim().Length == 0) return;
            CommentOps.Add(Doc, slide, on, box.Text);
        }
        box.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) { Post(); e.Handled = true; } };
        sp.Children.Add(box);
        sp.Children.Add(ActionButton("Post (Ctrl+Enter)", Ic.Send, Post).Also(b => { b.HorizontalAlignment = HorizontalAlignment.Right; b.Margin = new Thickness(0, 6, 0, 0); }));

        var threads = CommentOps.On(Doc.Pres, slide, ShowResolved);
        CommentCards = threads.Count;
        if (threads.Count == 0)
        {
            var empty = Card(Ic.Comment, "No comments here");
            empty.Children.Add(Ui.Wrap(Doc.Pres.Comments.Any(c => !c.Resolved)
                ? "Other slides have comments. Use Next comment on the Review tab to go to them."
                : "Leave a note for yourself or the people you share this with. Select something first to pin the comment to it.", muted: true, size: 12.5));
            return;
        }
        foreach (var c in threads) Thread(slide, c);
    }

    private void Thread(Slide slide, Comment c)
    {
        var sp = new StackPanel();
        var border = new Border { Style = Ui.S("Card"), Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 0, 0, 10), Child = sp, Opacity = c.Resolved ? 0.6 : 1 };
        _root.Children.Add(border);
        sp.Children.Add(Message(c.Author, c.Text, c.Created));
        var el = c.ElementId == null ? null : slide.Elements.FirstOrDefault(e => e.Id == c.ElementId);
        if (el != null)
        {
            var go = new Button { Style = Ui.S("LinkButton"), Content = "On " + Label(el), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(36, 2, 0, 0), FontSize = 12 };
            go.Click += (_, _) => Canvas.Select(el);
            sp.Children.Add(go);
        }
        foreach (var r in c.Replies) sp.Children.Add(Message(r.Author, r.Text, r.Created).Also(m => m.Margin = new Thickness(24, 10, 0, 0)));
        var reply = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 30, Margin = new Thickness(0, 10, 0, 0), ToolTip = "Reply (Ctrl+Enter to send)" };
        System.Windows.Automation.AutomationProperties.SetName(reply, "Reply");
        void Send() { if (reply.Text.Trim().Length > 0) CommentOps.Reply(Doc, c, reply.Text); }
        reply.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) { Send(); e.Handled = true; } };
        if (!c.Resolved) sp.Children.Add(reply);
        var actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        if (!c.Resolved) actions.Children.Add(ActionButton("Reply", Ic.Send, Send).Also(b => b.Margin = new Thickness(0, 0, 6, 6)));
        actions.Children.Add(ActionButton(c.Resolved ? "Reopen" : "Resolve", c.Resolved ? Ic.Repeat : Ic.CheckCircle, () => CommentOps.SetResolved(Doc, c, !c.Resolved)).Also(b => b.Margin = new Thickness(0, 0, 6, 6)));
        actions.Children.Add(ActionButton("Delete", Ic.Delete, () => CommentOps.Delete(Doc, c)).Also(b => b.Margin = new Thickness(0, 0, 6, 6)));
        sp.Children.Add(actions);
    }

    private static FrameworkElement Message(string author, string text, DateTime when)
    {
        var dock = new DockPanel();
        var avatar = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Top };
        avatar.SetResourceReference(Border.BackgroundProperty, "Brush.AccentSoft");
        avatar.Child = Ui.Text(CommentOps.Initials(author), size: 11.5, weight: FontWeights.Bold, brushKey: "Brush.Accent").Also(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; });
        DockPanel.SetDock(avatar, Dock.Left);
        dock.Children.Add(avatar);
        var body = new StackPanel();
        body.Children.Add(new TextBlock
        {
            Inlines =
            {
                new System.Windows.Documents.Run(author) { FontWeight = FontWeights.SemiBold },
                new System.Windows.Documents.Run("  " + CommentOps.Ago(when)) { FontSize = 11.5 }.Also(r => r.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Brush.TextMuted")),
            },
            FontSize = 12.5,
        }.Also(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text")));
        body.Children.Add(Ui.Wrap(text, size: 13).Also(t => t.Margin = new Thickness(0, 2, 0, 0)));
        dock.Children.Add(body);
        return dock;
    }

    /// <summary>The link on the selected thing, if any, with ways to change it.</summary>
    private void LinkCard(SlideElement e)
    {
        if (e.Role == "deco" && e.Locked) return;
        var sp = Card(Ic.Link, "Link");
        sp.Children.Add(Ui.Wrap(e.Link == null ? "Clicking this in the slide show does nothing special." : "Goes to: " + Links.Describe(e.Link, Doc.Pres), muted: e.Link == null, size: 12.5));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        row.Children.Add(ActionButton(e.Link == null ? "Add link" : "Change", Ic.Link, () => _editor.EditLink()).Also(b => b.Margin = new Thickness(0, 0, 6, 0)));
        if (e.Link != null) row.Children.Add(ActionButton("Remove", Ic.Dismiss, () => Canvas.Change(x => x.Link = null, x => x == e)));
        sp.Children.Add(row);
    }
}
