using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>Comments, links, and the rest of Insert: symbols, date and time, header and footer, diagrams, text art, screenshots.</summary>
public sealed partial class EditorView
{
    public bool CommentsPaneVisible => _formatPane.CommentMode;
    public FormatPane FormatPanel => _formatPane;

    // ----- Comments -----

    public void ToggleCommentsPane()
    {
        _formatPane.CommentMode = !_formatPane.CommentMode;
        if (_formatPane.CommentMode && _formatPane.Visibility != Visibility.Visible)
        {
            _formatPane.Visibility = Visibility.Visible;
            _formatColumn.Width = new GridLength(268);
        }
        _formatPane.Show();
        if (CurrentTab == "Review") SetTab("Review");
    }

    /// <summary>Opens the comments pane with the cursor in the new-comment box.</summary>
    public void NewComment()
    {
        if (!_formatPane.CommentMode) ToggleCommentsPane();
        _formatPane.FocusNewComment();
    }

    public void NextComment(int direction)
    {
        var s = CommentOps.NextWithComments(Doc.Pres, Current, direction);
        if (s == null) { Toaster.Show("There are no open comments."); return; }
        ShowSlide(s);
        if (!_formatPane.CommentMode) ToggleCommentsPane();
    }

    // ----- Links -----

    /// <summary>Adds or changes the link on what's selected (Ctrl+K).</summary>
    public void EditLink()
    {
        var target = Canvas.Single;
        if (target == null) { Toaster.Show("Select one thing on the slide to link it."); return; }
        var p = Doc.Pres;
        string current = target.Link ?? "";
        int kind = current.Length == 0 || current.StartsWith("http") ? 0 : current.StartsWith("mailto:") ? 1 : current.StartsWith("slide:") && current.Length > 6 && !current.Contains("slide:next") && p.Slides.Any(s => "slide:" + s.Id == current) ? 2 : current.StartsWith("slide:") ? 3 : 4;
        var kinds = HawkDialog.Choices(["Web page", "Email", "Slide", "Action", "File"], kind);
        var address = new TextBox { Text = kind is 0 or 4 ? current : kind == 1 ? current[7..] : "https://" };
        var slides = new ComboBox { ItemsSource = p.Slides.Select(s => $"{s.Number}. {s.Label}").ToList(), SelectedIndex = Math.Max(0, kind == 2 ? p.Slides.FindIndex(s => "slide:" + s.Id == current) : 0) };
        var actionLinks = new[] { Links.Next, Links.Previous, Links.First, Links.Last, Links.End };
        var actions = HawkDialog.Choices(["Next slide", "Previous slide", "First slide", "Last slide", "End the show"], Math.Max(0, Array.IndexOf(actionLinks, current)));
        var addressField = HawkDialog.Field("Address", address, "A web address, an email address, or a file on this PC.");
        var slideField = HawkDialog.Field("Slide", slides);
        var actionField = HawkDialog.Field("Go to", actions);
        void Sync()
        {
            addressField.Visibility = kinds.SelectedIndex is 0 or 1 or 4 ? Visibility.Visible : Visibility.Collapsed;
            slideField.Visibility = kinds.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
            actionField.Visibility = kinds.SelectedIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
        }
        kinds.Changed += Sync;
        Sync();
        var body = new StackPanel { Width = 440 };
        body.Children.Add(HawkDialog.Field("Link to", kinds));
        body.Children.Add(addressField);
        body.Children.Add(slideField);
        body.Children.Add(actionField);
        body.Children.Add(Ui.Wrap("Links work when you click them in the slide show.", muted: true, size: 12));
        if (!HawkDialog.Form(current.Length == 0 ? "Add link" : "Change link", Label(target), body, "Save", Ic.Link)) return;
        string? link = kinds.SelectedIndex switch
        {
            0 => address.Text.Trim() is { Length: > 0 } u && u != "https://" ? (u.Contains("://") ? u : "https://" + u) : null,
            1 => address.Text.Trim() is { Length: > 0 } m ? "mailto:" + m.Replace("mailto:", "") : null,
            2 => slides.SelectedIndex >= 0 ? "slide:" + p.Slides[slides.SelectedIndex].Id : null,
            3 => actionLinks[actions.SelectedIndex],
            _ => address.Text.Trim() is { Length: > 0 } f ? f.Trim('"') : null,
        };
        Canvas.Change(x => x.Link = link, x => x == target);
    }

