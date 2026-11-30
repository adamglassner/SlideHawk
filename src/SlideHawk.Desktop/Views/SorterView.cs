using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>Slide Sorter: every slide of a presentation as a grid of thumbnails, grouped by section. Click to select,
/// double-click (or Enter) to open it in the Slides view. Rearranging is coming soon.</summary>
public sealed class SorterView : UserControl
{
    public Deck Deck { get; }
    public Slide Selected { get; private set; }
    public int ThumbCount => _thumbs.Count;
    public double ThumbWidth { get; private set; } = 236;

    private readonly Dictionary<Slide, Border> _thumbs = [];
    private readonly StackPanel _sections = new();
    private readonly TextBlock _sizeLabel = Ui.Text("", muted: true, size: 12.5);

    public SorterView(Deck deck, Slide? slide = null)
    {
        Deck = deck;
        Selected = slide ?? deck.Slides[0];
        Focusable = true;
        FocusVisualStyle = null;

        var root = new StackPanel();
        root.Children.Add(Header());
        root.Children.Add(DeckChips());
        root.Children.Add(_sections);
        Content = root;
        Build();
        Loaded += (_, _) => Focus();
    }

    private FrameworkElement Header()
    {
        var dock = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(ZoomButton(Ic.ZoomOut, "Smaller thumbnails", -1));
        actions.Children.Add(_sizeLabel.Also(t => { t.Margin = new Thickness(6, 0, 6, 0); t.Width = 38; t.TextAlignment = TextAlignment.Center; }));
        actions.Children.Add(ZoomButton(Ic.ZoomIn, "Larger thumbnails", 1).Also(b => b.Margin = new Thickness(0, 0, 12, 0)));
        actions.Children.Add(Ui.SoonButton("Adding sections", Ic.Section, "Add section").Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
        actions.Children.Add(Ui.SoonButton("Hiding slides", Ic.Hide, "Hide slide").Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
        var play = new Button { Style = Ui.S("PrimaryButton"), ToolTip = "Play from the selected slide" };
        play.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Ui.Icon(Ic.Play, 15).Also(i => i.Margin = new Thickness(0, 0, 7, 0)), new TextBlock { Text = "Present", VerticalAlignment = VerticalAlignment.Center } } };
        play.Click += (_, _) => MainWindow.Instance?.Present(Deck, Selected);
        actions.Children.Add(play);
        DockPanel.SetDock(actions, Dock.Right);
        dock.Children.Add(actions);

        var titles = new StackPanel();
        titles.Children.Add(new TextBlock { Text = "Slide Sorter", Style = Ui.S("PageTitle") });
        titles.Children.Add(new TextBlock { Text = $"{Deck.Name}  ·  {Deck.Slides.Count} slides in {Deck.Sections.Count()} sections  ·  {Deck.Duration}", Style = Ui.S("Muted"), FontSize = 14, Margin = new Thickness(0, 4, 0, 0) });
        dock.Children.Add(titles);
        return dock;
    }

    private Button ZoomButton(string glyph, string tooltip, int direction)
    {
        var b = new Button { Style = Ui.S("BaseButton"), Padding = new Thickness(7), MinHeight = 32, MinWidth = 32, ToolTip = tooltip, Content = Ui.Icon(glyph, 15) };
        b.SetResourceReference(Control.ForegroundProperty, "Brush.Text");
        System.Windows.Automation.AutomationProperties.SetName(b, tooltip);
        b.Click += (_, _) => Zoom(direction);
        return b;
    }

    private FrameworkElement DeckChips()
    {
        var wrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
        foreach (var d in SampleDecks.All)
        {
            var rb = new RadioButton { Style = Ui.S("ChipRadio"), Content = d.Name, GroupName = "SorterDecks" + GetHashCode(), IsChecked = d == Deck };
            rb.Checked += (_, _) => { if (d != Deck) MainWindow.Instance?.OpenDeck(d, "sorter"); };
            wrap.Children.Add(rb);
        }
        return wrap;
    }

