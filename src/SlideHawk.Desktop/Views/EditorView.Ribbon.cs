using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

public sealed partial class EditorView
{
    public static readonly string[] Tabs = ["Home", "Insert", "Design", "Transitions", "Animations", "Slide Show", "Review", "View"];
    public string CurrentTab { get; private set; } = "Home";

    private readonly WrapPanel _toolStrip = new();
    private readonly Dictionary<string, RadioButton> _tabButtons = [];
    private readonly Dictionary<string, Button> _toggles = [];
    private ComboBox? _fontBox, _sizeBox;
    private bool _updatingRibbon;

    private static readonly double[] PointSizes = [8, 9, 10, 10.5, 11, 12, 14, 16, 18, 20, 24, 28, 32, 36, 40, 44, 48, 54, 60, 66, 72, 80, 88, 96, 115, 138, 166];
    private static List<string>? _fonts;
    private static List<string> Fonts => _fonts ??= System.Windows.Media.Fonts.SystemFontFamilies.Select(f => f.Source).Where(n => !n.StartsWith('@')).Distinct().OrderBy(n => n).ToList();

    private FrameworkElement RibbonCard()
    {
        var card = new Border { Style = Ui.S("Card"), Padding = new Thickness(10, 8, 10, 6) };
        var sp = new StackPanel();
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        foreach (var tab in Tabs)
        {
            var rb = new RadioButton { Style = Ui.S("ChipRadio"), Content = tab, GroupName = "EditorTabs" + GetHashCode(), Margin = new Thickness(0, 0, 4, 0) };
            rb.Checked += (_, _) => { if (CurrentTab != tab) SetTab(tab); };
            _tabButtons[tab] = rb;
            tabs.Children.Add(rb);
        }
        sp.Children.Add(tabs);
        sp.Children.Add(_toolStrip);
        card.Child = sp;
        return card;
    }

    /// <summary>Shows one tab's tools.</summary>
    public void SetTab(string tab)
    {
        if (!Tabs.Contains(tab)) tab = "Home";
        CurrentTab = tab;
        if (_tabButtons.TryGetValue(tab, out var rb) && rb.IsChecked != true) rb.IsChecked = true;
        _toolStrip.Children.Clear();
        _toggles.Clear();
        _fontBox = _sizeBox = null;
        switch (tab)
        {
            case "Home": HomeTab(); break;
            case "Insert": InsertTab(); break;
            case "Design": DesignTab(); break;
            case "Transitions": TransitionsTab(); break;
            case "Animations": AnimationsTab(); break;
            case "Slide Show": ShowTab(); break;
            case "Review": ReviewTab(); break;
            case "View": ViewTab(); break;
        }
        Canvas.ShowAnimationTags = tab == "Animations" || _formatPane.AnimationMode;
        UpdateRibbonState();
    }

    // ----- Building blocks -----

    private void Add(UIElement e) => _toolStrip.Children.Add(e);
    private void Sep() => _toolStrip.Children.Add(Ui.Separator());

