using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>
/// Presenter view for rehearsing: the current slide large, the next slide, the speaker notes, a running timer and the
/// time of day. Arrow keys and the buttons move through the deck; Start slide show plays it full screen.
/// </summary>
public sealed class PresenterView : UserControl
{
    public Deck Deck { get; }
    public Slide Current { get; private set; }
    public bool TimerRunning => _clock.IsRunning;

    private readonly Border _currentHost = new();
    private readonly Border _nextHost = new();
    private readonly TextBlock _nextLabel = Ui.Text("", muted: true, size: 12.5);
    private readonly TextBlock _notes = Ui.Wrap("", size: 17, lineHeight: 27).Also(t => t.VerticalAlignment = VerticalAlignment.Top);
    private readonly TextBlock _counter = Ui.Text("", size: 15, weight: FontWeights.SemiBold);
    private readonly TextBlock _elapsed = Ui.Text("0:00", size: 30, weight: FontWeights.Bold);
    private readonly TextBlock _timeOfDay = Ui.Text("", muted: true, size: 13);
    private readonly TextBlock _timerGlyph = Ui.Icon(Ic.Pause, 15);
    private readonly TextBlock _timerLabel = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Stopwatch _clock = new();
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Border _progressFill = new() { CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Grid _progress = new() { Height = 6 };

    public PresenterView(Deck deck, Slide? slide = null)
    {
        Deck = deck;
        Current = slide ?? deck.Slides[0];
        Focusable = true;
        FocusVisualStyle = null;

        var root = new Grid { Margin = new Thickness(28, 22, 28, 20) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        root.Children.Add(TopBar());

        var body = new Grid { Margin = new Thickness(0, 16, 0, 14) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.75, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 280 });

        // Current slide on a dark stage, like a projector
        var stage = new Border { CornerRadius = new CornerRadius(16), Padding = new Thickness(22) };
        stage.SetResourceReference(Border.BackgroundProperty, "Brush.Workspace");
        var currentCol = new DockPanel();
        var label = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        label.Children.Add(_counter.Also(c => DockPanel.SetDock(c, Dock.Right)));
        label.Children.Add(new TextBlock { Text = "CURRENT SLIDE", Style = Ui.S("SectionLabel"), Margin = new Thickness(0) });
        DockPanel.SetDock(label, Dock.Top);
        currentCol.Children.Add(label);
        _currentHost.VerticalAlignment = VerticalAlignment.Center;
        _currentHost.Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 5, Direction = 270, Opacity = 0.28 };
        currentCol.Children.Add(_currentHost);
        stage.Child = currentCol;
        body.Children.Add(stage);

        // Next slide and notes
        var side = new Grid();
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        side.RowDefinitions.Add(new RowDefinition { Height = new GridLength(16) });
        side.RowDefinitions.Add(new RowDefinition());
        var next = new StackPanel();
        next.Children.Add(new DockPanel
        {
            Margin = new Thickness(0, 0, 0, 10),
            Children = { _nextLabel.Also(n => DockPanel.SetDock(n, Dock.Right)), new TextBlock { Text = "NEXT", Style = Ui.S("SectionLabel"), Margin = new Thickness(0) } },
        });
        _nextHost.CornerRadius = new CornerRadius(8);
        _nextHost.ClipToBounds = true;
        next.Children.Add(_nextHost);
        side.Children.Add(Ui.Card(next, new Thickness(18, 14, 18, 18)));

        var notesCard = new DockPanel();
        var notesHead = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        notesHead.Children.Add(Ui.ToolButton("Larger notes text", Ic.ZoomIn, "Larger text").Also(b => DockPanel.SetDock(b, Dock.Right)));
        notesHead.Children.Add(Ui.ToolButton("Smaller notes text", Ic.ZoomOut, "Smaller text").Also(b => DockPanel.SetDock(b, Dock.Right)));
        notesHead.Children.Add(new TextBlock { Text = "SPEAKER NOTES", Style = Ui.S("SectionLabel"), Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(notesHead, Dock.Top);
        notesCard.Children.Add(notesHead);
        notesCard.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = _notes });
        side.Children.Add(Ui.Card(notesCard, new Thickness(18, 12, 18, 16)).At(0, 2));
        body.Children.Add(side.At(2));
        root.Children.Add(body.At(0, 1));

        root.Children.Add(BottomBar().At(0, 2));
        Content = root;

        _tick.Tick += (_, _) => UpdateClock();
        Loaded += (_, _) => { Focus(); _tick.Start(); };
        Unloaded += (_, _) => _tick.Stop();
        UpdateClock();
        GoTo(Current);
    }