    private void Build()
    {
        _thumbs.Clear();
        _sections.Children.Clear();
        _sizeLabel.Text = $"{ThumbWidth / 236 * 100:0}%";
        foreach (var section in Deck.Sections)
        {
            var head = new DockPanel { Margin = new Thickness(0, 6, 0, 12) };
            head.Children.Add(Ui.Icon(Ic.Section, 15, "Brush.Accent").Also(i => { i.Margin = new Thickness(0, 0, 9, 0); DockPanel.SetDock(i, Dock.Left); }));
            head.Children.Add(Ui.Text($"{section.Key}", size: 15, weight: FontWeights.SemiBold));
            head.Children.Add(Ui.Text($"   {section.Count()} slide{(section.Count() == 1 ? "" : "s")}", muted: true, size: 12.5));
            _sections.Children.Add(head);
            var wrap = new WrapPanel { Margin = new Thickness(0, 0, -18, 16) };
            foreach (var slide in section) wrap.Children.Add(Thumb(slide));
            _sections.Children.Add(wrap);
        }
        Select(Selected);
    }

    private FrameworkElement Thumb(Slide slide)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 0, 18, 18), Width = ThumbWidth + 10, Cursor = Cursors.Hand, Background = System.Windows.Media.Brushes.Transparent };
        var frame = new Border { BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(9), Padding = new Thickness(2), Child = SlideRenderer.View(slide, ThumbWidth) };
        frame.SetResourceReference(Border.BorderBrushProperty, "Brush.ThumbBorder");
        sp.Children.Add(frame);
        var foot = new DockPanel { Margin = new Thickness(4, 7, 4, 0) };
        if (slide.Transition != TransitionKind.None)
            foot.Children.Add(Ui.Icon(Ic.Transition, 13, "Brush.TextMuted").Also(i => { i.ToolTip = $"{slide.Transition} transition"; DockPanel.SetDock(i, Dock.Right); }));
        foot.Children.Add(Ui.Text($"{slide.Number}", size: 12.5, weight: FontWeights.SemiBold).Also(t => { t.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(t, Dock.Left); }));
        foot.Children.Add(Ui.Text(slide.Label, muted: true, size: 12.5));
        sp.Children.Add(foot);
        sp.ToolTip = $"{slide.Number}. {slide.Label}  ·  {slide.LayoutName}\nDouble-click to open";
        sp.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount >= 2) MainWindow.Instance?.OpenSlide(slide, "slides");
            else Select(slide);
        };
        System.Windows.Automation.AutomationProperties.SetName(sp, $"Slide {slide.Number}: {slide.Label}");
        _thumbs[slide] = frame;
        return sp;
    }

    public void Select(Slide slide)
    {
        if (slide.Deck != Deck) return;
        Selected = slide;
        foreach (var (s, frame) in _thumbs)
            frame.SetResourceReference(Border.BorderBrushProperty, s == slide ? "Brush.ThumbSelected" : "Brush.ThumbBorder");
        MainWindow.Instance?.SetCurrentSlide(slide);
        if (_thumbs.TryGetValue(slide, out var f) && f.IsLoaded) f.BringIntoView();
    }

    /// <summary>Thumbnail size steps: 60% to 160%.</summary>
    public void Zoom(int direction)
    {
        double next = Math.Clamp(ThumbWidth + direction * 47.2, 141.6, 377.6);
        if (Math.Abs(next - ThumbWidth) < 0.1) return;
        ThumbWidth = next;
        Build();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.None)
        {
            switch (e.Key)
            {
                case Key.Right: case Key.Down: if (Selected.Next is Slide n) Select(n); e.Handled = true; break;
                case Key.Left: case Key.Up: if (Selected.Previous is Slide p) Select(p); e.Handled = true; break;
                case Key.Home: Select(Deck.Slides[0]); e.Handled = true; break;
                case Key.End: Select(Deck.Slides[Deck.Slides.Count - 1]); e.Handled = true; break;
                case Key.Enter: MainWindow.Instance?.OpenSlide(Selected, "slides"); e.Handled = true; break;
                case Key.Delete: Toaster.Soon("Deleting slides"); e.Handled = true; break;
            }
        }
        base.OnPreviewKeyDown(e);
    }
}