    private Button Big(string label, string glyph, Action act, string? tooltip = null, bool dropdown = false)
    {
        var sp = new StackPanel { MinWidth = 50 };
        sp.Children.Add(Ui.Icon(glyph, 19, "Brush.Accent").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center));
        var text = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
        text.Children.Add(Ui.Text(label, size: 11.5));
        if (dropdown) text.Children.Add(Ui.Icon(Ic.ChevronDown, 8).Also(i => i.Margin = new Thickness(3, 1, 0, 0)));
        sp.Children.Add(text);
        var b = new Button { Style = Ui.S("BaseButton"), Content = sp, Padding = new Thickness(7, 6, 7, 5), ToolTip = tooltip ?? label, Margin = new Thickness(0, 0, 2, 0), VerticalAlignment = VerticalAlignment.Top };
        b.SetResourceReference(Control.ForegroundProperty, "Brush.Text");
        System.Windows.Automation.AutomationProperties.SetName(b, label);
        b.Click += (_, _) => act();
        Add(b);
        return b;
    }

    private void Soon(string label, string glyph, string feature, string when)
    {
        var b = Big(label, glyph, () => Toaster.Show($"{feature} {when}."), $"{label} ({when})");
        b.Opacity = 0.75;
    }

    private Button Small(string glyph, string tooltip, Action act, string? toggleKey = null)
    {
        var b = SmallButton(glyph, tooltip, act);
        b.Margin = new Thickness(0, 0, 1, 1);
        if (toggleKey != null) _toggles[toggleKey] = b;
        return b;
    }

    private void Group(params UIElement[][] rows)
    {
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(2, 0, 2, 0) };
        foreach (var row in rows)
        {
            var r = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2) };
            foreach (var e in row) r.Children.Add(e);
            sp.Children.Add(r);
        }
        Add(sp);
    }

    private static void ShowMenu(FrameworkElement anchor, Action<ContextMenu> fill)
    {
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
        fill(menu);
        menu.IsOpen = true;
    }

    // ----- Home -----

    private void HomeTab()
    {
        Big("New slide", Ic.SlideAdd, () => ShowSlide(SlideOps.NewSlide(Doc, Current)), "New slide (Ctrl+M)");
        Button? layout = null;
        layout = Big("Layout", Ic.Layout, () => Pickers.PickLayout(layout!, Doc.Pres, l => SlideOps.ChangeLayout(Doc, Thumbnails.SelectedSlides.Count > 0 ? Thumbnails.SelectedSlides : new List<Slide> { Current }, l), "Change the layout"), "Change the slide's layout", dropdown: true);
        Group([Small(Ic.Copy, "Duplicate slide", () => ShowSlide(SlideOps.Duplicate(Doc, new List<Slide> { Current })[0]))], [Small(Ic.Delete, "Delete slide", () => ShowSlide(SlideOps.Delete(Doc, Thumbnails.SelectedSlides.Count > 0 ? Thumbnails.SelectedSlides : new List<Slide> { Current })))]);
        Sep();
        Big("Paste", Ic.Clipboard, Paste, "Paste (Ctrl+V)");
        Group([Small(Ic.Cut, "Cut (Ctrl+X)", Cut)], [Small(Ic.Copy, "Copy (Ctrl+C)", Copy)]);
        Sep();
        _fontBox = new ComboBox { Width = 150, ItemsSource = Fonts, IsTextSearchEnabled = true, Margin = new Thickness(0, 0, 4, 2), ToolTip = "Font" };
        _fontBox.SelectionChanged += (_, _) => { if (!_updatingRibbon && _fontBox.SelectedItem is string f) Canvas.SetFont(f); };
        _sizeBox = new ComboBox { Width = 66, IsEditable = true, ItemsSource = PointSizes.Select(v => v.ToString("0.#", CultureInfo.CurrentCulture)).ToList(), Margin = new Thickness(0, 0, 4, 2), ToolTip = "Font size (points)" };
        _sizeBox.SelectionChanged += (_, _) => { if (!_updatingRibbon && _sizeBox.SelectedItem is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out var pt)) Canvas.SetFontSize(pt / 0.75); };
        _sizeBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && double.TryParse(_sizeBox.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var pt)) { Canvas.SetFontSize(pt / 0.75); e.Handled = true; }
        };
        var row2 = new List<UIElement>
        {
            Small(Ic.Bold, "Bold (Ctrl+B)", () => Canvas.Toggle("bold"), "bold"),
            Small(Ic.Italic, "Italic (Ctrl+I)", () => Canvas.Toggle("italic"), "italic"),
            Small(Ic.Underline, "Underline (Ctrl+U)", () => Canvas.Toggle("underline"), "underline"),
            Small(Ic.Strike, "Strikethrough", () => Canvas.Toggle("strike"), "strike"),
        };
        Button? textColor = null;
        textColor = Small(Ic.Color, "Text color", () => Pickers.PickColor(textColor!, Doc.Pres.Theme, c => { if (c != null) Canvas.SetTextColor(c); }));
        row2.Add(textColor);
        Group([_fontBox, _sizeBox, Small(Ic.ZoomIn, "Bigger text (Ctrl+])", () => Canvas.StepFontSize(1)), Small(Ic.ZoomOut, "Smaller text (Ctrl+[)", () => Canvas.StepFontSize(-1))], row2.ToArray());
        Sep();
        Group(
            [Small(Ic.Outline, "Bullets", () => Canvas.SetBullets(BulletKind.Bullet)), Small(Ic.NumberList, "Numbering", () => Canvas.SetBullets(BulletKind.Number)), Small(Ic.IndentLess, "Decrease indent", () => Canvas.Indent(-1)), Small(Ic.IndentMore, "Increase indent", () => Canvas.Indent(1))],
            [Small(Ic.AlignLeft, "Align left (Ctrl+L)", () => Canvas.SetAlign(TextAlign.Left)), Small(Ic.AlignCenter, "Center (Ctrl+E)", () => Canvas.SetAlign(TextAlign.Center)), Small(Ic.AlignRight, "Align right (Ctrl+R)", () => Canvas.SetAlign(TextAlign.Right)), Small(Ic.AlignJustify, "Justify (Ctrl+J)", () => Canvas.SetAlign(TextAlign.Justify))]);
        Sep();
        Button? shapes = null;
        shapes = Big("Shapes", Ic.Shapes, () => Pickers.PickShape(shapes!, StartDrawing), "Draw a shape", dropdown: true);
        Big("Text box", Ic.TextBox, () => StartDrawing("text"), "Draw a text box");
        Button? arrange = null;
        arrange = Big("Arrange", Ic.Layer, () => ShowMenu(arrange!, FillArrangeMenu), "Order, align and rotate", dropdown: true);
        Button? fillB = null, lineB = null;
        fillB = Small(Ic.FillColor, "Shape fill", () => Pickers.PickColor(fillB!, Doc.Pres.Theme, c => Canvas.Change(x => { if (x is TextFrame t && !(x is ShapeElement { IsLine: true })) t.Fill = c; }), true));
        lineB = Small(Ic.LineColor, "Shape outline", () => Pickers.PickColor(lineB!, Doc.Pres.Theme, c => Canvas.Change(x =>
        {
            if (x is TextFrame t) { t.Line = c; if (c != null && t.LineWidth <= 0) t.LineWidth = 2; }
            else if (x is PictureElement p) { p.Line = c; if (c != null && p.LineWidth <= 0) p.LineWidth = 3; }
        }), true, "No outline"));
        Group([fillB], [lineB]);
        Sep();
        Soon("Design Ideas", Ic.DesignIdeas, "Design Ideas", "is coming in a later release");
    }

    private void FillArrangeMenu(ContextMenu menu)
    {
        void I(string h, Action a) { var mi = new MenuItem { Header = h, IsEnabled = Canvas.Selection.Count > 0 }; mi.Click += (_, _) => a(); menu.Items.Add(mi); }
        I("Bring to front", () => Canvas.Arrange(2));
        I("Bring forward", () => Canvas.Arrange(1));
        I("Send backward", () => Canvas.Arrange(-1));
        I("Send to back", () => Canvas.Arrange(-2));
        menu.Items.Add(new Separator());
        I("Align left", () => Canvas.Align("left"));
        I("Align center", () => Canvas.Align("center"));
        I("Align right", () => Canvas.Align("right"));
        I("Align top", () => Canvas.Align("top"));
        I("Align middle", () => Canvas.Align("middle"));
        I("Align bottom", () => Canvas.Align("bottom"));
        I("Distribute horizontally", () => Canvas.Align("hspace"));
        I("Distribute vertically", () => Canvas.Align("vspace"));
        menu.Items.Add(new Separator());
        I("Rotate right 90°", () => Canvas.Change(x => x.Rotation = (x.Rotation + 90) % 360));
        I("Flip horizontally", () => Canvas.Change(x => x.FlipH = !x.FlipH));
        I("Flip vertically", () => Canvas.Change(x => x.FlipV = !x.FlipV));
    }

    // ----- Insert -----

    private void InsertTab()
    {
        Button? newSlide = null;
        newSlide = Big("New slide", Ic.SlideAdd, () => Pickers.PickLayout(newSlide!, Doc.Pres, l => ShowSlide(SlideOps.NewSlide(Doc, Current, l)), "Add a slide"), "Add a slide with a layout", dropdown: true);
        Sep();
        Big("Table", Ic.Table, InsertTable, "Insert a table");
        Big("Picture", Ic.ImageAdd, InsertPicture, "Insert pictures from your PC");
        Big("Icons", Ic.Icons, InsertIcon, "Insert an icon");
        Button? shapes = null;
        shapes = Big("Shapes", Ic.Shapes, () => Pickers.PickShape(shapes!, StartDrawing), "Draw a shape", dropdown: true);
        Big("Text box", Ic.TextBox, () => StartDrawing("text"), "Draw a text box");
        Button? chart = null;
        chart = Big("Chart", Ic.Chart, () => ShowMenu(chart!, m =>
        {
            foreach (var k in Enum.GetValues<ChartKind>())
            {
                var kind = k;
                var mi = new MenuItem { Header = $"{k} chart" };
                mi.Click += (_, _) => InsertChart(kind);
                m.Items.Add(mi);
            }
        }), "Insert a chart", dropdown: true);
        Sep();
        Big("Video", Ic.Video, InsertVideo, "Insert a video from your PC (MP4, WMV, AVI, MOV)");
        Big("Audio", Ic.Audio, InsertAudio, "Insert a sound or music (MP3, WAV, WMA, M4A)");
        Sep();
        Button? diagram = null;
        diagram = Big("Diagram", Ic.Diagram, () => InsertDiagram(), "Steps, a cycle, a timeline, a pyramid or a hierarchy made of shapes (uses the selected text box's lines)");
        Button? art = null;
        art = Big("Text art", Ic.TextEffects, () => ShowTextArt(art!), "Big styled text", dropdown: true);
        Big("Screenshot", Ic.Screenshot, InsertScreenshot, "Take a picture of your screen and put it on the slide");
        Sep();
        Big("Link", Ic.Link, EditLink, "Link what's selected to a web page, email, file or slide (Ctrl+K)");
        Button? sym = null;
        sym = Big("Symbol", Ic.Symbols, () => ShowSymbols(sym!), "Arrows, check marks, currency, math and more", dropdown: true);
        Button? date = null;
        date = Big("Date & time", Ic.CalendarDate, () => ShowDateTime(date!), "Type today's date or time", dropdown: true);
        Big("Header & footer", Ic.Footer, EditHeaderFooter, "Slide numbers, the date and a footer on every slide");
        Soon("Equation", Ic.Symbols, "Equations", "are coming in a later release");
    }

    // ----- Design -----

    private void DesignTab()
    {
        foreach (var theme in SampleDecks.Themes)
        {
            var preview = ThemePreviewSlide(Doc.Pres, theme);
            var b = new Button { Style = Ui.S("CardButton"), ToolTip = $"{theme.Name} theme", Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Top };
            var sp = new StackPanel();
            sp.Children.Add(new Border { CornerRadius = new CornerRadius(5), ClipToBounds = true, Child = SlideRenderer.View(preview, 92, theme) });
            sp.Children.Add(Ui.Text(theme.Name, size: 11).Also(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 3, 0, 0); if (theme.Name == Doc.Pres.Theme.Name) t.FontWeight = FontWeights.Bold; }));
            b.Content = sp;
            System.Windows.Automation.AutomationProperties.SetName(b, theme.Name);
            var th = theme;
            b.Click += (_, _) => SlideOps.ApplyTheme(Doc, th);
            Add(b);
        }
        Button? variants = null;
        variants = Big("Variants", Ic.Color, () => ShowVariants(variants!), "Color variants of this theme", dropdown: true);
        Button? fonts = null;
        fonts = Big("Fonts", Ic.Font, () => ShowMenu(fonts!, m =>
        {
            foreach (var (name, title, body) in FontPairs)
            {
                var mi = new MenuItem { Header = $"{name}: {title.Split(',')[0]} / {body.Split(',')[0]}" };
                var (t1, b1) = (title, body);
                mi.Click += (_, _) => { var th = Doc.Pres.Theme.Clone(); th.TitleFont = t1; th.BodyFont = b1; SlideOps.ApplyTheme(Doc, th); };
                m.Items.Add(mi);
            }
        }), "Theme fonts", dropdown: true);
        Sep();
        Big("Background", Ic.PaintBucket, () => { Canvas.ClearSelection(); if (!App.Settings.ShowFormatPane) ToggleFormatPane(); }, "Format the slide background (in the pane on the right)");
        Button? size = null;
        size = Big("Slide size", Ic.SlideSize, () => ShowMenu(size!, m =>
        {
            var wide = new MenuItem { Header = "Widescreen (16:9)", IsChecked = Doc.Pres.IsWide };
            wide.Click += (_, _) => SlideOps.SetSlideSize(Doc, 1280, 720);
            var std = new MenuItem { Header = "Standard (4:3)", IsChecked = !Doc.Pres.IsWide };
            std.Click += (_, _) => SlideOps.SetSlideSize(Doc, 960, 720);
            m.Items.Add(wide);
            m.Items.Add(std);
        }), "Widescreen or standard", dropdown: true);
        Big("Design page", Ic.Brush, () => MainWindow.Instance?.GoTo("design"), "More theme options");
        Sep();
        Soon("Design Ideas", Ic.DesignIdeas, "Design Ideas", "is coming in a later release");
    }

    public static readonly (string Name, string Title, string Body)[] FontPairs =
    [
        ("Modern", "Segoe UI Variable Display, Segoe UI", "Segoe UI"),
        ("Classic", "Georgia", "Segoe UI"),
        ("Book", "Cambria, Georgia", "Calibri"),
        ("Bold", "Bahnschrift", "Segoe UI"),
        ("Office", "Calibri Light", "Calibri"),
        ("Elegant", "Palatino Linotype", "Segoe UI"),
        ("Clean", "Arial", "Arial"),
        ("Friendly", "Trebuchet MS", "Verdana"),
    ];

    /// <summary>A one-slide presentation used to preview a theme.</summary>
    public static Slide ThemePreviewSlide(Presentation p, DeckTheme theme)
    {
        var s = SlideFactory.Create(SlideLayout.Title, p);
        SlideFactory.Fill(s, title: "Aa", subtitle: theme.Name);
        new Presentation { Theme = theme, Width = p.Width, Height = p.Height, Slides = [s] }.Renumber();
        return s;
    }

    /// <summary>Four takes on the current theme's colors.</summary>
    public static List<DeckTheme> Variants(DeckTheme t)
    {
        var swap = t.Clone(); (swap.Accent, swap.Accent2) = (t.Accent2, t.Accent); swap.Name = t.Name.Split(" (")[0] + " (swapped)";
        var flip = t.Clone();
        flip.Background = t.Text; flip.Background2 = ColorTokens.Hex(ColorTokens.Shift(ColorTokens.Parse(t.Text), t.IsDark ? -0.06 : 0.12));
        flip.Text = t.Background; flip.Surface = ColorTokens.Hex(ColorTokens.Shift(ColorTokens.Parse(t.Text), t.IsDark ? -0.12 : 0.2));
        flip.Muted = ColorTokens.Hex(ColorTokens.Shift(ColorTokens.Parse(t.Background), t.IsDark ? 0.35 : -0.35));
        flip.Name = t.Name.Split(" (")[0] + (t.IsDark ? " (light)" : " (dark)");
        var soft = t.Clone(); soft.Accent = ColorTokens.Hex(ColorTokens.Shift(ColorTokens.Parse(t.Accent), t.IsDark ? 0.3 : -0.25)); soft.Accent2 = ColorTokens.Hex(ColorTokens.Shift(ColorTokens.Parse(t.Accent2), t.IsDark ? 0.3 : -0.25)); soft.Name = t.Name.Split(" (")[0] + " (deep)";
        var plain = t.Clone(); plain.Decor = ThemeDecor.None; plain.Background2 = t.Background; plain.Name = t.Name.Split(" (")[0] + " (plain)";
        return [t, swap, flip, soft, plain];
    }

    private void ShowVariants(FrameworkElement anchor)
    {
        Popup? popup = null;
        var wrap = new WrapPanel { Width = 3 * 150 };
        foreach (var v in Variants(Doc.Pres.Theme))
        {
            var preview = ThemePreviewSlide(Doc.Pres, v);
            var b = new Button { Style = Ui.S("CardButton"), Margin = new Thickness(4), ToolTip = v.Name };
            var sp = new StackPanel();
            sp.Children.Add(new Border { CornerRadius = new CornerRadius(5), ClipToBounds = true, Child = SlideRenderer.View(preview, 136, v) });
            sp.Children.Add(Ui.Text(v.Name, size: 11.5).Also(t => { t.Margin = new Thickness(0, 4, 0, 0); t.HorizontalAlignment = HorizontalAlignment.Center; }));
            b.Content = sp;
            var variant = v;
            b.Click += (_, _) => { if (popup != null) popup.IsOpen = false; SlideOps.ApplyTheme(Doc, variant); };
            wrap.Children.Add(b);
        }
        popup = Pickers.Open(anchor, wrap);
    }

    // ----- Transitions -----

    private void TransitionsTab()
    {
        var targets = (IReadOnlyCollection<Slide>)(Thumbnails.SelectedSlides.Count > 0 ? Thumbnails.SelectedSlides : new List<Slide> { Current });
        foreach (var kind in Enum.GetValues<TransitionKind>())
        {
            var k = kind;
            var b = Big(kind.ToString(), kind == TransitionKind.None ? Ic.Dismiss : Ic.Transition, () => { SlideOps.SetTransition(Doc, targets, k); SetTab("Transitions"); }, kind == TransitionKind.Morph ? "Morph: things on both slides glide into place (duplicate a slide, then move or resize things)" : $"{kind} transition");
            if (Current.Transition == kind) b.SetResourceReference(BackgroundProperty, "Brush.AccentSoft");
        }
        Sep();
        var dur = new ComboBox { Width = 90, IsEditable = true, ItemsSource = new[] { "0.3", "0.5", "0.8", "1.2", "2" }, Text = Current.TransitionDuration.ToString("0.##", CultureInfo.CurrentCulture), ToolTip = "Duration (seconds)" };
        void ApplyDuration() { if (double.TryParse(dur.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var d) && d > 0 && d <= 10 && Math.Abs(d - Current.TransitionDuration) > 0.001) SlideOps.SetTransition(Doc, targets, duration: d); }
        dur.SelectionChanged += (_, _) => { if (dur.SelectedItem is string s) { dur.Text = s; ApplyDuration(); } };
        dur.LostKeyboardFocus += (_, _) => ApplyDuration();
        var onClick = new CheckBox { Content = "On mouse click", IsChecked = Current.AdvanceOnClick, Margin = new Thickness(0, 2, 0, 4) };
        onClick.Click += (_, _) => SlideOps.SetTransition(Doc, targets, onClick: onClick.IsChecked == true);
        var after = new CheckBox { Content = "After", IsChecked = Current.AdvanceAfter != null, VerticalAlignment = VerticalAlignment.Center };
        var seconds = new TextBox { Width = 54, Text = (Current.AdvanceAfter ?? 5).ToString("0.#", CultureInfo.CurrentCulture), Margin = new Thickness(6, 0, 4, 0) };
        void ApplyAfter()
        {
            if (after.IsChecked != true) { SlideOps.SetTransition(Doc, targets, clearAfter: true); return; }
            if (double.TryParse(seconds.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var s) && s >= 0) SlideOps.SetTransition(Doc, targets, after: s);
        }
        after.Click += (_, _) => ApplyAfter();
        seconds.LostKeyboardFocus += (_, _) => { if (after.IsChecked == true) ApplyAfter(); };
        var timing = new StackPanel { Margin = new Thickness(4, 0, 8, 0) };
        timing.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4), Children = { Ui.Text("Duration", muted: true, size: 12).Also(t => { t.Width = 60; }), dur } });
        timing.Children.Add(onClick);
        timing.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { after, seconds, Ui.Text("seconds", muted: true, size: 12) } });
        Add(timing);
        Sep();
        Big("Apply to all", Ic.Check, () => { SlideOps.SetTransition(Doc, Doc.Pres.Slides, Current.Transition, Current.TransitionDuration); Toaster.Show($"{Current.Transition} transition on every slide."); }, "Use this slide's transition on every slide");
        Big("Preview", Ic.Play, () => MainWindow.Instance?.Present(Doc, Current.Previous ?? Current), "Play from the slide before, to see this transition");
        Big("All slides", Ic.Transition, () => MainWindow.Instance?.GoTo("transitions"), "Transitions for every slide at once");
    }

    // ----- Animations, Slide Show, Review, View -----

    private void ShowTab()
    {
        Big("From beginning", Ic.Play, () => MainWindow.Instance?.Present(Doc), "Play from the first slide (F5)");
        Big("From current", Ic.PlayCircle, () => MainWindow.Instance?.Present(Doc, Current), "Play from this slide (Shift+F5)");
        Big("Presenter view", Ic.Presenter, () => MainWindow.Instance?.OpenSlide(Current, "presenter"), "Rehearse with notes and a timer");
        Sep();
        var hide = Big(Current.Hidden ? "Unhide slide" : "Hide slide", Ic.Hide, () => { SlideOps.SetHidden(Doc, Thumbnails.SelectedSlides.Count > 0 ? Thumbnails.SelectedSlides : new List<Slide> { Current }); SetTab("Slide Show"); }, "Skip this slide in the slide show");
        if (Current.Hidden) hide.SetResourceReference(BackgroundProperty, "Brush.AccentSoft");
        var loop = Big("Loop", Ic.Sync, () => { Doc.Pres.Loop = !Doc.Pres.Loop; Doc.Commit(); SetTab("Slide Show"); }, "Keep playing until Esc (for kiosks)");
        if (Doc.Pres.Loop) loop.SetResourceReference(BackgroundProperty, "Brush.AccentSoft");
        Sep();
        Big("Rehearse", Ic.Timer, () => MainWindow.Instance?.Present(Doc, null, ShowMode.Rehearse), "Practice your talk and keep how long each slide takes");
        Button? record = null;
        record = Big("Record", Ic.MicRecord, () => ShowMenu(record!, m =>
        {
            void I(string text, Action act) { var mi = new MenuItem { Header = text }; mi.Click += (_, _) => act(); m.Items.Add(mi); }
            I("Record from the beginning…", () => MainWindow.Instance?.Present(Doc, null, ShowMode.Record));
            I("Record from this slide…", () => MainWindow.Instance?.Present(Doc, Current, ShowMode.Record));
            m.Items.Add(new Separator());
            I("Clear narration on this slide", () => { if (Narration.Clear(Doc.Pres, [Current]) > 0) Doc.Commit(Current.Id); });
            I("Clear all narration", () => { if (Narration.Clear(Doc.Pres, Doc.Pres.Slides) > 0) Doc.Commit(); });
            I("Clear timings on this slide", () => { Current.AdvanceAfter = null; Doc.Commit(Current.Id); });
            I("Clear all timings", () => { foreach (var s in Doc.Pres.Slides) s.AdvanceAfter = null; Doc.Commit(); });
        }), "Record your voice and timings while you present", dropdown: true);
        var timings = Big("Use timings", Ic.Clock, () => { Doc.Pres.UseTimings = !Doc.Pres.UseTimings; Doc.Commit(); SetTab("Slide Show"); }, "Let slides with a time move on by themselves");
        if (Doc.Pres.UseTimings) timings.SetResourceReference(BackgroundProperty, "Brush.AccentSoft");
        Soon("Captions", Ic.Translate, "Live captions", "are coming in a later release");
    }

    private void ReviewTab()
    {
        var spell = Big("Spelling", Ic.Check, () => { App.Settings.SpellCheck = !App.Settings.SpellCheck; App.Settings.Save(); Toaster.Show(App.Settings.SpellCheck ? "Spelling is checked as you type." : "Spell check is off."); SetTab("Review"); }, "Underline misspelled words while you edit text");
        if (App.Settings.SpellCheck) spell.SetResourceReference(BackgroundProperty, "Brush.AccentSoft");
        int issues = Accessibility.Check(Doc.Pres).Count(i => i.Severity != A11ySeverity.Tip);
        Big(issues > 0 ? $"Accessibility ({issues})" : "Accessibility", Ic.Accessibility, () => MainWindow.Instance?.GoTo("share"), "Check for missing alt text, titles and hard-to-read text");
        Soon("Translate", Ic.Translate, "Translation", "is coming in a later release");
        Sep();
        Big("New comment", Ic.Comment, NewComment, "Comment on this slide or what's selected");
        Big("Previous", Ic.ArrowUp, () => NextComment(-1), "The previous slide with open comments");
        Big("Next", Ic.ArrowDown, () => NextComment(1), "The next slide with open comments");
        var pane = Big("Comments", Ic.Comments, ToggleCommentsPane, "Show or hide the comments pane");
        if (CommentsPaneVisible) pane.SetResourceReference(BackgroundProperty, "Brush.AccentSoft");
        var markers = Big("Show markers", Ic.Flag, () => { Canvas.ShowCommentMarkers = !Canvas.ShowCommentMarkers; SetTab("Review"); }, "Show or hide comment markers on the slide");
        if (Canvas.ShowCommentMarkers) markers.SetResourceReference(BackgroundProperty, "Brush.AccentSoft");
        Sep();
        Big("Compare", Ic.Compare, () => MainWindow.Instance?.CompareWithFile(), "Compare with another presentation and take their changes");
        Big("History", Ic.History, () => MainWindow.Instance?.GoTo("share"), "Earlier versions saved each time you saved");
    }

    private void ViewTab()
    {
        Big("Normal", Ic.Slide, () => Toaster.Show("You're in Normal view."));
        Big("Slide Sorter", Ic.Sorter, () => MainWindow.Instance?.OpenSlide(Current, "sorter"));
        Big("Outline", Ic.Outline, () => MainWindow.Instance?.OpenSlide(Current, "outline"), "Edit every slide's text as an outline");
        Big("Notes", Ic.Note, ToggleNotes, "Show or hide speaker notes");
        Big("Format pane", Ic.Settings, ToggleFormatPane, "Show or hide the pane on the right");
        Sep();
        var grid = Big("Gridlines", Ic.Grid, () => { SetGrid(!Canvas.ShowGrid); SetTab("View"); }, "Show gridlines on the slide");
        if (Canvas.ShowGrid) grid.SetResourceReference(BackgroundProperty, "Brush.AccentSoft");
        var snap = Big("Snap to grid", Ic.Ruler, () => { Canvas.SnapToGrid = !Canvas.SnapToGrid; App.Settings.SnapToGrid = Canvas.SnapToGrid; App.Settings.Save(); SetTab("View"); }, "Move and resize in grid steps");
        if (Canvas.SnapToGrid) snap.SetResourceReference(BackgroundProperty, "Brush.AccentSoft");
        var guides = Big("Smart guides", Ic.Move, () => { Canvas.SmartGuides = !Canvas.SmartGuides; App.Settings.SmartGuides = Canvas.SmartGuides; App.Settings.Save(); SetTab("View"); }, "Line things up with the slide and each other while dragging (hold Alt to turn off for one drag)");
        if (Canvas.SmartGuides) guides.SetResourceReference(BackgroundProperty, "Brush.AccentSoft");
        Sep();
        Big("Fit", Ic.ZoomFit, FitZoom, "Fit the slide to the window");
    }

    /// <summary>Shows which formatting is on for the selected text, and its font and size.</summary>
    private void UpdateRibbonState()
    {
        _updatingRibbon = true;
        try
        {
            foreach (var (key, b) in _toggles)
            {
                if (Canvas.IsToggled(key)) b.SetResourceReference(BackgroundProperty, "Brush.AccentSoft");
                else b.ClearValue(BackgroundProperty);
            }
            if (_fontBox != null)
            {
                var name = Canvas.CurrentFontName();
                _fontBox.SelectedItem = name != null && Fonts.Contains(name) ? name : null;
                _fontBox.IsEnabled = Canvas.IsEditingText || Canvas.Selection.Any(e => e is TextFrame);
            }
            if (_sizeBox != null)
            {
                var px = Canvas.CurrentFontSize();
                _sizeBox.Text = px is double v ? (v * 0.75).ToString("0.#", CultureInfo.CurrentCulture) : "";
                _sizeBox.IsEnabled = px != null;
            }
            if (CurrentTab is "Transitions" or "Slide Show" && !Canvas.IsEditingText) { /* these show per-slide state; rebuilt when the slide changes */ }
        }
        finally { _updatingRibbon = false; }
    }
}
