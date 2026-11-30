using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>
/// The Slides page (PowerPoint's Normal view): a tool strip with tabs, slide thumbnails on the left, the slide in the
/// middle with its speaker notes under it, and a format pane on the right. Browsing, the notes pane and presenting work;
/// editing tools say they're coming soon.
/// </summary>
public sealed class EditorView : UserControl
{
    public Deck Deck { get; }
    public Slide Selected { get; private set; }
    public int ThumbCount => _thumbs.Count;
    public string CurrentTab { get; private set; } = "Home";
    public bool NotesVisible => _notesPane.Visibility == Visibility.Visible;
    public bool FormatPaneVisible => _formatPane.Visibility == Visibility.Visible;

    public static readonly string[] Tabs = ["Home", "Insert", "Design", "Transitions", "Animations", "Slide Show", "Review", "View"];

    private readonly Dictionary<Slide, Border> _thumbs = [];
    private readonly ScrollViewer _thumbScroll;
    private readonly Border _stage = new();
    private readonly Border _notesPane;
    private readonly TextBlock _notesText = Ui.Wrap("", size: 14, lineHeight: 21);
    private readonly ContentControl _formatHost = new() { Focusable = false };
    private readonly ScrollViewer _formatPane;
    private readonly StackPanel _toolStrip = new() { Orientation = Orientation.Horizontal };
    private readonly Dictionary<string, RadioButton> _tabButtons = [];
    private readonly TextBlock _status = Ui.Text("", muted: true, size: 12.5);
    private readonly TextBlock _notesToggleLabel = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly ColumnDefinition _formatColumn = new() { Width = new GridLength(280) };

    public EditorView(Deck deck, Slide? slide = null)
    {
        Deck = deck;
        Selected = slide ?? deck.Slides[0];
        Focusable = true;
        FocusVisualStyle = null;

        var root = new Grid { Margin = new Thickness(24, 20, 24, 12) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        root.Children.Add(Header());
        root.Children.Add(ToolCard().At(0, 1));

        var main = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(212) });
        main.ColumnDefinitions.Add(new ColumnDefinition());
        main.ColumnDefinitions.Add(_formatColumn);

