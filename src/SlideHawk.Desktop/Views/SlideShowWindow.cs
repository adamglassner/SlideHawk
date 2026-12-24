using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

public enum ShowTool { Arrow, Pen, Highlighter, Eraser, Laser, Zoom }

/// <summary>
/// The slide show: full screen and black around the slide. Click, Space, Enter, the right arrow or Page Down go
/// forward (playing the slide's animations first); the left arrow, Backspace or Page Up go back; type a slide number
/// and Enter to jump; Home and End; B and W black or white out the screen; Esc ends the show.
/// Ctrl+P pen, Ctrl+I highlighter, Ctrl+E eraser, E erases all ink, Ctrl+L laser pointer, Z zoom, Ctrl+A arrow.
/// Hidden slides are skipped, slides with timings move on by themselves, a looping show starts over until Esc, videos
/// and sounds play, and Morph glides things that appear on both slides.
/// </summary>
public sealed class SlideShowWindow : Window
{
    public Presentation Pres { get; }
    /// <summary>When set, ink drawn during the show can be kept on the slides afterwards.</summary>
    public DocumentSession? Doc { get; set; }
    /// <summary>The slide showing, or null on the "end of slide show" screen.</summary>
    public Slide? Current { get; private set; }
    /// <summary>The last real slide shown, so the editor can pick up there afterwards.</summary>
    public Slide? LastSlide { get; private set; }
    public SlidePlayer? Player { get; private set; }
    public bool AtEnd => Current == null;
    public bool IsBlanked => _blank.Visibility == Visibility.Visible;
    public ShowTool Tool { get; private set; } = ShowTool.Arrow;
    public bool IsZoomed => _zoom.ScaleX > 1.01;
    /// <summary>Ink drawn on each slide during this show, by slide id.</summary>
    public Dictionary<string, StrokeCollection> Ink { get; } = [];

