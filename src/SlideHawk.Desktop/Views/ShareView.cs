using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>
/// Share &amp; review: the accessibility checker with quick fixes, every comment in the presentation, version history
/// (open or restore an earlier save), comparing with another presentation, and ways to send it.
/// </summary>
public sealed class ShareView : UserControl
{
    private readonly DocumentSession _doc;
    private readonly StackPanel _root = new();
    private string _commentFilter = "Open";
    public int IssueCount { get; private set; }
    public int VersionCount { get; private set; }
    public int ThreadCount { get; private set; }
    public List<SlideDiff>? LastCompare { get; private set; }
    private Presentation? _theirs;
    private string? _theirsName;

    public ShareView(DocumentSession doc)
    {
        _doc = doc;
        Content = _root;
        Build();
        Loaded += (_, _) => { _doc.Changed += OnChanged; _doc.Reloaded += Build; };
        Unloaded += (_, _) => { _doc.Changed -= OnChanged; _doc.Reloaded -= Build; };
    }

    private void OnChanged(string? _) => Build();
    private Presentation P => _doc.Pres;

    private void Build()
    {
        _root.Children.Clear();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 20) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(EditorView.LabeledButton("Export…", Ic.Export, "GhostButton", "PDF, pictures or a PowerPoint copy to send (Ctrl+Shift+E)", () => MainWindow.Instance?.Export()).Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
        actions.Children.Add(EditorView.LabeledButton("Compare…", Ic.Compare, "PrimaryButton", "Compare with another presentation", () => CompareWith(null)));
        DockPanel.SetDock(actions, Dock.Right);
        head.Children.Add(actions);
        var titles = new StackPanel();
        titles.Children.Add(new TextBlock { Text = "Share & review", Style = Ui.S("PageTitle") });
        int open = P.Comments.Count(c => !c.Resolved);
        titles.Children.Add(new TextBlock { Text = $"{_doc.DisplayName}  ·  {open} open comment{(open == 1 ? "" : "s")}  ·  {VersionHistory.List(_doc.FilePath).Count} saved versions", Style = Ui.S("Muted"), FontSize = 14, Margin = new Thickness(0, 4, 0, 0) });
        head.Children.Add(titles);
        _root.Children.Add(head);

        if (LastCompare != null && _theirs != null) _root.Children.Add(CompareCard());
        _root.Children.Add(AccessibilityCard());
        var row = new Grid { Margin = new Thickness(0, 0, 0, 18) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(CommentsCard().At(0));
        row.Children.Add(HistoryCard().At(2));
        _root.Children.Add(row);
    }

    // ----- Accessibility -----

    private FrameworkElement AccessibilityCard()
    {
        var issues = A11yChecker.Check(P);
        IssueCount = issues.Count;
        var sp = new StackPanel();
        int errors = issues.Count(i => i.Severity == A11ySeverity.Error), warnings = issues.Count(i => i.Severity == A11ySeverity.Warning), tips = issues.Count(i => i.Severity == A11ySeverity.Tip);
        sp.Children.Add(Ui.CardHeader(Ic.Accessibility, "Accessibility", issues.Count == 0 ? "All clear" : $"{errors} error{(errors == 1 ? "" : "s")} · {warnings} warning{(warnings == 1 ? "" : "s")} · {tips} tip{(tips == 1 ? "" : "s")}"));
        if (issues.Count == 0)
        {
            sp.Children.Add(Ui.Wrap("No problems found. Every picture and chart has alt text, every slide has a title, and the text is easy to read.", muted: true, size: 13));
            return Ui.Card(sp).Also(c => c.Margin = new Thickness(0, 0, 0, 18));
        }
        sp.Children.Add(Ui.Wrap("Fix these so people using screen readers, or sitting at the back of the room, get everything your slides say.", muted: true, size: 12.5).Also(t => t.Margin = new Thickness(0, -6, 0, 12)));
        foreach (var issue in issues.Take(30)) sp.Children.Add(IssueRow(issue));
        if (issues.Count > 30) sp.Children.Add(Ui.Text($"…and {issues.Count - 30} more. Fix these first, then the list updates.", muted: true, size: 12));
        return Ui.Card(sp).Also(c => c.Margin = new Thickness(0, 0, 0, 18));
    }

    private FrameworkElement IssueRow(A11yIssue i)
    {
        var color = i.Severity switch { A11ySeverity.Error => Color.FromRgb(200, 60, 50), A11ySeverity.Warning => Color.FromRgb(214, 150, 20), _ => Color.FromRgb(60, 120, 200) };
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(4, 6, 0, 0) }.At(0));
        var thumb = new Button { Style = Ui.S("CardButton"), VerticalAlignment = VerticalAlignment.Top, ToolTip = "Go to this slide" };
        thumb.Content = new Border { CornerRadius = new CornerRadius(5), ClipToBounds = true, Width = 100, Child = SlideRenderer.View(i.Slide, 100) };
        thumb.Click += (_, _) => GoTo(i);
        grid.Children.Add(thumb.At(1));
        var text = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
        text.Children.Add(Ui.Text($"{i.Title}  ·  slide {i.Slide.Number}{(i.Element != null ? "  ·  " + FormatPane.Label(i.Element) : "")}", size: 13.5, weight: FontWeights.SemiBold).Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis));
        text.Children.Add(Ui.Wrap(i.Detail, muted: true, size: 12.5).Also(t => t.Margin = new Thickness(0, 2, 0, 6)));
        text.Children.Add(Fix(i));
        grid.Children.Add(text.At(2));
        return grid;
    }

    private FrameworkElement Fix(A11yIssue i)
    {
        var row = new DockPanel();
        switch (i.Kind)
        {
            case A11yKind.AltText or A11yKind.VideoAlt or A11yKind.EmptyLink when i.Element != null:
            {
                var box = new TextBox { Text = SuggestAlt(i.Element), MinWidth = 260 };
                System.Windows.Automation.AutomationProperties.SetName(box, "Alt text");
                var save = EditorView.LabeledButton("Save alt text", Ic.Check, "GhostButton", "Describe it for screen readers", () =>
                {
                    if (box.Text.Trim().Length == 0) return;
                    i.Element.AltText = box.Text.Trim();
                    _doc.Commit(i.Slide.Id);
                });
                save.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(save, Dock.Right);
                row.Children.Add(save);
                row.Children.Add(box);
                return row;
            }
            case A11yKind.Title:
            {
                var box = new TextBox { MinWidth = 260 };
                System.Windows.Automation.AutomationProperties.SetName(box, "Slide title");
                var save = EditorView.LabeledButton("Add title", Ic.Check, "GhostButton", "Give the slide a title", () =>
                {
                    if (box.Text.Trim().Length == 0) return;
                    OutlineOps.SetTitle(i.Slide, box.Text);
                    _doc.Commit(i.Slide.Id);
                });
                save.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(save, Dock.Right);
                row.Children.Add(save);
                row.Children.Add(box);
                return row;
            }
            case A11yKind.TableHeader when i.Element is TableElement t:
                row.Children.Add(EditorView.LabeledButton("Turn on the header row", Ic.Table, "GhostButton", "Use the first row as column headings", () => { t.HeaderRow = true; _doc.Commit(i.Slide.Id); }).Also(b => b.HorizontalAlignment = HorizontalAlignment.Left));
                return row;
            case A11yKind.Contrast when i.Element is TextFrame tf:
            {
                var bar = new StackPanel { Orientation = Orientation.Horizontal };
                bar.Children.Add(EditorView.LabeledButton("Use the theme's text color", Ic.Color, "GhostButton", "Usually the easiest fix", () => { tf.Color = "text"; tf.ForEachRun(r => r.Color = null); _doc.Commit(i.Slide.Id); }).Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
                bar.Children.Add(EditorView.LabeledButton("Go to slide", Ic.ArrowRight, "GhostButton", "Change it yourself", () => GoTo(i)));
                row.Children.Add(bar);
                return row;
            }
            default:
                row.Children.Add(EditorView.LabeledButton("Go to slide", Ic.ArrowRight, "GhostButton", "Open it in the Slides view", () => GoTo(i)).Also(b => b.HorizontalAlignment = HorizontalAlignment.Left));
                return row;
        }
    }

    private static string SuggestAlt(SlideElement e) => e switch
    {
        PictureElement { Illustration: not PictureKind.None } p => $"Illustration of {p.Illustration.ToString().ToLowerInvariant()}",
        ChartElement c => $"{c.Chart} chart of {string.Join(", ", c.Series.Select(s => s.Name))} by {string.Join(", ", c.Categories.Take(4))}",
        MediaClip m => $"Video: {Path.GetFileNameWithoutExtension(m.FileName)}",
        _ => "",
    };

    private static void GoTo(A11yIssue i)
    {
        var el = i.Element;
        MainWindow.Instance?.WithSlideEditor(i.Slide, e => { if (el != null && e.Current.Elements.FirstOrDefault(x => x.Id == el.Id) is SlideElement mine) e.Canvas.Select(mine); });
    }

    // ----- Comments -----

    private FrameworkElement CommentsCard()
    {
        var sp = new StackPanel();
        int open = P.Comments.Count(c => !c.Resolved);
        sp.Children.Add(Ui.CardHeader(Ic.Comments, "Comments", $"{open} open · {P.Comments.Count - open} resolved"));
        var filter = HawkDialog.Choices(["Open", "Resolved", "All"], Array.IndexOf(new[] { "Open", "Resolved", "All" }, _commentFilter));
        filter.Changed += () => { _commentFilter = new[] { "Open", "Resolved", "All" }[filter.SelectedIndex]; Build(); };
        sp.Children.Add(filter.Also(f => f.Margin = new Thickness(0, 0, 0, 10)));
        var list = P.Comments.Where(c => _commentFilter == "All" || c.Resolved == (_commentFilter == "Resolved"))
            .OrderBy(c => P.Slides.FindIndex(s => s.Id == c.SlideId)).ThenBy(c => c.Created).ToList();
        ThreadCount = list.Count;
        if (list.Count == 0)
            sp.Children.Add(Ui.Wrap(P.Comments.Count == 0 ? "No comments yet. Open a slide and choose Review › New comment to leave one." : "Nothing here with this filter.", muted: true, size: 12.5));
        foreach (var c in list.Take(40))
        {
            var slide = P.Slides.FirstOrDefault(s => s.Id == c.SlideId);
            if (slide == null) continue;
            var item = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            buttons.Children.Add(EditorView.SmallButton(c.Resolved ? Ic.Repeat : Ic.CheckCircle, c.Resolved ? "Reopen" : "Resolve", () => CommentOps.SetResolved(_doc, c, !c.Resolved)));
            buttons.Children.Add(EditorView.SmallButton(Ic.ArrowRight, "Open the slide with the comments pane", () => MainWindow.Instance?.WithSlideEditor(slide, e => { if (!e.CommentsPaneVisible) e.ToggleCommentsPane(); })));
            DockPanel.SetDock(buttons, Dock.Right);
            item.Children.Add(buttons);
            var text = new StackPanel();
            text.Children.Add(Ui.Text($"Slide {slide.Number} · {c.Author} · {CommentOps.Ago(c.LastActivity)}{(c.Replies.Count > 0 ? $" · {c.Replies.Count} repl{(c.Replies.Count == 1 ? "y" : "ies")}" : "")}", muted: true, size: 11.5));
            text.Children.Add(Ui.Wrap(c.Text, size: 13).Also(t => { t.MaxHeight = 40; t.TextTrimming = TextTrimming.CharacterEllipsis; }));
            item.Children.Add(text);
            sp.Children.Add(item);
        }
        return Ui.Card(sp);
    }

    // ----- Version history -----

    private FrameworkElement HistoryCard()
    {
        var sp = new StackPanel();
        var versions = VersionHistory.List(_doc.FilePath);
        VersionCount = versions.Count;
        sp.Children.Add(Ui.CardHeader(Ic.History, "Version history", versions.Count > 0 ? $"{versions.Count} saved" : null));
        if (_doc.FilePath == null)
        {
            sp.Children.Add(Ui.Wrap("Save the presentation and SlideHawk keeps a copy each time you save, so you can go back to any of them.", muted: true, size: 12.5));
            sp.Children.Add(EditorView.LabeledButton("Save…", Ic.Save, "GhostButton", "Save the presentation", () => MainWindow.Instance?.Save()).Also(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 10, 0, 0); }));
            return Ui.Card(sp);
        }
        var saveNow = EditorView.LabeledButton("Save a named version", Ic.Flag, "GhostButton", "Keep a copy of how it is now, with a name", SaveNamedVersion);
        sp.Children.Add(saveNow.Also(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 0, 0, 10); }));
        if (versions.Count == 0) sp.Children.Add(Ui.Wrap("No earlier versions yet. One is kept each time you save.", muted: true, size: 12.5));
        foreach (var v in versions.Take(15))
        {
            var item = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            var ver = v;
            buttons.Children.Add(EditorView.SmallButton(Ic.FolderOpen, "Open a copy of this version", () => OpenVersion(ver)));
            buttons.Children.Add(EditorView.SmallButton(Ic.Compare, "Compare with this version", () => CompareWith(ver.Path)));
            buttons.Children.Add(EditorView.SmallButton(Ic.History, "Restore this version (you can undo it)", () => RestoreVersion(ver)));
            buttons.Children.Add(EditorView.SmallButton(Ic.Delete, "Delete this version", () => { VersionHistory.Delete(ver); Build(); }));
            DockPanel.SetDock(buttons, Dock.Right);
            item.Children.Add(buttons);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(Ui.Text(v.Label.Length > 0 ? v.Label : v.When.ToString("dddd, MMM d"), size: 13, weight: FontWeights.SemiBold));
            text.Children.Add(Ui.Text($"{v.When:MMM d, yyyy h:mm tt} · {v.Size / 1024.0:N0} KB", muted: true, size: 11.5));
            item.Children.Add(text);
            sp.Children.Add(item);
        }
        return Ui.Card(sp);
    }

    private void SaveNamedVersion()
    {
        if (_doc.FilePath == null) return;
        var name = HawkDialog.Input("Save a named version", "A copy of the presentation as it is now, kept in its version history.", "Before review", "Save", glyph: Ic.Flag);
        if (string.IsNullOrWhiteSpace(name)) return;
        try { VersionHistory.Snapshot(P, _doc.FilePath, name.Trim()); Toaster.Show($"Saved the version \"{name.Trim()}\"."); }
        catch (Exception ex) { HawkDialog.Error("Couldn't save the version", ex.Message); }
        Build();
    }

    private static void OpenVersion(VersionInfo v)
    {
        try
        {
            var p = PresentationFile.Load(v.Path);
            p.Title = $"{p.Title} ({v.When:MMM d h.mm tt})";
            MainWindow.Instance?.Replace(new DocumentSession(p));
            Toaster.Show("Opened a copy of the earlier version. Save it to keep it.");
        }
        catch (Exception ex) { HawkDialog.Error("Couldn't open that version", ex.Message); }
    }

    private void RestoreVersion(VersionInfo v)
    {
        if (!HawkDialog.Confirm("Restore this version?", $"The presentation goes back to how it was on {v.When:MMMM d 'at' h:mm tt}. You can undo this, and the version you have now is kept in the history when you save.", "Restore", "Cancel", Ic.History)) return;
        try
        {
            var p = PresentationFile.Load(v.Path);
            _doc.ReplaceWith(p);
            Toaster.Show("Restored. Save to keep it.");
        }
        catch (Exception ex) { HawkDialog.Error("Couldn't restore that version", ex.Message); }
    }

    // ----- Compare -----

    /// <summary>Compares with another presentation (asks for the file when <paramref name="path"/> is null).</summary>
    public void CompareWith(string? path)
    {
        path ??= FileDialogs.Open("Compare with…", PresentationFile.OpenFilter);
        if (path == null) return;
        try
        {
            _theirs = PresentationFile.Load(path);
            _theirsName = Path.GetFileName(path);
            LastCompare = Compare.Run(P, _theirs);
            Build();
        }
        catch (Exception ex) { HawkDialog.Error("Couldn't compare", $"{Path.GetFileName(path)}: {ex.Message}"); }
    }

    private FrameworkElement CompareCard()
    {
        var diffs = LastCompare!;
        var sp = new StackPanel();
        int changed = diffs.Count(d => d.Kind == DiffKind.Changed), added = diffs.Count(d => d.Kind == DiffKind.Added), removed = diffs.Count(d => d.Kind == DiffKind.Removed);
        var head = new DockPanel();
        var close = EditorView.SmallButton(Ic.Dismiss, "Close the comparison", () => { LastCompare = null; _theirs = null; Build(); });
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        head.Children.Add(Ui.CardHeader(Ic.Compare, $"Compared with {_theirsName}", $"{changed} changed · {added} only in theirs · {removed} only in yours"));
        sp.Children.Add(head);
        if (changed + added + removed == 0)
        {
            sp.Children.Add(Ui.Wrap("They're the same: no slide differs.", muted: true, size: 13));
            return Ui.Card(sp).Also(c => c.Margin = new Thickness(0, 0, 0, 18));
        }
        var all = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        all.Children.Add(EditorView.LabeledButton("Take all their changes", Ic.CheckCircle, "GhostButton", "Use their version of every changed slide and add their new slides", () =>
        {
            foreach (var d in diffs.Where(d => d.Kind is DiffKind.Changed or DiffKind.Added && !d.Applied).ToList()) Compare.Apply(_doc, _theirs!, d);
            Toaster.Show("Their changes are in. You can undo this.");
        }));
        sp.Children.Add(all);
        foreach (var d in diffs.Where(d => d.Kind != DiffKind.Same)) sp.Children.Add(DiffRow(d));
        return Ui.Card(sp).Also(c => c.Margin = new Thickness(0, 0, 0, 18));
    }

    private FrameworkElement DiffRow(SlideDiff d)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 12), Opacity = d.Applied ? 0.55 : 1 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        FrameworkElement Thumb(Slide? s, string empty) => s == null
            ? new Border { Width = 100, Height = 56, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1), Child = Ui.Text(empty, muted: true, size: 11).Also(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; }) }.Also(b => b.SetResourceReference(Border.BorderBrushProperty, "Brush.Border"))
            : new Border { CornerRadius = new CornerRadius(5), ClipToBounds = true, Width = 100, Child = SlideRenderer.View(s, 100), VerticalAlignment = VerticalAlignment.Top };
        grid.Children.Add(Thumb(d.Mine, "not in yours").At(0));
        grid.Children.Add(Thumb(d.Theirs, "not in theirs").At(1));
        var text = new StackPanel { Margin = new Thickness(6, 0, 12, 0) };
        string title = d.Kind switch
        {
            DiffKind.Added => $"New in theirs: {d.Theirs!.Label}",
            DiffKind.Removed => $"Only in yours: slide {d.Mine!.Number}, {d.Mine.Label}",
            _ => $"Slide {d.Mine!.Number}: {d.Mine.Label}",
        };
        text.Children.Add(Ui.Text(title, size: 13.5, weight: FontWeights.SemiBold).Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis));
        foreach (var c in d.Changes.Take(6)) text.Children.Add(Ui.Text("• " + c, muted: true, size: 12).Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis));
        grid.Children.Add(text.At(2));
        if (!d.Applied)
        {
            var (label, tip) = d.Kind switch
            {
                DiffKind.Added => ("Add it", "Insert their slide into yours"),
                DiffKind.Removed => ("Delete mine", "They don't have this slide; delete it from yours"),
                _ => ("Use theirs", "Replace your slide with theirs"),
            };
            grid.Children.Add(EditorView.LabeledButton(label, d.Kind == DiffKind.Removed ? Ic.Delete : Ic.Check, "GhostButton", tip, () => Compare.Apply(_doc, _theirs!, d)).Also(b => b.VerticalAlignment = VerticalAlignment.Top).At(3));
        }
        else grid.Children.Add(Ui.Text("Done", muted: true, size: 12).At(3));
        return grid;
    }
}
