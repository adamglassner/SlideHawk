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
/// The slide show: full screen and black around the slide. Click, Space, Enter, the right arrow or Page Down go forward;
/// the left arrow, Backspace or Page Up go back; Home and End jump; B and W black or white out the screen; Esc ends the show.
/// Each slide arrives with its transition (fade, push, wipe, zoom; Morph plays as a smooth fade for now).
/// </summary>
public sealed class SlideShowWindow : Window
{
    public Deck Deck { get; }
    /// <summary>The slide showing, or null on the "end of slide show" screen.</summary>
    public Slide? Current { get; private set; }
    /// <summary>The last real slide shown, so the editor can pick up there afterwards.</summary>
    public Slide? LastSlide { get; private set; }
    public bool AtEnd => Current == null;

    private readonly Grid _stage = new() { ClipToBounds = true };
    private readonly Border _blank = new() { Visibility = Visibility.Collapsed };
    private readonly Border _hint;
    private readonly TextBlock _hintText = new() { Foreground = Brushes.White, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
    private readonly DispatcherTimer _hintTimer = new() { Interval = TimeSpan.FromSeconds(2.2) };

    public SlideShowWindow(Deck deck, Slide start)
    {
        Deck = deck;
        Title = $"{deck.Name} - Slide show";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Background = Brushes.Black;
        ShowInTaskbar = true;
        Cursor = Cursors.Arrow;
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
        MouseLeftButtonUp += (_, _) => Next();
        MouseRightButtonUp += (_, _) => Previous();
        MouseWheel += (_, e) => { if (e.Delta < 0) Next(); else Previous(); };
        Loaded += (_, _) => { Activate(); Focus(); };
        Closed += (_, _) => _hintTimer.Stop();

        ShowSlide(start, animate: false);
        ShowHint("Esc to end the show  ·  arrows to move");
    }

    public void Next()
    {
        if (_blank.Visibility == Visibility.Visible) { Unblank(); return; }
        if (Current == null) { Close(); return; }
        if (Current.Next is Slide n) ShowSlide(n);
        else ShowEnd();
    }

    public void Previous()
    {
        if (_blank.Visibility == Visibility.Visible) { Unblank(); return; }
        if (Current == null) { if (LastSlide != null) ShowSlide(LastSlide); return; }
        if (Current.Previous is Slide p) ShowSlide(p, forward: false);
    }

    public void GoTo(int number)
    {
        if (number >= 1 && number <= Deck.Slides.Count) ShowSlide(Deck.Slides[number - 1]);
    }

    private void ShowSlide(Slide slide, bool animate = true, bool forward = true)
    {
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
        else
        {
            PlayTransition(view, old, slide.Transition, forward);
        }
        ShowHint($"{slide.Number} / {Deck.Slides.Count}");
    }

    private void PlayTransition(FrameworkElement view, FrameworkElement? old, TransitionKind kind, bool forward)
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        var duration = TimeSpan.FromMilliseconds(kind == TransitionKind.Morph ? 700 : 450);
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
                var a1 = new DoubleAnimation(0, 1.0, duration) { EasingFunction = ease };
                var a2 = new DoubleAnimation(0.08, 1.08, duration) { EasingFunction = ease };
                a2.Completed += (_, _) => Done();
                s1.BeginAnimation(GradientStop.OffsetProperty, a1);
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
        _stage.Children.Clear();
        var text = new TextBlock
        {
            Text = "End of slide show. Click to exit.", Foreground = new SolidColorBrush(Color.FromRgb(200, 200, 200)), FontSize = 22,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 36, 0, 0),
        };
        _stage.Children.Add(text);
    }

    private void Blank(Color color)
    {
        if (_blank.Visibility == Visibility.Visible) { Unblank(); return; }
        _blank.Background = new SolidColorBrush(color);
        _blank.Visibility = Visibility.Visible;
    }

    private void Unblank() => _blank.Visibility = Visibility.Collapsed;

    public bool IsBlanked => _blank.Visibility == Visibility.Visible;

    private void ShowHint(string text)
    {
        _hintText.Text = text;
        _hint.BeginAnimation(OpacityProperty, null);
        _hint.Opacity = 1;
        _hintTimer.Stop();
        _hintTimer.Start();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Right: case Key.Down: case Key.PageDown: case Key.Space: case Key.Enter: case Key.N: Next(); break;
            case Key.Left: case Key.Up: case Key.PageUp: case Key.Back: case Key.P: Previous(); break;
            case Key.Home: Unblank(); ShowSlide(Deck.Slides[0]); break;
            case Key.End: Unblank(); ShowSlide(Deck.Slides[Deck.Slides.Count - 1]); break;
            case Key.B: case Key.OemPeriod: Blank(Colors.Black); break;
            case Key.W: case Key.OemComma: Blank(Colors.White); break;
            case Key.Escape: Close(); break;
            default: return;
        }
        e.Handled = true;
    }
}