    private readonly Grid _surface;
    private readonly Grid _slideLayer = new() { ClipToBounds = true };
    private readonly InkCanvas _ink = new() { Background = Brushes.Transparent, EditingMode = InkCanvasEditingMode.None, IsHitTestVisible = false };
    private readonly Canvas _laserLayer = new() { IsHitTestVisible = false };
    private readonly Ellipse _laser;
    private readonly Viewbox _box;
    private readonly ScaleTransform _zoom = new(1, 1);
    private readonly TranslateTransform _pan = new();
    private readonly Border _blank = new() { Visibility = Visibility.Collapsed };
    private readonly Border _hint;
    private readonly TextBlock _hintText = new() { Foreground = Brushes.White, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _toolbar;
    private readonly DispatcherTimer _hintTimer = new() { Interval = TimeSpan.FromSeconds(2.2) };
    private readonly DispatcherTimer _toolbarTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer _advance = new();
    private readonly Dictionary<string, MediaElement> _background = [];
    private readonly Grid _audioHost = new() { Width = 0, Height = 0 };
    private string _typedNumber = "";
    private Color _penColor = Color.FromRgb(230, 40, 40);

    public static readonly Color[] PenColors = [Color.FromRgb(230, 40, 40), Color.FromRgb(255, 200, 0), Color.FromRgb(40, 160, 70), Color.FromRgb(30, 110, 230), Colors.Black, Colors.White];

    public SlideShowWindow(Presentation p, Slide start)
    {
        Pres = p;
        Title = $"{p.Title} - Slide show";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Background = Brushes.Black;
        ShowInTaskbar = true;
        if (!SelfTest.IsRunning && !Screenshots.IsRunning) WindowState = WindowState.Maximized;
        else { Width = 1280; Height = 760; WindowStartupLocation = WindowStartupLocation.Manual; Left = 0; Top = 0; }

        _surface = new Grid { Width = p.Width, Height = p.Height, ClipToBounds = true };
        _surface.Children.Add(_slideLayer);
        _ink.Width = p.Width;
        _ink.Height = p.Height;
        _surface.Children.Add(_ink);
        _laser = new Ellipse
        {
            Width = 18, Height = 18, Fill = new RadialGradientBrush(Color.FromRgb(255, 70, 60), Color.FromArgb(0, 255, 0, 0)) { GradientOrigin = new Point(0.5, 0.5) },
            Visibility = Visibility.Collapsed, Effect = new DropShadowEffect { Color = Colors.Red, BlurRadius = 18, ShadowDepth = 0, Opacity = 0.9 },
        };
        _laserLayer.Children.Add(_laser);
        _surface.Children.Add(_laserLayer);
        _box = new Viewbox { Child = _surface, Stretch = Stretch.Uniform, RenderTransformOrigin = new Point(0.5, 0.5) };
        _box.RenderTransform = new TransformGroup { Children = { _zoom, _pan } };

        var root = new Grid { Background = Brushes.Black, ClipToBounds = true };
        root.Children.Add(_box);
        root.Children.Add(_blank);
        root.Children.Add(_audioHost);
        _hint = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 24, 22),
            Background = new SolidColorBrush(Color.FromArgb(150, 20, 12, 9)), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 8, 14, 8),
            Child = _hintText, Opacity = 0, IsHitTestVisible = false,
        };
        root.Children.Add(_hint);
        _toolbar = Toolbar();
        root.Children.Add(_toolbar);
        Content = root;

        _hintTimer.Tick += (_, _) => { _hintTimer.Stop(); _hint.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(400))); };
        _toolbarTimer.Tick += (_, _) => { _toolbarTimer.Stop(); if (!_toolbar.IsMouseOver) _toolbar.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(300))); };
        _advance.Tick += (_, _) => { _advance.Stop(); Next(byTimer: true); };
        _surface.MouseLeftButtonUp += OnSlideClick;
        _blank.MouseLeftButtonUp += (_, _) => Unblank();
        MouseRightButtonUp += (_, e) => { if (Tool == ShowTool.Arrow || Tool == ShowTool.Laser) Previous(); else SetTool(ShowTool.Arrow); e.Handled = true; };
        MouseWheel += (_, e) =>
        {
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || Tool == ShowTool.Zoom) { ZoomAt(e.GetPosition(_surface), e.Delta > 0 ? 1.25 : 0.8); return; }
            if (e.Delta < 0) Next(); else Previous();
        };
        MouseMove += OnMouseMove;
        Loaded += (_, _) => { Activate(); Focus(); };
        Closing += (_, _) => OfferToKeepInk();
        Closed += (_, _) =>
        {
            _hintTimer.Stop(); _advance.Stop(); _toolbarTimer.Stop();
            Player?.Stop();
            foreach (var m in _background.Values) { try { m.Stop(); m.Close(); } catch { } }
        };

        if (start.Hidden) start = NextVisible(start) ?? start;
        ShowSlide(start, animate: false);
        ShowHint("Esc to end the show  ·  arrows to move  ·  Ctrl+P pen");
    }

    private Slide? NextVisible(Slide s) { var n = s.Next; while (n != null && n.Hidden) n = n.Next; return n; }
    private Slide? PreviousVisible(Slide s) { var p = s.Previous; while (p != null && p.Hidden) p = p.Previous; return p; }
    private Slide? FirstVisible => Pres.Slides.FirstOrDefault(s => !s.Hidden);

    // ===== Moving through the show =====

    public void Next() => Next(byTimer: false);

    private void Next(bool byTimer)
    {
        if (IsBlanked) { Unblank(); return; }
        if (IsZoomed && !byTimer) { ResetZoom(); return; }
        if (Current == null)
        {
            if (Pres.Loop && FirstVisible is Slide again) { ShowSlide(again); return; }
            Close();
            return;
        }
        if (Player != null && Player.Advance())
        {
            RestartTimer(withTransition: false);
            return;
        }
        if (NextVisible(Current) is Slide n) ShowSlide(n);
        else if (Pres.Loop && FirstVisible is Slide first) ShowSlide(first);
        else ShowEnd();
    }

    public void Previous()
    {
        if (IsBlanked) { Unblank(); return; }
        if (Current == null) { if (LastSlide != null) ShowSlide(LastSlide, forward: false); return; }
        if (PreviousVisible(Current) is Slide p) ShowSlide(p, forward: false);
    }

    /// <summary>Jumps to a slide by its number (hidden slides can be reached this way, as in PowerPoint).</summary>
    public void GoTo(int number)
    {
        if (number >= 1 && number <= Pres.Slides.Count) ShowSlide(Pres.Slides[number - 1]);
    }

    private void ShowSlide(Slide slide, bool animate = true, bool forward = true)
    {
        _advance.Stop();
        SaveInk();
        ResetZoom();
        var oldSlide = Current;
        var oldPlayer = Player;
        Current = slide;
        LastSlide = slide;
        var player = new SlidePlayer(slide);
        Player = player;
        if (!forward) player.FinishAll(); // coming back shows the slide finished, as in PowerPoint
        var view = player.View;
        var old = _slideLayer.Children.Count > 0 ? _slideLayer.Children[_slideLayer.Children.Count - 1] as FrameworkElement : null;
        _slideLayer.Children.Add(view);
        bool instant = !animate || SlidePlayer.Instant || slide.Transition == TransitionKind.None;
        double seconds = Math.Clamp(slide.TransitionDuration, 0.1, 10);
        void Arrived()
        {
            oldPlayer?.Stop();
            _slideLayer.Children.Clear();
            _slideLayer.Children.Add(view);
            if (forward) player.Start();
            StartBackgroundAudio(player);
        }
        if (instant) Arrived();
        else if (slide.Transition == TransitionKind.Morph && old != null && oldSlide != null)
            Morph.Play(oldSlide, old, Morph.Visuals(old), player, seconds, Arrived);
        else PlayTransition(view, old, slide.Transition, forward, seconds, Arrived);
        LoadInk();
        RestartTimer(withTransition: animate);
        ShowHint($"{slide.Number} / {Pres.Slides.Count}");
    }

    private void RestartTimer(bool withTransition)
    {
        _advance.Stop();
        if (Current?.AdvanceAfter is double after && !SlidePlayer.Instant)
        {
            _advance.Interval = TimeSpan.FromSeconds(Math.Max(0.1, after + (withTransition ? Current.TransitionDuration : 0)));
            _advance.Start();
        }
    }

    private void PlayTransition(FrameworkElement view, FrameworkElement? old, TransitionKind kind, bool forward, double seconds, Action done)
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        var duration = TimeSpan.FromSeconds(seconds);
        void Done() { view.RenderTransform = Transform.Identity; view.OpacityMask = null; done(); }
        double width = Pres.Width;
        switch (kind)
        {
            case TransitionKind.Push:
            {
                var tIn = new TranslateTransform(forward ? width : -width, 0);
                view.RenderTransform = tIn;
                var a = new DoubleAnimation(0, duration) { EasingFunction = ease };
                a.Completed += (_, _) => Done();
                tIn.BeginAnimation(TranslateTransform.XProperty, a);
                if (old != null)
                {
                    var tOut = new TranslateTransform();
                    old.RenderTransform = tOut;
                    tOut.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(forward ? -width : width, duration) { EasingFunction = ease });
                }
                break;
            }
            case TransitionKind.Wipe:
            {
                var mask = new LinearGradientBrush { StartPoint = new Point(forward ? 0 : 1, 0), EndPoint = new Point(forward ? 1 : 0, 0) };
                var s1 = new GradientStop(Colors.Black, 0);
                var s2 = new GradientStop(Colors.Transparent, 0);
                mask.GradientStops.Add(s1);
                mask.GradientStops.Add(s2);
                view.OpacityMask = mask;
                var a2 = new DoubleAnimation(0.08, 1.08, duration) { EasingFunction = ease };
                a2.Completed += (_, _) => Done();
                s1.BeginAnimation(GradientStop.OffsetProperty, new DoubleAnimation(0, 1.0, duration) { EasingFunction = ease });
                s2.BeginAnimation(GradientStop.OffsetProperty, a2);
                break;
            }
            case TransitionKind.Zoom:
            {
                var scale = new ScaleTransform(0.86, 0.86);
                view.RenderTransformOrigin = new Point(0.5, 0.5);
                view.RenderTransform = scale;
                var fade = new DoubleAnimation(0, 1, duration) { EasingFunction = ease };
                fade.Completed += (_, _) => Done();
                view.BeginAnimation(OpacityProperty, fade);
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, duration) { EasingFunction = ease });
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, duration) { EasingFunction = ease });
                break;
            }
            default: // Fade (and Morph with nothing to morph from)
            {
                var fade = new DoubleAnimation(0, 1, duration) { EasingFunction = ease };
                fade.Completed += (_, _) => Done();
                view.BeginAnimation(OpacityProperty, fade);
                break;
            }
        }
    }

    private void ShowEnd()
    {
        SaveInk();
        Current = null;
        _advance.Stop();
        Player?.Stop();
        Player = null;
        _slideLayer.Children.Clear();
        _ink.Strokes = new StrokeCollection();
        if (App.Settings.EndWithBlackSlide)
            _slideLayer.Children.Add(new TextBlock
            {
                Text = "End of slide show. Click to exit.", Foreground = new SolidColorBrush(Color.FromRgb(200, 200, 200)), FontSize = 22,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 36, 0, 0),
            });
        else Close();
    }

    private void StartBackgroundAudio(SlidePlayer player)
    {
        foreach (var clip in player.AcrossSlides)
        {
            if (clip.MediaId == null || _background.ContainsKey(clip.MediaId) || SlidePlayer.Instant) continue;
            if (MediaCache.PathFor(Pres, clip.MediaId) is not string path) continue;
            var m = new MediaElement { LoadedBehavior = MediaState.Manual, Volume = clip.Volume, Width = 0, Height = 0 };
            var c = clip;
            m.MediaEnded += (_, _) => { if (c.Loop) { m.Position = TimeSpan.FromSeconds(c.TrimStart); m.Play(); } };
            m.MediaOpened += (_, _) => { if (c.TrimStart > 0) m.Position = TimeSpan.FromSeconds(c.TrimStart); };
            m.Source = new Uri(path);
            _audioHost.Children.Add(m);
            _background[clip.MediaId] = m;
            try { m.Play(); } catch { }
        }
    }

    private void OnSlideClick(object sender, MouseButtonEventArgs e)
    {
        var at = e.GetPosition(_surface);
        switch (Tool)
        {
            case ShowTool.Pen or ShowTool.Highlighter or ShowTool.Eraser:
                return; // the ink canvas has it
            case ShowTool.Zoom:
                if (IsZoomed) ResetZoom(); else ZoomAt(at, 2.5);
                return;
        }
        if (Player != null && Player.ToggleMediaAt(at)) return;
        if (Current == null || Current.AdvanceOnClick || IsBlanked) Next();
    }

    // ===== Pen, highlighter, eraser, laser =====

    public void SetTool(ShowTool tool)
    {
        if (Tool == tool && tool != ShowTool.Arrow) tool = ShowTool.Arrow;
        Tool = tool;
        _ink.IsHitTestVisible = tool is ShowTool.Pen or ShowTool.Highlighter or ShowTool.Eraser;
        _ink.EditingMode = tool switch
        {
            ShowTool.Pen or ShowTool.Highlighter => InkCanvasEditingMode.Ink,
            ShowTool.Eraser => InkCanvasEditingMode.EraseByStroke,
            _ => InkCanvasEditingMode.None,
        };
        var da = new DrawingAttributes { FitToCurve = true, StylusTip = StylusTip.Ellipse };
        if (tool == ShowTool.Highlighter) { da.Color = Color.FromRgb(255, 230, 0); da.IsHighlighter = true; da.StylusTip = StylusTip.Rectangle; da.Width = 8; da.Height = 26; }
        else { da.Color = _penColor; da.Width = da.Height = 4.5; }
        _ink.DefaultDrawingAttributes = da;
        _laser.Visibility = tool == ShowTool.Laser ? Visibility.Visible : Visibility.Collapsed;
        Cursor = tool switch
        {
            ShowTool.Laser => Cursors.None,
            ShowTool.Pen or ShowTool.Highlighter => Cursors.Pen,
            ShowTool.Zoom => Cursors.Cross,
            _ => Cursors.Arrow,
        };
        if (tool != ShowTool.Zoom && IsZoomed) ResetZoom();
        UpdateToolbar();
        ShowHint(tool switch
        {
            ShowTool.Pen => "Pen: draw on the slide. Esc to stop.",
            ShowTool.Highlighter => "Highlighter. Esc to stop.",
            ShowTool.Eraser => "Eraser: click ink to erase it.",
            ShowTool.Laser => "Laser pointer. Esc to stop.",
            ShowTool.Zoom => "Click to zoom in, click again to zoom out.",
            _ => "Arrow",
        });
    }

    public void SetPenColor(Color c)
    {
        _penColor = c;
        Tool = ShowTool.Arrow;
        SetTool(ShowTool.Pen);
    }

    public void EraseAllInk()
    {
        _ink.Strokes.Clear();
        if (Current != null) Ink.Remove(Current.Id);
    }

    private void SaveInk()
    {
        if (Current == null) return;
        if (_ink.Strokes.Count > 0) Ink[Current.Id] = _ink.Strokes.Clone();
        else Ink.Remove(Current.Id);
    }

    private void LoadInk() => _ink.Strokes = Current != null && Ink.TryGetValue(Current.Id, out var s) ? s.Clone() : new StrokeCollection();

    /// <summary>Draws a stroke (for the self-test and for scripted demos).</summary>
    public void AddStroke(params Point[] points)
    {
        if (points.Length < 2) return;
        _ink.Strokes.Add(new Stroke(new StylusPointCollection(points)) { DrawingAttributes = new DrawingAttributes { Color = _penColor, Width = 4.5, Height = 4.5 } });
    }

    private void OfferToKeepInk()
    {
        SaveInk();
        if (Doc == null || Ink.Count == 0 || Ink.Values.All(s => s.Count == 0)) return;
        int strokes = Ink.Values.Sum(s => s.Count);
        if (!HawkDialog.Confirm("Keep your ink annotations?", $"You drew on {Ink.Count} slide{(Ink.Count == 1 ? "" : "s")} ({strokes} stroke{(strokes == 1 ? "" : "s")}). Keep the drawings on the slides as pictures you can move or delete?", "Keep", "Discard", Ic.Pen)) return;
        KeepInk();
    }

    /// <summary>Puts each slide's ink on it as a transparent picture.</summary>
    public int KeepInk()
    {
        if (Doc == null) return 0;
        int added = 0;
        foreach (var (slideId, strokes) in Ink)
        {
            var slide = Doc.Pres.Slides.FirstOrDefault(s => s.Id == slideId);
            if (slide == null || strokes.Count == 0) continue;
            var bounds = strokes.GetBounds();
            bounds.Inflate(6, 6);
            bounds.Intersect(new Rect(0, 0, Pres.Width, Pres.Height));
            if (bounds.IsEmpty || bounds.Width < 1 || bounds.Height < 1) continue;
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.PushTransform(new TranslateTransform(-bounds.X, -bounds.Y));
                strokes.Draw(dc);
            }
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(bounds.Width * 2), (int)Math.Ceiling(bounds.Height * 2), 192, 192, PixelFormats.Pbgra32);
            bmp.Render(visual);
            bmp.Freeze();
            var id = Doc.Pres.AddMedia(SlideImages.Png(bmp), ".png");
            slide.Elements.Add(new PictureElement { MediaId = id, Name = "Ink", X = bounds.X, Y = bounds.Y, W = bounds.Width, H = bounds.Height, Fit = PictureFit.Stretch, AltText = "Ink annotation from the slide show" });
            added++;
        }
        if (added > 0)
        {
            Doc.Commit();
            Toaster.Show($"Kept ink on {added} slide{(added == 1 ? "" : "s")}.");
        }
        Ink.Clear();
        _ink.Strokes = new StrokeCollection();
        return added;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (Tool == ShowTool.Laser)
        {
            var at = e.GetPosition(_surface);
            Canvas.SetLeft(_laser, at.X - _laser.Width / 2);
            Canvas.SetTop(_laser, at.Y - _laser.Height / 2);
        }
        if (Screenshots.IsRunning || SelfTest.IsRunning) return;
        if (_toolbar.Opacity < 1) _toolbar.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(150)));
        _toolbarTimer.Stop();
        _toolbarTimer.Start();
    }

    // ===== Zoom =====

    public void ZoomAt(Point slidePoint, double factor)
    {
        double scale = Math.Clamp(_zoom.ScaleX * factor, 1, 6);
        if (scale <= 1.01) { ResetZoom(); return; }
        // Keep the clicked point under the mouse: the Viewbox is centered, so shift by the point's offset from the center
        double vw = _box.ActualWidth > 0 ? _box.ActualWidth : Pres.Width, k = vw / Pres.Width;
        double cx = (slidePoint.X - Pres.Width / 2) * k, cy = (slidePoint.Y - Pres.Height / 2) * k;
        _zoom.ScaleX = _zoom.ScaleY = scale;
        _pan.X = -cx * (scale - 1);
        _pan.Y = -cy * (scale - 1);
    }

    public void ResetZoom()
    {
        _zoom.ScaleX = _zoom.ScaleY = 1;
        _pan.X = _pan.Y = 0;
    }

    // ===== Toolbar =====

    private readonly Dictionary<ShowTool, Button> _toolButtons = [];

    private Border Toolbar()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        Button B(string glyph, string tip, Action click)
        {
            var b = new Button
            {
                Width = 38, Height = 38, Margin = new Thickness(2, 0, 2, 0), ToolTip = tip, Focusable = false, Cursor = Cursors.Hand,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Brushes.White,
                Content = new TextBlock { Text = glyph, FontSize = 18, FontFamily = (FontFamily)Application.Current.FindResource("IconFont"), Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                Template = ButtonTemplate(),
            };
            b.Click += (_, e) => { click(); e.Handled = true; };
            b.MouseLeftButtonUp += (_, e) => e.Handled = true;
            System.Windows.Automation.AutomationProperties.SetName(b, tip);
            row.Children.Add(b);
            return b;
        }
        B(Ic.ArrowLeft, "Previous (Left arrow)", Previous);
        B(Ic.ArrowRight, "Next (Right arrow)", Next);
        row.Children.Add(new Border { Width = 1, Margin = new Thickness(6, 8, 6, 8), Background = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)) });
        _toolButtons[ShowTool.Pen] = B(Ic.Pen, "Pen (Ctrl+P)", () => SetTool(ShowTool.Pen));
        _toolButtons[ShowTool.Highlighter] = B(Ic.Highlighter, "Highlighter (Ctrl+I)", () => SetTool(ShowTool.Highlighter));
        _toolButtons[ShowTool.Eraser] = B(Ic.Eraser, "Eraser (Ctrl+E)", () => SetTool(ShowTool.Eraser));
        _toolButtons[ShowTool.Laser] = B(Ic.Laser, "Laser pointer (Ctrl+L)", () => SetTool(ShowTool.Laser));
        _toolButtons[ShowTool.Zoom] = B(Ic.ZoomIn, "Zoom into the slide (Z)", () => SetTool(ShowTool.Zoom));
        row.Children.Add(new Border { Width = 1, Margin = new Thickness(6, 8, 6, 8), Background = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)) });
        foreach (var c in PenColors)
        {
            var color = c;
            var dot = new Button
            {
                Width = 22, Height = 22, Margin = new Thickness(3, 8, 3, 8), Focusable = false, Cursor = Cursors.Hand, ToolTip = "Pen color",
                Template = DotTemplate(new SolidColorBrush(color)),
            };
            dot.Click += (_, e) => { SetPenColor(color); e.Handled = true; };
            dot.MouseLeftButtonUp += (_, e) => e.Handled = true;
            row.Children.Add(dot);
        }
        B(Ic.Delete, "Erase all ink on this slide (E)", EraseAllInk);
        row.Children.Add(new Border { Width = 1, Margin = new Thickness(6, 8, 6, 8), Background = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)) });
        B(Ic.Dismiss, "End the show (Esc)", Close);
        var bar = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(22, 0, 0, 20),
            Background = new SolidColorBrush(Color.FromArgb(170, 22, 16, 14)), CornerRadius = new CornerRadius(12), Padding = new Thickness(6, 4, 6, 4),
            Child = row, Opacity = 0,
        };
        bar.MouseLeftButtonUp += (_, e) => e.Handled = true;
        return bar;
    }

    public void ShowToolbarForScreenshot()
    {
        _toolbar.BeginAnimation(OpacityProperty, null);
        _toolbar.Opacity = 1;
    }

    private void UpdateToolbar()
    {
        foreach (var (tool, b) in _toolButtons)
            b.Background = tool == Tool ? new SolidColorBrush(Color.FromArgb(90, 255, 140, 80)) : Brushes.Transparent;
    }

    private static ControlTemplate ButtonTemplate()
    {
        var t = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(cp);
        t.VisualTree = border;
        var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(OpacityProperty, 0.75));
        t.Triggers.Add(hover);
        return t;
    }

    private static ControlTemplate DotTemplate(Brush fill)
    {
        var t = new ControlTemplate(typeof(Button));
        var e = new FrameworkElementFactory(typeof(Ellipse));
        e.SetValue(Shape.FillProperty, fill);
        e.SetValue(Shape.StrokeProperty, new SolidColorBrush(Color.FromArgb(160, 255, 255, 255)));
        e.SetValue(Shape.StrokeThicknessProperty, 1.5);
        t.VisualTree = e;
        return t;
    }

    // ===== Black and white screens, hints =====

    private void Blank(Color color)
    {
        if (IsBlanked) { Unblank(); return; }
        _blank.Background = new SolidColorBrush(color);
        _blank.Visibility = Visibility.Visible;
    }

    private void Unblank() => _blank.Visibility = Visibility.Collapsed;

    private void ShowHint(string text)
    {
        if (!App.Settings.ShowSlideShowHints) return;
        _hintText.Text = text;
        _hint.BeginAnimation(OpacityProperty, null);
        _hint.Opacity = 1;
        _hintTimer.Stop();
        _hintTimer.Start();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        if (mods == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.P: SetTool(ShowTool.Pen); break;
                case Key.I: SetTool(ShowTool.Highlighter); break;
                case Key.E: SetTool(ShowTool.Eraser); break;
                case Key.L: SetTool(ShowTool.Laser); break;
                case Key.A: SetTool(ShowTool.Arrow); break;
                case Key.M: _ink.Visibility = _ink.Visibility == Visibility.Visible ? Visibility.Hidden : Visibility.Visible; break;
                default: return;
            }
            e.Handled = true;
            return;
        }
        if (e.Key is >= Key.D0 and <= Key.D9 || e.Key is >= Key.NumPad0 and <= Key.NumPad9)
        {
            int digit = e.Key >= Key.NumPad0 ? e.Key - Key.NumPad0 : e.Key - Key.D0;
            _typedNumber += digit;
            ShowHint($"Go to slide {_typedNumber}…");
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Enter && _typedNumber.Length > 0)
        {
            if (int.TryParse(_typedNumber, out var n)) GoTo(n);
            _typedNumber = "";
            e.Handled = true;
            return;
        }
        _typedNumber = "";
        switch (e.Key)
        {
            case Key.Right or Key.Down or Key.PageDown or Key.Space or Key.Enter or Key.N: Next(); break;
            case Key.Left or Key.Up or Key.PageUp or Key.Back or Key.P: Previous(); break;
            case Key.Home: Unblank(); if (FirstVisible is Slide f) ShowSlide(f); break;
            case Key.End: Unblank(); if (Pres.Slides.LastOrDefault(s => !s.Hidden) is Slide l) ShowSlide(l); break;
            case Key.B or Key.OemPeriod: Blank(Colors.Black); break;
            case Key.W or Key.OemComma: Blank(Colors.White); break;
            case Key.E: EraseAllInk(); break;
            case Key.Z: SetTool(ShowTool.Zoom); break;
            case Key.OemPlus or Key.Add: ZoomAt(new Point(Pres.Width / 2, Pres.Height / 2), 1.25); break;
            case Key.OemMinus or Key.Subtract: ZoomAt(new Point(Pres.Width / 2, Pres.Height / 2), 0.8); break;
            case Key.Escape:
                if (IsZoomed) ResetZoom();
                else if (Tool != ShowTool.Arrow) SetTool(ShowTool.Arrow);
                else Close();
                break;
            default: return;
        }
        e.Handled = true;
    }
}