    private static string Label(SlideElement e) => FormatPane.Label(e);

    // ----- Symbols and the date -----

    public static readonly string[] Symbols =
    [
        "•", "◦", "▪", "→", "←", "↑", "↓", "↔", "⇒", "⇔", "➜", "✓", "✔", "✗", "✖", "★", "☆", "♥", "♦", "♣", "♠",
        "©", "®", "™", "°", "±", "×", "÷", "≈", "≠", "≤", "≥", "∞", "√", "∑", "∫", "∂", "π", "µ", "Ω", "α", "β", "γ", "Δ", "θ", "λ", "σ",
        "€", "£", "¥", "¢", "§", "¶", "†", "‡", "…", "–", "—", "“", "”", "‘", "’", "«", "»", "½", "¼", "¾", "²", "³", "¹",
        "☀", "☁", "☂", "☎", "✉", "✈", "⚑", "⚠", "♪", "♫", "☺", "⌘", "⏎", "⌛", "⚡", "❄", "✿",
    ];

    /// <summary>Puts text at the cursor when editing text, or on the slide as a new text box.</summary>
    public void InsertTextHere(string text, double size = 40)
    {
        if (Canvas.InsertText(text)) return;
        var p = Doc.Pres;
        double w = Math.Max(120, text.Length * size * 0.62 + 40), h = size * 1.6 + 20;
        var box = SlideFactory.Text("", (p.Width - w) / 2, (p.Height - h) / 2, w, h, size, align: TextAlign.Center, anchor: TextAnchor.Middle, text: text);
        Canvas.Add(box);
    }

