using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>
/// The slide show: full screen and black around the slide. Click, Space, Enter, the right arrow or Page Down go
/// forward; the left arrow, Backspace or Page Up go back; type a slide number and Enter to jump; Home and End; B and
/// W black or white out the screen; Esc ends the show. Hidden slides are skipped, slides with timings move on by
/// themselves, and a looping show starts over until Esc. Each slide arrives with its transition at its speed.
/// </summary>
public sealed class SlideShowWindow : Window
{
    public Presentation Pres { get; }
    /// <summary>The slide showing, or null on the "end of slide show" screen.</summary>
    public Slide? Current { get; private set; }
    /// <summary>The last real slide shown, so the editor can pick up there afterwards.</summary>
    public Slide? LastSlide { get; private set; }
    public bool AtEnd => Current == null;
    public bool IsBlanked => _blank.Visibility == Visibility.Visible;

    private readonly Grid _stage = new() { ClipToBounds = true };
    private readonly Border _blank = new() { Visibility = Visibility.Collapsed };
    private readonly Border _hint;
    private readonly TextBlock _hintText = new() { Foreground = Brushes.White, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
    private readonly DispatcherTimer _hintTimer = new() { Interval = TimeSpan.FromSeconds(2.2) };
    private readonly DispatcherTimer _advance = new();
    private string _typedNumber = "";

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

        var root = new Grid { Background = Brushes.Black };
        root.Children.Add(_stage);
        root.Children.Add(_blank);
        _hint = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 24, 22),
            Background = new SolidColorBrush(Color.FromArgb(150, 20, 12, 9)), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 8, 14, 8),
            Child = _hintText, Opacity = 0, IsHitTestVisible = false,
        };
        root.Children.Add(_hint);
        Content = root;

        _hintTimer.Tick += (_, _) => { _hintTimer.Stop(); _hint.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(400))); };
        _advance.Tick += (_, _) => { _advance.Stop(); Next(byTimer: true); };
        MouseLeftButtonUp += (_, _) => { if (Current == null || Current.AdvanceOnClick || IsBlanked) Next(); };
        MouseRightButtonUp += (_, _) => Previous();
        MouseWheel += (_, e) => { if (e.Delta < 0) Next(); else Previous(); };
        Loaded += (_, _) => { Activate(); Focus(); };
        Closed += (_, _) => { _hintTimer.Stop(); _advance.Stop(); };

        if (start.Hidden) start = NextVisible(start) ?? start;
        ShowSlide(start, animate: false);
        ShowHint("Esc to end the show  ·  arrows to move");
    }

    private Slide? NextVisible(Slide s) { var n = s.Next; while (n != null && n.Hidden) n = n.Next; return n; }
    private Slide? PreviousVisible(Slide s) { var p = s.Previous; while (p != null && p.Hidden) p = p.Previous; return p; }
    private Slide? FirstVisible => Pres.Slides.FirstOrDefault(s => !s.Hidden);

    public void Next() => Next(byTimer: false);

    private void Next(bool byTimer)
    {
        if (IsBlanked) { Unblank(); return; }
        if (Current == null)
        {
            if (Pres.Loop && FirstVisible is Slide again) { ShowSlide(again); return; }
            Close();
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
        Current = slide;
        LastSlide = slide;
        var view = SlideRenderer.View(slide);
        var old = _stage.Children.Count > 0 ? _stage.Children[_stage.Children.Count - 1] as FrameworkElement : null;
        _stage.Children.Add(view);
        if (!animate || SelfTest.IsRunning || Screenshots.IsRunning || slide.Transition == TransitionKind.None)
        {
            _stage.Children.Clear();
            _stage.Children.Add(view);
        }
        else PlayTransition(view, old, slide.Transition, forward, Math.Clamp(slide.TransitionDuration, 0.1, 10));
        if (slide.AdvanceAfter is double after && !SelfTest.IsRunning && !Screenshots.IsRunning)
        {
            _advance.Interval = TimeSpan.FromSeconds(Math.Max(0.1, after + (animate ? slide.TransitionDuration : 0)));
            _advance.Start();
        }
        ShowHint($"{slide.Number} / {Pres.Slides.Count}");
    }

    private void PlayTransition(FrameworkElement view, FrameworkElement? old, TransitionKind kind, bool forward, double seconds)
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        var duration = TimeSpan.FromSeconds(seconds);
        void Done() { _stage.Children.Clear(); _stage.Children.Add(view); view.RenderTransform = Transform.Identity; view.OpacityMask = null; }
        double width = Math.Max(1, _stage.ActualWidth);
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
                view.Opacity = 0;
                var fade = new DoubleAnimation(0, 1, duration) { EasingFunction = ease };
                fade.Completed += (_, _) => Done();
                view.BeginAnimation(OpacityProperty, fade);
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, duration) { EasingFunction = ease });
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, duration) { EasingFunction = ease });
                break;
            }
            default: // Fade, and Morph until real morphing arrives
            {
                view.Opacity = 0;
                var fade = new DoubleAnimation(0, 1, duration) { EasingFunction = ease };
                fade.Completed += (_, _) => Done();
                view.BeginAnimation(OpacityProperty, fade);
                break;
            }
        }
    }

    private void ShowEnd()
    {
        Current = null;
        _advance.Stop();
        _stage.Children.Clear();
        if (App.Settings.EndWithBlackSlide)
            _stage.Children.Add(new TextBlock
            {
                Text = "End of slide show. Click to exit.", Foreground = new SolidColorBrush(Color.FromRgb(200, 200, 200)), FontSize = 22,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 36, 0, 0),
            });
        else Close();
    }

    private void Blank(Color color)
    {
        if (IsBlanked) { Unblank(); return; }
        _blank.Background = new SolidColorBrush(color);
        _blank.Visibility = Visibility.Visible;
    }

    private void Unblank() => _blank.Visibility = Visibility.Collapsed;

    private void ShowHint(string text)
    {
        if (!App.Settings.ShowSlideShowHints && !text.Contains('/')) return;
        _hintText.Text = text;
        _hint.BeginAnimation(OpacityProperty, null);
        _hint.Opacity = 1;
        _hintTimer.Stop();
        _hintTimer.Start();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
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
            case Key.Escape: Close(); break;
            default: return;
        }
        e.Handled = true;
    }
}
