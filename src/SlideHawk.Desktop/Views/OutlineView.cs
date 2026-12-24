using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>
/// Outline view: every slide's title and bullets as text, one card per slide. Tab indents a bullet, Shift+Tab
/// outdents it; Enter in a title jumps to its bullets; Ctrl+Enter adds a slide after this one. Import an outline from
/// a text or Markdown file (or paste one), export the outline, and collapse to titles only.
/// </summary>
public sealed class OutlineView : UserControl
{
    private readonly DocumentSession _doc;
    private readonly StackPanel _root = new();
    private readonly StackPanel _list = new();
    private readonly TextBlock _counts = new() { FontSize = 14 };
    private bool _collapsed;
    private string? _focusSlideId;
    public int CardCount => _list.Children.Count;

    public OutlineView(DocumentSession doc, Slide? start)
    {
        _doc = doc;
        _focusSlideId = start?.Id;
        _counts.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
        var actions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(EditorView.LabeledButton("Import outline…", Ic.Import, "GhostButton", "Make slides from a text or Markdown outline", ImportFile).Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
        actions.Children.Add(EditorView.LabeledButton("Paste outline", Ic.Clipboard, "GhostButton", "Make slides from an outline you copied", PasteOutline).Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
        actions.Children.Add(EditorView.LabeledButton("Export…", Ic.Export, "GhostButton", "Save the outline as a text file", ExportFile).Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
        actions.Children.Add(EditorView.LabeledButton("Titles only", Ic.OutlineTree, "GhostButton", "Collapse to slide titles, or expand again", () => { _collapsed = !_collapsed; Build(); }));
        DockPanel.SetDock(actions, Dock.Right);
        head.Children.Add(actions);
        var titles = new StackPanel();
        titles.Children.Add(new TextBlock { Text = "Outline", Style = Ui.S("PageTitle") });
        titles.Children.Add(_counts.Also(c => c.Margin = new Thickness(0, 4, 0, 0)));
        head.Children.Add(titles);
        _root.Children.Add(head);
        _root.Children.Add(Ui.Wrap("Tab and Shift+Tab change a bullet's level. Enter in a title goes to its bullets. Ctrl+Enter adds a slide after this one.", muted: true, size: 12.5).Also(t => t.Margin = new Thickness(0, -8, 0, 14)));
        _root.Children.Add(_list);
        Content = _root;
        Build();
        Loaded += (_, _) =>
        {
            _doc.Reloaded += Build;
            if (_focusSlideId != null && FindCard(_focusSlideId) is FrameworkElement card) card.BringIntoView();
        };
        Unloaded += (_, _) => _doc.Reloaded -= Build;
    }

    private Presentation P => _doc.Pres;

    private void Build()
    {
        _list.Children.Clear();
        foreach (var s in P.Slides) _list.Children.Add(Card(s));
        UpdateCounts();
    }

    private void UpdateCounts()
    {
        var (slides, bullets, words) = OutlineOps.Count(P);
        _counts.Text = $"{_doc.DisplayName}  ·  {slides} slides  ·  {bullets} bullets  ·  {words:N0} words";
    }

    private FrameworkElement? FindCard(string slideId) => _list.Children.OfType<FrameworkElement>().FirstOrDefault(c => c.Tag as string == slideId);

    private FrameworkElement Card(Slide s)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(Ui.Text(s.Number.ToString(), muted: true, size: 15, weight: FontWeights.SemiBold).Also(t => { t.VerticalAlignment = VerticalAlignment.Top; t.Margin = new Thickness(4, 6, 0, 0); }).At(0));
        var thumb = new Button { Style = Ui.S("CardButton"), VerticalAlignment = VerticalAlignment.Top, ToolTip = "Open this slide in the Slides view" };
        thumb.Content = new Border { CornerRadius = new CornerRadius(6), ClipToBounds = true, Width = 140, Opacity = s.Hidden ? 0.45 : 1, Child = SlideRenderer.View(s, 140) };
        thumb.Click += (_, _) => MainWindow.Instance?.OpenSlide(s, "slides");
        grid.Children.Add(thumb.At(1));

        var text = new StackPanel { Margin = new Thickness(14, 0, 12, 0) };
        var title = new TextBox
        {
            Text = s.TitleElement?.PlainText.Replace("\n", " ") ?? "", FontSize = 17, FontWeight = FontWeights.SemiBold, BorderThickness = new Thickness(0),
            Background = Brushes.Transparent, Padding = new Thickness(4, 4, 4, 4), SpellCheck = { IsEnabled = App.Settings.SpellCheck },
        };
        System.Windows.Automation.AutomationProperties.SetName(title, $"Slide {s.Number} title");
        if (s.TitleElement == null) title.Tag = "no-title";
        text.Children.Add(title);
        TextBox? body = null;
        if (!_collapsed)
        {
            body = new TextBox
            {
                Text = OutlineOps.BodyText(s), FontSize = 14, AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0),
                Background = Brushes.Transparent, Padding = new Thickness(18, 2, 4, 4), MinHeight = 28, SpellCheck = { IsEnabled = App.Settings.SpellCheck },
            };
            System.Windows.Automation.AutomationProperties.SetName(body, $"Slide {s.Number} bullets");
            if (OutlineOps.Body(s) == null) body.ToolTip = "Type here to add bullets (the slide gets a layout with a text box)";
            body.PreviewKeyDown += (_, e) => BodyKeys(body, e);
            body.LostKeyboardFocus += (_, _) => CommitBody(s, body);
            text.Children.Add(body);
        }
        title.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None) { CommitTitle(s, title); if (body != null) { body.Focus(); body.CaretIndex = 0; } e.Handled = true; }
        };
        title.LostKeyboardFocus += (_, _) => CommitTitle(s, title);
        grid.Children.Add(text.At(2));
        var tools = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        tools.Children.Add(EditorView.SmallButton(Ic.ArrowUp, "Move up", () => Move(s, -1)));
        tools.Children.Add(EditorView.SmallButton(Ic.ArrowDown, "Move down", () => Move(s, 1)));
        tools.Children.Add(EditorView.SmallButton(Ic.SlideAdd, "New slide after this one (Ctrl+Enter)", () => AddAfter(s)));
        tools.Children.Add(EditorView.SmallButton(Ic.Delete, "Delete slide", () => Delete(s)));
        grid.Children.Add(tools.At(3));
        var card = Ui.Card(grid, new Thickness(12, 12, 12, 12)).Also(c => c.Margin = new Thickness(0, 0, 0, 10));
        card.Tag = s.Id;
        card.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) { CommitAll(s, title, body); AddAfter(s); e.Handled = true; }
        };
        return card;
    }

    private static void BodyKeys(TextBox box, KeyEventArgs e)
    {
        if (e.Key != Key.Tab) return;
        // Indent or outdent the line(s) the caret or selection is on
        int start = box.Text.LastIndexOf('\n', Math.Max(0, box.SelectionStart - 1)) + 1;
        if (box.SelectionStart == 0) start = 0;
        int end = box.SelectionStart + box.SelectionLength;
        int caret = box.SelectionStart;
        var lines = box.Text.Split('\n');
        int pos = 0, changedBefore = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            int lineStart = pos, lineEnd = pos + lines[i].Length;
            if (lineEnd >= start && lineStart <= Math.Max(start, end))
            {
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) { if (lines[i].StartsWith('\t')) { lines[i] = lines[i][1..]; if (lineStart < caret) changedBefore--; } }
                else if (lines[i].TakeWhile(c => c == '\t').Count() < 4) { lines[i] = "\t" + lines[i]; if (lineStart <= caret) changedBefore++; }
            }
            pos = lineEnd + 1;
        }
        box.Text = string.Join("\n", lines);
        box.CaretIndex = Math.Clamp(caret + changedBefore, 0, box.Text.Length);
        e.Handled = true;
    }

    private void CommitTitle(Slide s, TextBox box)
    {
        var now = s.TitleElement?.PlainText.Replace("\n", " ") ?? "";
        if (box.Text.Trim() == now.Trim()) return;
        OutlineOps.SetTitle(s, box.Text);
        _doc.Commit(s.Id);
        RefreshThumb(s);
    }

    private void CommitBody(Slide s, TextBox box)
    {
        if (box.Text.Replace("\r", "").TrimEnd() == OutlineOps.BodyText(s).TrimEnd()) return;
        OutlineOps.SetBody(s, box.Text);
        _doc.Commit(s.Id);
        RefreshThumb(s);
    }

    private void CommitAll(Slide s, TextBox title, TextBox? body)
    {
        CommitTitle(s, title);
        if (body != null) CommitBody(s, body);
    }

    private void RefreshThumb(Slide s)
    {
        if (FindCard(s.Id) is not Border card || card.Child is not Grid g) return;
        var thumb = g.Children.OfType<Button>().FirstOrDefault();
        if (thumb?.Content is Border b) b.Child = SlideRenderer.View(s, 140);
        UpdateCounts();
    }

    /// <summary>Saves whatever is being typed (before leaving or saving).</summary>
    public void CommitEdits()
    {
        if (Keyboard.FocusedElement is TextBox tb && _list.IsAncestorOf(tb)) Keyboard.ClearFocus();
    }

    private void AddAfter(Slide s)
    {
        var n = SlideOps.NewSlide(_doc, s, SlideLayout.Content);
        _focusSlideId = n.Id;
        Build();
        Dispatcher.BeginInvoke(() =>
        {
            if (FindCard(n.Id) is Border card)
            {
                card.BringIntoView();
                FindTitleBox(card)?.Focus();
            }
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private static TextBox? FindTitleBox(Border card) => (card.Child as Grid)?.Children.OfType<StackPanel>().FirstOrDefault()?.Children.OfType<TextBox>().FirstOrDefault();

    private void Move(Slide s, int delta)
    {
        int to = s.Index + delta;
        if (to < 0 || to >= P.Slides.Count) return;
        SlideOps.Move(_doc, [s], delta > 0 ? to + 1 : to);
        Build();
    }

    private void Delete(Slide s)
    {
        if (P.Slides.Count == 1) { Toaster.Show("A presentation needs at least one slide."); return; }
        SlideOps.Delete(_doc, [s]);
        Build();
    }

    /// <summary>Adds slides from outline text at the end. Returns how many.</summary>
    public int AddOutline(string text)
    {
        CommitEdits();
        bool titleFirst = P.Slides.Count == 1 && P.Slides[0].Title.Trim().Length == 0;
        var slides = OutlineOps.Import(text, P, titleFirst);
        if (slides.Count == 0) return 0;
        if (titleFirst) P.Slides.Clear();
        P.Slides.AddRange(slides);
        _doc.Commit();
        Build();
        Toaster.Show($"Added {slides.Count} slide{(slides.Count == 1 ? "" : "s")} from the outline.");
        return slides.Count;
    }

    private void ImportFile()
    {
        var path = FileDialogs.Open("Import an outline", "Outlines (*.txt;*.md)|*.txt;*.md|All files (*.*)|*.*");
        if (path == null) return;
        try { AddOutline(File.ReadAllText(path)); }
        catch (Exception ex) { HawkDialog.Error("Couldn't import that outline", ex.Message); }
    }

    private void PasteOutline()
    {
        string text = "";
        try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); } catch { }
        if (text.Trim().Length == 0)
        {
            text = HawkDialog.Input("Paste an outline", "Titles at the left; indent bullets with Tab or start them with \"-\".", "", "Make slides", multiline: true, glyph: Ic.Outline) ?? "";
            if (text.Trim().Length == 0) return;
        }
        AddOutline(text);
    }

    private void ExportFile()
    {
        CommitEdits();
        var name = _doc.FilePath != null ? Path.GetFileNameWithoutExtension(_doc.FilePath) : P.Title;
        var path = FileDialogs.Save("Export the outline", "Text file (*.txt)|*.txt|Markdown (*.md)|*.md", name + " outline.txt");
        if (path == null) return;
        try
        {
            var text = OutlineOps.Export(P);
            if (Path.GetExtension(path).Equals(".md", StringComparison.OrdinalIgnoreCase))
                text = string.Join("\n", text.Split('\n').Select(l => l.StartsWith('\t') ? new string(' ', (l.TakeWhile(c => c == '\t').Count() - 1) * 2) + "- " + l.TrimStart('\t') : l.Length > 0 ? "## " + l : l));
            File.WriteAllText(path, text);
            Toaster.Show($"Saved {Path.GetFileName(path)}.");
        }
        catch (Exception ex) { HawkDialog.Error("Couldn't save the outline", ex.Message); }
    }
}