        _thumbScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Padding = new Thickness(0, 0, 8, 0) };
        _thumbScroll.Content = ThumbList();
        main.Children.Add(_thumbScroll);

        // Workspace: the slide on a soft background, notes underneath
        var work = new Grid();
        work.RowDefinitions.Add(new RowDefinition());
        work.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var workspace = new Border { CornerRadius = new CornerRadius(14), Margin = new Thickness(6, 0, 6, 0) };
        workspace.SetResourceReference(Border.BackgroundProperty, "Brush.Workspace");
        _stage.Margin = new Thickness(30, 26, 30, 26);
        _stage.HorizontalAlignment = HorizontalAlignment.Center;
        _stage.VerticalAlignment = VerticalAlignment.Center;
        _stage.Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 4, Direction = 270, Opacity = 0.22 };
        workspace.Child = _stage;
        work.Children.Add(workspace);

        _notesPane = new Border { Style = Ui.S("Card"), Padding = new Thickness(18, 12, 18, 14), Margin = new Thickness(6, 12, 6, 0), Height = 116 };
        var notes = new DockPanel();
        var notesHead = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        notesHead.Children.Add(Ui.SoonButton("Editing notes", Ic.Pen, null, "BaseButton", "Edit notes").Also(b => { b.Padding = new Thickness(5); b.MinHeight = 24; DockPanel.SetDock(b, Dock.Right); }));
        notesHead.Children.Add(new TextBlock { Text = "SPEAKER NOTES", Style = Ui.S("SectionLabel"), Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(notesHead, Dock.Top);
        notes.Children.Add(notesHead);
        notes.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = _notesText });
        _notesPane.Child = notes;
        work.Children.Add(_notesPane.At(0, 1));
        main.Children.Add(work.At(1));

        _formatPane = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = _formatHost, Padding = new Thickness(8, 0, 0, 0) };
        main.Children.Add(_formatPane.At(2));
        root.Children.Add(main.At(0, 2));

        root.Children.Add(StatusBar().At(0, 3));
        Content = root;

        // Keep the slide big on smaller windows: the format pane steps aside below 1060px.
        SizeChanged += (_, e) =>
        {
            bool show = e.NewSize.Width >= 1060;
            _formatPane.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _formatColumn.Width = new GridLength(show ? 280 : 0);
        };
        Loaded += (_, _) => { Focus(); BringThumbIntoView(); };

        SetTab("Home");
        Select(Selected, animate: false);
    }

    // ----- Header and tools -----

    private FrameworkElement Header()
    {
        var dock = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(Ui.ToolButton("Undo", Ic.Undo, "Undo (Ctrl+Z)"));
        actions.Children.Add(Ui.ToolButton("Redo", Ic.Redo, "Redo (Ctrl+Y)").Also(b => b.Margin = new Thickness(2, 0, 10, 0)));
        actions.Children.Add(Ui.SoonButton("Comments", Ic.Comment, "Comment").Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
        actions.Children.Add(Ui.SoonButton("Sharing", Ic.Shared, "Share").Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
        var fromStart = ActionButton("From beginning", Ic.Play, "GhostButton", "Play from the first slide (F5)", () => MainWindow.Instance?.Present(Deck));
        actions.Children.Add(fromStart.Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
        actions.Children.Add(ActionButton("Present", Ic.PlayCircle, "PrimaryButton", "Play from this slide (Shift+F5)", () => MainWindow.Instance?.Present(Deck, Selected)));
        DockPanel.SetDock(actions, Dock.Right);
        dock.Children.Add(actions);

        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = Deck.Name, Style = Ui.S("PageTitle"), FontSize = 24 });
        row.Children.Add(Ui.Pill("PREVIEW").Also(p => { p.Margin = new Thickness(12, 0, 0, 0); p.VerticalAlignment = VerticalAlignment.Center; }));
        titles.Children.Add(row);
        titles.Children.Add(Ui.Text($"{Deck.Theme.Name} theme  ·  {Deck.Slides.Count} slides  ·  {Deck.EditedText}  ·  {Deck.Author}", muted: true, size: 12.5).Also(t => t.Margin = new Thickness(0, 3, 0, 0)));
        dock.Children.Add(titles);
        return dock;
    }

    private static Button ActionButton(string label, string glyph, string style, string tooltip, Action click)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Ui.Icon(glyph, 15).Also(i => i.Margin = new Thickness(0, 0, 7, 0)));
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        var b = new Button { Style = Ui.S(style), Content = row, ToolTip = tooltip };
        System.Windows.Automation.AutomationProperties.SetName(b, label);
        b.Click += (_, _) => click();
        return b;
    }

    private FrameworkElement ToolCard()
    {
        var card = new Border { Style = Ui.S("Card"), Padding = new Thickness(10, 8, 10, 6) };
        var sp = new StackPanel();
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        foreach (var tab in Tabs)
        {
            var rb = new RadioButton { Style = Ui.S("ChipRadio"), Content = tab, GroupName = "EditorTabs" + GetHashCode(), Margin = new Thickness(0, 0, 4, 0) };
            rb.Checked += (_, _) => SetTab(tab);
            _tabButtons[tab] = rb;
            tabs.Children.Add(rb);
        }
        sp.Children.Add(tabs);
        sp.Children.Add(new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = _toolStrip });
        card.Child = sp;
        return card;
    }

    /// <summary>Shows one tab's tools. Real actions run; everything else says it's coming soon.</summary>
    public void SetTab(string tab)
    {
        if (!Tabs.Contains(tab)) tab = "Home";
        CurrentTab = tab;
        if (_tabButtons.TryGetValue(tab, out var rb) && rb.IsChecked != true) rb.IsChecked = true;
        _toolStrip.Children.Clear();
        void Tool(string label, string glyph, string? feature = null, Action? action = null) => _toolStrip.Children.Add(BigTool(label, glyph, feature ?? label, action));
        void Sep() => _toolStrip.Children.Add(Ui.Separator());
        var main = MainWindow.Instance;
        switch (tab)
        {
            case "Home":
                Tool("New slide", Ic.SlideAdd, "Adding slides"); Tool("Layout", Ic.Layout, "Changing the layout"); Sep();
                Tool("Paste", Ic.Clipboard, "Paste"); Tool("Copy", Ic.Copy, "Copy"); Sep();
                Tool("Font", Ic.Font, "Fonts"); Tool("Bold", Ic.Bold); Tool("Italic", Ic.Italic); Tool("Underline", Ic.Underline); Sep();
                Tool("Bullets", Ic.Outline, "Bullets"); Tool("Numbering", Ic.NumberList, "Numbered lists"); Tool("Align", Ic.AlignLeft, "Text alignment"); Sep();
                Tool("Shapes", Ic.Shapes); Tool("Arrange", Ic.Layer, "Arranging objects"); Tool("Design Ideas", Ic.DesignIdeas);
                break;
            case "Insert":
                Tool("Picture", Ic.Image, "Inserting pictures"); Tool("Icons", Ic.Icons, "Icons"); Tool("Shapes", Ic.Shapes); Tool("Stickers", Ic.Sticker); Sep();
                Tool("Text box", Ic.TextBox, "Text boxes"); Tool("Table", Ic.Table, "Tables"); Tool("Chart", Ic.Chart, "Charts"); Sep();
                Tool("Video", Ic.Video, "Video"); Tool("Audio", Ic.Speaker, "Audio"); Tool("Recording", Ic.Record, "Screen recording");
                break;
            case "Design":
                Tool("Themes", Ic.Brush, "Changing the theme"); Tool("Variants", Ic.Color, "Theme variants"); Sep();
                Tool("Slide size", Ic.SlideSize); Tool("Background", Ic.Grid, "Format background"); Sep();
                Tool("Design Ideas", Ic.DesignIdeas); Tool("Slide master", Ic.Slides, "The slide master");
                break;
            case "Transitions":
                foreach (var kind in Enum.GetValues<TransitionKind>()) Tool(kind.ToString(), kind == TransitionKind.None ? Ic.Dismiss : Ic.Transition, $"Setting the {kind.ToString().ToLowerInvariant()} transition");
                Sep();
                Tool("Preview", Ic.Play, null, () => main?.Present(Deck, Selected)); Tool("Duration", Ic.Timer); Tool("Apply to all", Ic.Check, "Applying a transition to every slide");
                break;
            case "Animations":
                Tool("Add animation", Ic.Sparkle, "Animations"); Tool("Effects", Ic.Wand, "Animation effects"); Tool("Pane", Ic.Layer, "The animation pane"); Sep();
                Tool("Preview", Ic.Play, "Previewing animations"); Tool("Timing", Ic.Clock, "Animation timing");
                break;
            case "Slide Show":
                Tool("From beginning", Ic.Play, null, () => main?.Present(Deck));
                Tool("From current", Ic.PlayCircle, null, () => main?.Present(Deck, Selected)); Sep();
                Tool("Presenter view", Ic.Presenter, null, () => main?.OpenSlide(Selected, "presenter"));
                Tool("Rehearse", Ic.Timer, "Rehearsing timings"); Tool("Record", Ic.Record, "Recording a slide show"); Tool("Captions", Ic.Translate, "Live captions");
                break;
            case "Review":
                Tool("Spelling", Ic.Check, "Spelling"); Tool("Accessibility", Ic.Accessibility, "The accessibility checker"); Tool("Translate", Ic.Translate, "Translation"); Sep();
                Tool("New comment", Ic.Comment, "Comments"); Tool("Compare", Ic.Slides, "Comparing presentations"); Tool("History", Ic.History, "Version history");
                break;
            case "View":
                Tool("Normal", Ic.Slide, null, () => Toaster.Show("You're in Normal view."));
                Tool("Outline", Ic.Outline, "Outline view");
                Tool("Slide Sorter", Ic.Sorter, null, () => main?.OpenSlide(Selected, "sorter"));
                Tool("Notes", Ic.Note, null, ToggleNotes);
                Tool("Reading", Ic.Eye, "Reading view"); Sep();
                Tool("Ruler", Ic.Ruler); Tool("Gridlines", Ic.Grid);
                break;
        }
    }

    private static Button BigTool(string label, string glyph, string feature, Action? action)
    {
        var sp = new StackPanel { MinWidth = 52 };
        sp.Children.Add(Ui.Icon(glyph, 19, "Brush.Accent").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center));
        sp.Children.Add(Ui.Text(label, size: 11.5).Also(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 4, 0, 0); }));
        var b = new Button { Style = Ui.S("BaseButton"), Content = sp, Padding = new Thickness(8, 6, 8, 5), Tag = feature, ToolTip = action == null ? $"{label} (coming soon)" : label, Margin = new Thickness(0, 0, 2, 0) };
        b.SetResourceReference(Control.ForegroundProperty, "Brush.Text");
        System.Windows.Automation.AutomationProperties.SetName(b, label);
        if (action != null) b.Click += (_, _) => action();
        else b.Click += (s, _) => Toaster.Soon(s);
        return b;
    }

    // ----- Thumbnails -----

    private StackPanel ThumbList()
    {
        var list = new StackPanel();
        foreach (var section in Deck.Sections)
        {
            var head = new DockPanel { Margin = new Thickness(4, list.Children.Count == 0 ? 0 : 8, 0, 8) };
            head.Children.Add(Ui.Icon(Ic.ChevronDown, 10, "Brush.TextMuted").Also(i => { i.Margin = new Thickness(0, 0, 6, 0); DockPanel.SetDock(i, Dock.Left); }));
            head.Children.Add(Ui.Text(section.Key, muted: true, size: 11.5, weight: FontWeights.SemiBold));
            list.Children.Add(head);
            foreach (var slide in section)
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10), Cursor = Cursors.Hand, Background = Brushes.Transparent };
                var left = new StackPanel { Width = 24, Margin = new Thickness(0, 2, 4, 0) };
                left.Children.Add(Ui.Text($"{slide.Number}", muted: true, size: 12).Also(t => t.HorizontalAlignment = HorizontalAlignment.Right));
                if (slide.Transition != TransitionKind.None)
                    left.Children.Add(Ui.Icon(Ic.Transition, 11, "Brush.TextMuted").Also(i => { i.HorizontalAlignment = HorizontalAlignment.Right; i.Margin = new Thickness(0, 5, 0, 0); i.ToolTip = $"{slide.Transition} transition"; }));
                DockPanel.SetDock(left, Dock.Left);
                row.Children.Add(left);
                var frame = new Border { BorderThickness = new Thickness(2.5), CornerRadius = new CornerRadius(7), Padding = new Thickness(1.5), Child = SlideRenderer.View(slide, 160) };
                frame.SetResourceReference(Border.BorderBrushProperty, "Brush.ThumbBorder");
                row.Children.Add(frame);
                row.ToolTip = $"{slide.Number}. {slide.Label}";
                row.MouseLeftButtonUp += (_, _) => Select(slide);
                System.Windows.Automation.AutomationProperties.SetName(row, $"Slide {slide.Number}: {slide.Label}");
                _thumbs[slide] = frame;
                list.Children.Add(row);
            }
        }
        return list;
    }

    private void BringThumbIntoView()
    {
        if (_thumbs.TryGetValue(Selected, out var frame) && frame.IsLoaded) frame.BringIntoView();
    }

    // ----- Selection -----

    public void Select(Slide slide) => Select(slide, animate: true);

    private void Select(Slide slide, bool animate)
    {
        if (slide.Deck != Deck) return;
        foreach (var (s, frame) in _thumbs)
            frame.SetResourceReference(Border.BorderBrushProperty, s == slide ? "Brush.ThumbSelected" : "Brush.ThumbBorder");
        Selected = slide;
        var view = SlideRenderer.View(slide);
        _stage.Child = view;
        if (animate && !SelfTest.IsRunning && !Screenshots.IsRunning)
            view.BeginAnimation(OpacityProperty, new DoubleAnimation(0.35, 1, TimeSpan.FromMilliseconds(160)));
        _notesText.Text = string.IsNullOrWhiteSpace(slide.Notes) ? "Click to add notes" : slide.Notes;
        _status.Text = $"Slide {slide.Number} of {Deck.Slides.Count}   ·   {slide.Section}   ·   {slide.LayoutName}";
        _formatHost.Content = FormatPane(slide);
        MainWindow.Instance?.SetCurrentSlide(slide);
        BringThumbIntoView();
    }

    public void Next() { if (Selected.Next is Slide n) Select(n); }
    public void Previous() { if (Selected.Previous is Slide p) Select(p); }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.None)
        {
            switch (e.Key)
            {
                case Key.Down: case Key.PageDown: case Key.Right: Next(); e.Handled = true; break;
                case Key.Up: case Key.PageUp: case Key.Left: Previous(); e.Handled = true; break;
                case Key.Home: Select(Deck.Slides[0]); e.Handled = true; break;
                case Key.End: Select(Deck.Slides[Deck.Slides.Count - 1]); e.Handled = true; break;
                case Key.Delete: Toaster.Soon("Deleting slides"); e.Handled = true; break;
            }
        }
        base.OnPreviewKeyDown(e);
    }

    // ----- Format pane -----

    private FrameworkElement FormatPane(Slide slide)
    {
        var sp = new StackPanel();

        var info = new StackPanel();
        info.Children.Add(Ui.CardHeader(Ic.Layout, "Slide"));
        info.Children.Add(Field("Layout", slide.LayoutName));
        info.Children.Add(Field("Section", slide.Section));
        info.Children.Add(Field("Transition", slide.Transition == TransitionKind.None ? "None" : slide.Transition.ToString()));
        info.Children.Add(Field("Advance", "On click"));
        info.Children.Add(Ui.SoonButton("Changing the layout", Ic.Layout, "Change layout").Also(b => { b.Margin = new Thickness(0, 10, 0, 0); b.HorizontalAlignment = HorizontalAlignment.Stretch; }));
        sp.Children.Add(Ui.Card(info, new Thickness(18, 16, 18, 16)).Also(c => c.Margin = new Thickness(0, 0, 0, 12)));

        var theme = new StackPanel();
        theme.Children.Add(Ui.CardHeader(Ic.Brush, "Theme"));
        theme.Children.Add(Ui.Text(Deck.Theme.Name, size: 14, weight: FontWeights.SemiBold));
        var swatches = new UniformGrid { Rows = 1, Margin = new Thickness(0, 10, 0, 4) };
        foreach (var hex in new[] { Deck.Theme.Background, Deck.Theme.Surface, Deck.Theme.Text, Deck.Theme.Accent, Deck.Theme.Accent2 })
        {
            var sw = new Border { Height = 26, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 6, 0), Background = SlideRenderer.B(hex), BorderThickness = new Thickness(1), ToolTip = hex };
            sw.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
            swatches.Children.Add(sw);
        }
        theme.Children.Add(swatches);
        theme.Children.Add(Ui.Text($"{Deck.Theme.TitleFont.Split(',')[0]} / {Deck.Theme.BodyFont.Split(',')[0]}", muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 4, 0, 0)));
        sp.Children.Add(Ui.Card(theme, new Thickness(18, 16, 18, 16)).Also(c => c.Margin = new Thickness(0, 0, 0, 12)));

        // Design Ideas: this slide drawn in two other themes, to show where the feature is going.
        var ideas = new StackPanel();
        ideas.Children.Add(Ui.CardHeader(Ic.DesignIdeas, "Design Ideas", "SOON"));
        foreach (var other in SampleDecks.Themes.Where(t => t != Deck.Theme).Skip(slide.Number % 3).Take(2))
        {
            var b = new Button { Style = Ui.S("CardButton"), Tag = "Design Ideas", Margin = new Thickness(0, 0, 0, 10), ToolTip = $"{other.Name} theme" };
            b.Content = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(0), ClipToBounds = true, Child = SlideRenderer.View(slide, 212, other) };
            b.Click += (s, _) => Toaster.Soon(s);
            ideas.Children.Add(b);
        }
        sp.Children.Add(Ui.Card(ideas, new Thickness(18, 16, 18, 8)));
        return sp;
    }

    private static DockPanel Field(string label, string value)
    {
        var d = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
        d.Children.Add(Ui.Text(label, muted: true, size: 12.5).Also(t => { t.Width = 86; DockPanel.SetDock(t, Dock.Left); }));
        d.Children.Add(Ui.Text(value, size: 12.5));
        return d;
    }

    // ----- Status bar -----

    private FrameworkElement StatusBar()
    {
        var dock = new DockPanel { Margin = new Thickness(4, 10, 0, 0) };
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        var notes = new Button { Style = Ui.S("BaseButton"), Padding = new Thickness(8, 4, 8, 4), MinHeight = 28 };
        notes.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Ui.Icon(Ic.Note, 14).Also(i => i.Margin = new Thickness(0, 0, 6, 0)), _notesToggleLabel } };
        notes.SetResourceReference(Control.ForegroundProperty, "Brush.Text");
        notes.Click += (_, _) => ToggleNotes();
        right.Children.Add(notes);
        right.Children.Add(Ui.Separator());
        right.Children.Add(ViewButton(Ic.Slide, "Normal", () => { }));
        right.Children.Add(ViewButton(Ic.Sorter, "Slide Sorter", () => MainWindow.Instance?.OpenSlide(Selected, "sorter")));
        right.Children.Add(ViewButton(Ic.Presenter, "Presenter view", () => MainWindow.Instance?.OpenSlide(Selected, "presenter")));
        right.Children.Add(ViewButton(Ic.Play, "Slide show from here", () => MainWindow.Instance?.Present(Deck, Selected)));
        right.Children.Add(Ui.Separator());
        right.Children.Add(Ui.ToolButton("Zoom", Ic.ZoomOut, "Zoom out"));
        right.Children.Add(Ui.Text("Fit", size: 12.5).Also(t => t.Margin = new Thickness(6, 0, 6, 0)));
        right.Children.Add(Ui.ToolButton("Zoom", Ic.ZoomIn, "Zoom in"));
        DockPanel.SetDock(right, Dock.Right);
        dock.Children.Add(right);
        dock.Children.Add(_status);
        UpdateNotesLabel();
        return dock;
    }

    private static Button ViewButton(string glyph, string tooltip, Action click)
    {
        var b = new Button { Style = Ui.S("BaseButton"), Padding = new Thickness(7), MinHeight = 30, MinWidth = 30, ToolTip = tooltip, Content = Ui.Icon(glyph, 15) };
        b.SetResourceReference(Control.ForegroundProperty, "Brush.Text");
        System.Windows.Automation.AutomationProperties.SetName(b, tooltip);
        b.Click += (_, _) => click();
        return b;
    }

    public void ToggleNotes()
    {
        _notesPane.Visibility = NotesVisible ? Visibility.Collapsed : Visibility.Visible;
        UpdateNotesLabel();
    }

    private void UpdateNotesLabel() => _notesToggleLabel.Text = NotesVisible ? "Hide notes" : "Notes";
}
