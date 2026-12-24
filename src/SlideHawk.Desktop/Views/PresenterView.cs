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
/// Presenter view for rehearsing: the current slide large, the next slide, the speaker notes (bigger or smaller), a
/// timer you can pause and restart, the time of day and a progress bar. Arrow keys and the buttons move through the
/// slides (hidden slides are skipped); Start slide show plays it full screen.
/// </summary>
public sealed class PresenterView : UserControl
{
    public DocumentSession Doc { get; }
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

    public PresenterView(DocumentSession doc, Slide? slide = null)
    {
        Doc = doc;
        Current = slide != null && doc.Pres.Slides.Contains(slide) ? slide : doc.Pres.Slides[0];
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
        notesHead.Children.Add(EditorView.SmallButton(Ic.ZoomIn, "Larger notes text", () => NotesSize(2)).Also(b => DockPanel.SetDock(b, Dock.Right)));
        notesHead.Children.Add(EditorView.SmallButton(Ic.ZoomOut, "Smaller notes text", () => NotesSize(-2)).Also(b => DockPanel.SetDock(b, Dock.Right)));
        notesHead.Children.Add(new TextBlock { Text = "SPEAKER NOTES", Style = Ui.S("SectionLabel"), Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(notesHead, Dock.Top);
        notesCard.Children.Add(notesHead);
        notesCard.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = _notes });
        side.Children.Add(Ui.Card(notesCard, new Thickness(18, 12, 18, 16)).At(0, 2));
        body.Children.Add(side.At(2));
        root.Children.Add(body.At(0, 1));
        root.Children.Add(BottomBar().At(0, 2));
        Content = root;

        _notes.FontSize = App.Settings.PresenterNotesSize;
        _notes.LineHeight = _notes.FontSize * 1.55;
        _tick.Tick += (_, _) => UpdateClock();
        Loaded += (_, _) => { Focus(); _tick.Start(); };
        Unloaded += (_, _) => _tick.Stop();
        UpdateClock();
        GoTo(Current);
    }

    private void NotesSize(double delta)
    {
        _notes.FontSize = Math.Clamp(_notes.FontSize + delta, 11, 40);
        _notes.LineHeight = _notes.FontSize * 1.55;
        App.Settings.PresenterNotesSize = _notes.FontSize;
        App.Settings.Save();
    }

    private FrameworkElement TopBar()
    {
        var dock = new DockPanel();
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        right.Children.Add(EditorView.LabeledButton("Start slide show", Ic.FullScreen, "PrimaryButton", "Play full screen from this slide (Shift+F5)", () => MainWindow.Instance?.Present(Doc, Current)));
        DockPanel.SetDock(right, Dock.Right);
        dock.Children.Add(right);

        var timer = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        timer.Children.Add(Ui.Icon(Ic.Timer, 24, "Brush.Accent").Also(i => i.Margin = new Thickness(0, 0, 12, 0)));
        var times = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        times.Children.Add(_elapsed);
        times.Children.Add(_timeOfDay);
        timer.Children.Add(times);
        var pause = new Button { Style = Ui.S("GhostButton"), Margin = new Thickness(18, 0, 6, 0), ToolTip = "Pause or resume the timer (T)" };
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

    private void PresentWith(ShowTool tool)
    {
        if (MainWindow.Instance?.Present(Doc, Current) is SlideShowWindow show) show.SetTool(tool);
    }

    private FrameworkElement BottomBar()
    {
        var dock = new DockPanel();
        var nav = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        nav.Children.Add(NavButton(Ic.ChevronLeft, "Previous slide", Previous));
        nav.Children.Add(NavButton(Ic.ChevronRight, "Next slide", Next).Also(b => b.Margin = new Thickness(8, 0, 18, 0)));
        nav.Children.Add(Ui.Separator());
        nav.Children.Add(EditorView.SmallButton(Ic.Slide, "Edit this slide", () => MainWindow.Instance?.OpenSlide(Current, "slides")));
        nav.Children.Add(EditorView.SmallButton(Ic.Pen, "Present from here with the pen (Ctrl+P in the show)", () => PresentWith(ShowTool.Pen)));
        nav.Children.Add(EditorView.SmallButton(Ic.Laser, "Present from here with the laser pointer (Ctrl+L in the show)", () => PresentWith(ShowTool.Laser)));
        nav.Children.Add(EditorView.SmallButton(Ic.ZoomIn, "Present from here and zoom into the slide (Z in the show)", () => PresentWith(ShowTool.Zoom)));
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

    private Slide? NextVisible(Slide s) { var n = s.Next; while (n != null && n.Hidden) n = n.Next; return n; }
    private Slide? PreviousVisible(Slide s) { var p = s.Previous; while (p != null && p.Hidden) p = p.Previous; return p; }

    public void GoTo(Slide slide)
    {
        if (!Doc.Pres.Slides.Contains(slide)) return;
        Current = slide;
        _currentHost.Child = SlideRenderer.View(slide);
        int visible = Doc.Pres.Slides.Count(s => !s.Hidden);
        _counter.Text = $"Slide {slide.Number} of {Doc.Pres.Slides.Count}{(slide.Hidden ? " (hidden)" : "")}";
        if (NextVisible(slide) is Slide n)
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
        GC.KeepAlive(visible);
    }

    public void Next() { if (NextVisible(Current) is Slide n) GoTo(n); }
    public void Previous() { if (PreviousVisible(Current) is Slide p) GoTo(p); }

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
        _timeOfDay.Text = $"{DateTime.Now:h:mm tt}  ·  {Doc.DisplayName}";
    }

    private void UpdateProgress()
    {
        double w = _progress.ActualWidth;
        _progressFill.Width = Doc.Pres.Slides.Count == 0 || w <= 0 ? 0 : w * Current.Number / Doc.Pres.Slides.Count;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.None)
        {
            switch (e.Key)
            {
                case Key.Right or Key.Down or Key.PageDown or Key.Space or Key.N: Next(); e.Handled = true; break;
                case Key.Left or Key.Up or Key.PageUp or Key.Back or Key.P: Previous(); e.Handled = true; break;
                case Key.Home: GoTo(Doc.Pres.Slides.FirstOrDefault(s => !s.Hidden) ?? Doc.Pres.Slides[0]); e.Handled = true; break;
                case Key.End: GoTo(Doc.Pres.Slides.LastOrDefault(s => !s.Hidden) ?? Doc.Pres.Slides[^1]); e.Handled = true; break;
                case Key.T: ToggleTimer(); e.Handled = true; break;
            }
        }
        base.OnPreviewKeyDown(e);
    }
}