    public void ShowSymbols(FrameworkElement anchor)
    {
        var grid = new UniformGrid { Columns = 12, Width = 12 * 36 };
        Popup? popup = null;
        foreach (var sym in Symbols)
        {
            var s = sym;
            var b = new Button { Style = Ui.S("BaseButton"), Width = 34, Height = 34, Content = new TextBlock { Text = s, FontSize = 17, HorizontalAlignment = HorizontalAlignment.Center }, Focusable = false, ToolTip = $"U+{char.ConvertToUtf32(s, 0):X4}" };
            b.Click += (_, _) => { InsertTextHere(s); popup!.IsOpen = false; };
            grid.Children.Add(b);
        }
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "SYMBOLS", Style = Ui.S("SectionLabel"), Margin = new Thickness(0, 0, 0, 8) });
        sp.Children.Add(grid);
        popup = Pickers.Open(anchor, sp, 420);
    }

    public static IEnumerable<string> DateChoices(DateTime now) =>
    [
        now.ToString("MMMM d, yyyy"), now.ToString("dddd, MMMM d, yyyy"), now.ToString("M/d/yyyy"), now.ToString("MMM d, yyyy"), now.ToString("yyyy-MM-dd"),
        now.ToString("MMMM yyyy"), now.ToString("h:mm tt"), now.ToString("M/d/yyyy h:mm tt"),
    ];

    public void ShowDateTime(FrameworkElement anchor)
    {
        var sp = new StackPanel { MinWidth = 260 };
        sp.Children.Add(new TextBlock { Text = "DATE & TIME", Style = Ui.S("SectionLabel"), Margin = new Thickness(0, 0, 0, 8) });
        Popup? popup = null;
        foreach (var d in DateChoices(DateTime.Now))
        {
            var text = d;
            var b = new Button { Style = Ui.S("RowButton"), Content = text, HorizontalContentAlignment = HorizontalAlignment.Left, Focusable = false, Padding = new Thickness(10, 7, 10, 7) };
            b.Click += (_, _) => { InsertTextHere(text, 32); popup!.IsOpen = false; };
            sp.Children.Add(b);
        }
        var footer = new Button { Style = Ui.S("LinkButton"), Content = "Show the date on every slide…", Margin = new Thickness(10, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        footer.Click += (_, _) => { popup!.IsOpen = false; EditHeaderFooter(); };
        sp.Children.Add(footer);
        popup = Pickers.Open(anchor, sp);
    }

    // ----- Header and footer -----

    public void EditHeaderFooter()
    {
        var f = Doc.Pres.Footer.Clone();
        var date = HawkDialog.Check("Date", f.Date);
        var updates = HawkDialog.Choices(["Update automatically", "Fixed"], f.DateUpdates ? 0 : 1);
        var formats = new[] { "MMMM d, yyyy", "M/d/yyyy", "MMM d, yyyy", "dddd, MMMM d", "yyyy-MM-dd", "MMMM yyyy" };
        var format = new ComboBox { ItemsSource = formats.Select(x => DateTime.Today.ToString(x)).ToList(), SelectedIndex = Math.Max(0, Array.IndexOf(formats, f.DateFormat)) };
        var fixedDate = new TextBox { Text = string.IsNullOrEmpty(f.FixedDate) ? DateTime.Today.ToString("MMMM d, yyyy") : f.FixedDate };
        var number = HawkDialog.Check("Slide number", f.SlideNumber);
        var showFooter = HawkDialog.Check("Footer", f.ShowFooter);
        var text = new TextBox { Text = f.Text };
        var skip = HawkDialog.Check("Don't show on title slides", f.SkipTitleSlides);
        var body = new StackPanel { Width = 440 };
        body.Children.Add(date);
        var dateOptions = new StackPanel { Margin = new Thickness(26, 0, 0, 4) };
        dateOptions.Children.Add(updates);
        var formatField = HawkDialog.Field("Format", format);
        var fixedField = HawkDialog.Field("Date to show", fixedDate);
        dateOptions.Children.Add(formatField);
        dateOptions.Children.Add(fixedField);
        body.Children.Add(dateOptions);
        void Sync()
        {
            dateOptions.IsEnabled = date.IsChecked == true;
            formatField.Visibility = updates.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
            fixedField.Visibility = updates.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
            text.IsEnabled = showFooter.IsChecked == true;
        }
        updates.Changed += Sync;
        date.Click += (_, _) => Sync();
        showFooter.Click += (_, _) => Sync();
        Sync();
        body.Children.Add(number);
        body.Children.Add(showFooter);
        body.Children.Add(new Border { Margin = new Thickness(26, 0, 0, 8), Child = text });
        body.Children.Add(skip);
        if (!HawkDialog.Form("Header & footer", "Shown along the bottom of every slide.", body, "Apply to all", Ic.Footer)) return;
        f.Date = date.IsChecked == true;
        f.DateUpdates = updates.SelectedIndex == 0;
        f.DateFormat = formats[Math.Max(0, format.SelectedIndex)];
        f.FixedDate = fixedDate.Text.Trim();
        f.SlideNumber = number.IsChecked == true;
        f.ShowFooter = showFooter.IsChecked == true;
        f.Text = text.Text.Trim();
        f.SkipTitleSlides = skip.IsChecked == true;
        Doc.Pres.Footer = f;
        Doc.Commit();
    }

    // ----- Diagrams and text art -----

    public void InsertDiagram(DiagramKind? preset = null)
    {
        var source = Canvas.Single as TextFrame;
        var lines = source?.HasText == true && source is not ShapeElement
            ? source.Paragraphs.Select(p => string.Concat(p.Runs.Select(r => r.Text)).Trim()).Where(t => t.Length > 0).ToList()
            : ["Plan", "Build", "Test", "Launch"];
        var kinds = Enum.GetValues<DiagramKind>();
        var kind = HawkDialog.Choices(kinds.Select(k => Diagrams.Name(k).Split(" (")[0]), preset is DiagramKind pk ? Array.IndexOf(kinds, pk) : 0);
        var items = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 150, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Text = string.Join("\n", lines) };
        var replace = HawkDialog.Check("Replace the selected text box", source != null && source.HasText && source is not ShapeElement);
        var body = new StackPanel { Width = 460 };
        body.Children.Add(HawkDialog.Field("Kind", kind));
        body.Children.Add(HawkDialog.Field("Items, one per line", items, "For a hierarchy, the first line is the top box."));
        if (source != null && source.HasText && source is not ShapeElement) body.Children.Add(replace);
        if (!HawkDialog.Form("Insert diagram", "Made of ordinary shapes, so you can change every part afterwards.", body, "Insert", Ic.Diagram)) return;
        var list = items.Text.Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).Take(12).ToList();
        if (list.Count == 0) return;
        InsertDiagram(kinds[kind.SelectedIndex], list, replace.IsChecked == true ? source : null);
    }

    public List<SlideElement> InsertDiagram(DiagramKind kind, List<string> items, TextFrame? replacing = null)
    {
        var p = Doc.Pres;
        double sx = p.Width / 1280.0, sy = p.Height / 720.0;
        var area = replacing != null ? new Rect(replacing.X, replacing.Y, Math.Max(400, replacing.W), Math.Max(260, replacing.H)) : new Rect(96 * sx, 210 * sy, 1088 * sx, 430 * sy);
        var shapes = Diagrams.Build(kind, items, area);
        if (replacing != null) Current.Elements.Remove(replacing);
        Canvas.AddMany(shapes);
        return shapes;
    }

    public static readonly string[] TextArtNames = ["Bold accent", "Label", "Elegant", "Outline box", "Huge number"];

    public void ShowTextArt(FrameworkElement anchor)
    {
        var sp = new StackPanel { Width = 300 };
        sp.Children.Add(new TextBlock { Text = "TEXT ART", Style = Ui.S("SectionLabel"), Margin = new Thickness(0, 0, 0, 8) });
        Popup? popup = null;
        for (int i = 0; i < TextArtNames.Length; i++)
        {
            int index = i;
            var preview = TextArt(index, "Your text");
            var mini = new Presentation { Theme = Doc.Pres.Theme };
            var s = SlideFactory.Create(SlideLayout.Blank, mini);
            preview.X = 40; preview.Y = 40;
            s.Elements.Add(preview);
            mini.Slides.Add(s);
            mini.Width = preview.W + 80; mini.Height = preview.H + 80;
            mini.Renumber();
            var b = new Button { Style = Ui.S("CardButton"), Margin = new Thickness(0, 0, 0, 8), ToolTip = TextArtNames[i], Focusable = false };
            b.Content = new Border { CornerRadius = new CornerRadius(6), ClipToBounds = true, Child = SlideRenderer.View(s, 280) };
            b.Click += (_, _) => { popup!.IsOpen = false; InsertTextArt(index); };
            sp.Children.Add(b);
        }
        popup = Pickers.Open(anchor, sp, 520);
    }

    public TextFrame InsertTextArt(int preset, string text = "Your text here")
    {
        var e = TextArt(preset, text);
        e.X = (Doc.Pres.Width - e.W) / 2;
        e.Y = (Doc.Pres.Height - e.H) / 2;
        Canvas.Add(e);
        return e;
    }

    private static TextFrame TextArt(int preset, string text)
    {
        TextFrame e = preset switch
        {
            1 => new ShapeElement { Shape = ShapeKind.RoundRect, Adjust = 0.5, W = 520, H = 96, Fill = "accent", Color = "#FFFFFF", FontSize = 40, Bold = true, Anchor = TextAnchor.Middle },
            2 => SlideFactory.Text("", 0, 0, 760, 120, 66, title: true, italic: true, color: "text"),
            3 => new ShapeElement { Shape = ShapeKind.Rectangle, W = 640, H = 120, Fill = "none", Line = "accent", LineWidth = 5, Color = "accent", FontSize = 54, Bold = true, Anchor = TextAnchor.Middle },
            4 => SlideFactory.Text("", 0, 0, 640, 220, 150, title: true, bold: true, color: "accent"),
            _ => SlideFactory.Text("", 0, 0, 820, 130, 80, title: true, bold: true, color: "accent"),
        };
        if (preset == 0) e.Shadow = true;
        e.Name = "Text art";
        e.AutoFit = false;
        e.SetText(text);
        foreach (var p in e.Paragraphs) p.Align = TextAlign.Center;
        if (e is not ShapeElement) e.Anchor = TextAnchor.Middle;
        return e;
    }

    // ----- Screenshot -----

    /// <summary>Hides SlideHawk for a moment, takes a picture of the screen and puts it on the slide.</summary>
    public async void InsertScreenshot()
    {
        var window = Window.GetWindow(this);
        if (window == null) return;
        var state = window.WindowState;
        window.WindowState = WindowState.Minimized;
        await Task.Delay(650);
        var bmp = ScreenCapture.Capture();
        window.WindowState = state == WindowState.Minimized ? WindowState.Normal : state;
        window.Activate();
        if (bmp == null) { HawkDialog.Error("Couldn't take a screenshot", "Windows didn't give SlideHawk a picture of the screen."); return; }
        var pic = Pictures.FromBitmap(Doc.Pres, bmp);
        pic.Name = "Screenshot";
        Canvas.Add(pic);
    }
}