    private FrameworkElement TopBar()
    {
        var dock = new DockPanel();
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var start = new Button { Style = Ui.S("PrimaryButton"), ToolTip = "Play full screen from this slide (Shift+F5)" };
        start.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Ui.Icon(Ic.FullScreen, 15).Also(i => i.Margin = new Thickness(0, 0, 7, 0)), new TextBlock { Text = "Start slide show", VerticalAlignment = VerticalAlignment.Center } } };
        start.Click += (_, _) => MainWindow.Instance?.Present(Deck, Current);
        System.Windows.Automation.AutomationProperties.SetName(start, "Start slide show");
        right.Children.Add(Ui.SoonButton("Choosing a display for the slide show", Ic.Desktop, "Display settings").Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
        right.Children.Add(start);
        DockPanel.SetDock(right, Dock.Right);
        dock.Children.Add(right);

        // Timer block
        var timer = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        timer.Children.Add(Ui.Icon(Ic.Timer, 24, "Brush.Accent").Also(i => i.Margin = new Thickness(0, 0, 12, 0)));
        var times = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        times.Children.Add(_elapsed);
        times.Children.Add(_timeOfDay);
        timer.Children.Add(times);
        var pause = new Button { Style = Ui.S("GhostButton"), Margin = new Thickness(18, 0, 6, 0), ToolTip = "Pause or resume the timer" };
        pause.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { _timerGlyph.Also(i => i.Margin = new Thickness(0, 0, 7, 0)), _timerLabel } };
        pause.Click += (_, _) => ToggleTimer();
        timer.Children.Add(pause);
        var reset = new Button { Style = Ui.S("GhostButton"), ToolTip = "Restart the timer", Content = Ui.Icon(Ic.History, 15) };
        reset.Click += (_, _) => ResetTimer();
        System.Windows.Automation.AutomationProperties.SetName(reset, "Restart timer");
        timer.Children.Add(reset);
        dock.Children.Add(timer);
        UpdateTimerButton();
        return dock;
    }

    private FrameworkElement BottomBar()
    {
        var dock = new DockPanel();
        var nav = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        nav.Children.Add(NavButton(Ic.ChevronLeft, "Previous slide", Previous));
        nav.Children.Add(NavButton(Ic.ChevronRight, "Next slide", Next).Also(b => b.Margin = new Thickness(8, 0, 18, 0)));
        nav.Children.Add(Ui.Separator());
        nav.Children.Add(Ui.ToolButton("The pen", Ic.Pen, "Pen"));
        nav.Children.Add(Ui.ToolButton("The laser pointer", Ic.Cursor, "Laser pointer"));
        nav.Children.Add(Ui.ToolButton("Zooming into the slide", Ic.ZoomIn, "Zoom into the slide"));
        nav.Children.Add(Ui.ToolButton("Seeing all slides", Ic.Sorter, "See all slides"));
        nav.Children.Add(Ui.ToolButton("Black screen", Ic.Desktop, "Black or unblack the slide show"));
        nav.Children.Add(Ui.ToolButton("Live captions", Ic.Translate, "Subtitles"));
        DockPanel.SetDock(nav, Dock.Top);
        dock.Children.Add(nav);
        _progress.Margin = new Thickness(0, 12, 0, 0);
        var track = new Border { CornerRadius = new CornerRadius(3) };
        track.SetResourceReference(Border.BackgroundProperty, "Brush.Track");
        _progressFill.SetResourceReference(Border.BackgroundProperty, "Brush.Accent");
        _progress.Children.Add(track);
        _progress.Children.Add(_progressFill);
        _progress.SizeChanged += (_, _) => UpdateProgress();
        dock.Children.Add(_progress);
        return dock;
    }

    private static Button NavButton(string glyph, string tooltip, Action click)
    {
        var b = new Button { Style = Ui.S("GhostButton"), Padding = new Thickness(16, 8, 16, 8), ToolTip = tooltip, Content = Ui.Icon(glyph, 16) };
        System.Windows.Automation.AutomationProperties.SetName(b, tooltip);
        b.Click += (_, _) => click();
        return b;
    }

    public void GoTo(Slide slide)
    {
        if (slide.Deck != Deck) return;
        Current = slide;
        _currentHost.Child = SlideRenderer.View(slide);
        _counter.Text = $"Slide {slide.Number} of {Deck.Slides.Count}";
        if (slide.Next is Slide n)
        {
            _nextHost.Child = SlideRenderer.View(n);
            _nextLabel.Text = $"{n.Number}. {n.Label}";
        }
        else
        {
            var end = new Border { Height = 150 };
            end.SetResourceReference(Border.BackgroundProperty, "Brush.SurfaceAlt");
            end.Child = Ui.Text("End of slide show", muted: true, size: 14).Also(t => t.HorizontalAlignment = HorizontalAlignment.Center);
            _nextHost.Child = end;
            _nextLabel.Text = "";
        }
        _notes.Text = string.IsNullOrWhiteSpace(slide.Notes) ? "No notes for this slide." : slide.Notes;
        UpdateProgress();
        MainWindow.Instance?.SetCurrentSlide(slide);
    }

    public void Next() { if (Current.Next is Slide n) GoTo(n); }
    public void Previous() { if (Current.Previous is Slide p) GoTo(p); }

    public void ToggleTimer()
    {
        if (_clock.IsRunning) _clock.Stop(); else _clock.Start();
        UpdateTimerButton();
        UpdateClock();
    }

    public void ResetTimer()
    {
        _clock.Reset();
        UpdateTimerButton();
        UpdateClock();
    }

    private void UpdateTimerButton()
    {
        _timerGlyph.Text = _clock.IsRunning ? Ic.Pause : Ic.Play;
        _timerLabel.Text = _clock.IsRunning ? "Pause" : _clock.Elapsed > TimeSpan.Zero ? "Resume" : "Start timer";
    }

    private void UpdateClock()
    {
        var e = _clock.Elapsed;
        _elapsed.Text = e.TotalHours >= 1 ? e.ToString(@"h\:mm\:ss") : e.ToString(@"m\:ss");
        _timeOfDay.Text = $"{DateTime.Now:h:mm tt}  ·  {Deck.Name}";
    }

    private void UpdateProgress()
    {
        double w = _progress.ActualWidth;
        _progressFill.Width = Deck.Slides.Count == 0 || w <= 0 ? 0 : w * Current.Number / Deck.Slides.Count;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.None)
        {
            switch (e.Key)
            {
                case Key.Right: case Key.Down: case Key.PageDown: case Key.Space: case Key.N: Next(); e.Handled = true; break;
                case Key.Left: case Key.Up: case Key.PageUp: case Key.Back: case Key.P: Previous(); e.Handled = true; break;
                case Key.Home: GoTo(Deck.Slides[0]); e.Handled = true; break;
                case Key.End: GoTo(Deck.Slides[Deck.Slides.Count - 1]); e.Handled = true; break;
                case Key.T: ToggleTimer(); e.Handled = true; break;
            }
        }
        base.OnPreviewKeyDown(e);
    }
}
