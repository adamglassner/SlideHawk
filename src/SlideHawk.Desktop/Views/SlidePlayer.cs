using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>
/// Plays one slide: draws it, hides what enters later, runs its animations click by click, and plays its videos and
/// sounds. Used by the slide show, Morph, and the animation previews in the editor and on the Animations page.
/// </summary>
public sealed class SlidePlayer
{
    public Slide Slide { get; }
    public Grid View { get; }
    public List<AnimStep> Steps { get; }
    /// <summary>The next step to play.</summary>
    public int Next { get; private set; }
    public bool HasMoreClicks => Next < Steps.Count;
    public int ClickCount => Steps.Count(s => s.OnClick);
    public bool IsPlaying => _busyUntil > DateTime.Now;
    /// <summary>Sounds that keep playing across slides; the slide show plays these itself.</summary>
    public List<MediaClip> AcrossSlides { get; } = [];

    private readonly Dictionary<string, FrameworkElement> _visuals = [];
    private readonly Dictionary<string, (ScaleTransform S, RotateTransform R, TranslateTransform T)> _xf = [];
    private readonly List<(MediaClip Clip, MediaElement Player)> _media = [];
    private readonly bool _playMedia;
    private DateTime _busyUntil = DateTime.MinValue;
    private readonly Presentation _p;

    /// <summary>Animations run at this speed (the self-test and screenshots use instant).</summary>
    public static bool Instant => SelfTest.IsRunning || Screenshots.IsRunning;

    public SlidePlayer(Slide slide, bool playMedia = true, bool showing = true)
    {
        Slide = slide;
        _p = slide.Presentation;
        _playMedia = playMedia;
        View = SlideRenderer.Render(slide);
        Steps = Animations.Steps(slide);
        var canvas = View.Children.OfType<Canvas>().LastOrDefault();
        if (canvas != null)
            foreach (FrameworkElement fe in canvas.Children)
                if (fe.Tag is string id) _visuals[id] = fe;
        foreach (var e in slide.Elements)
        {
            if (!_visuals.TryGetValue(e.Id, out var fe)) continue;
            var s = new ScaleTransform(1, 1);
            var r = new RotateTransform(e.Rotation);
            var t = new TranslateTransform();
            fe.RenderTransformOrigin = new Point(0.5, 0.5);
            fe.RenderTransform = new TransformGroup { Children = { s, r, t } };
            _xf[e.Id] = (s, r, t);
            if (e is MediaClip { Kind: MediaKind.Audio, HideDuringShow: true } && showing) fe.Visibility = Visibility.Hidden;
        }
        foreach (var id in Animations.HiddenAtStart(slide))
            if (_visuals.TryGetValue(id, out var fe)) fe.Opacity = 0;
        if (playMedia && canvas != null) SetUpMedia(canvas);
    }

    public FrameworkElement? VisualOf(string elementId) => _visuals.GetValueOrDefault(elementId);
    public (ScaleTransform S, RotateTransform R, TranslateTransform T)? TransformOf(string elementId) => _xf.TryGetValue(elementId, out var x) ? x : null;

    /// <summary>Call when the slide is on screen: plays what starts by itself, and videos set to play automatically.</summary>
    public void Start()
    {
        if (Steps.Count > 0 && !Steps[0].OnClick) PlayStep(0, Instant);
        foreach (var (clip, player) in _media)
            if (clip.AutoPlay) Play(clip, player);
    }

    /// <summary>Plays the next click's animations. If the previous ones are still running they finish at once first.
    /// Returns false when there's nothing left (the slide show then goes to the next slide).</summary>
    public bool Advance()
    {
        if (IsPlaying && Next > 0) { PlayStep(Next - 1, instant: true); _busyUntil = DateTime.MinValue; return true; }
        if (!HasMoreClicks) return false;
        PlayStep(Next, Instant);
        return true;
    }

    /// <summary>Shows the slide as it looks after every animation (used when going back to a slide).</summary>
    public void FinishAll()
    {
        while (Next < Steps.Count) PlayStep(Next, instant: true);
        _busyUntil = DateTime.MinValue;
    }

    public void Stop()
    {
        foreach (var (_, player) in _media)
        {
            try { player.Stop(); player.Close(); } catch { }
        }
        _media.Clear();
    }

    // ===== Animation =====

    private void PlayStep(int index, bool instant)
    {
        var step = Steps[index];
        Next = index + 1;
        foreach (var (anim, begin) in step.Items)
            if (_visuals.TryGetValue(anim.ElementId, out var fe) && _xf.TryGetValue(anim.ElementId, out var xf))
                Apply(anim, fe, xf, instant ? 0 : begin + anim.Delay, instant);
        _busyUntil = instant ? DateTime.MinValue : DateTime.Now.AddSeconds(step.Length);
    }

    private void Apply(SlideAnimation a, FrameworkElement fe, (ScaleTransform S, RotateTransform R, TranslateTransform T) xf, double begin, bool instant)
    {
        var el = Slide.Elements.First(e => e.Id == a.ElementId);
        double baseOpacity = el.Opacity;
        if (instant) { Settle(a, el, fe, xf); return; }
        var bt = TimeSpan.FromSeconds(begin);
        var dur = new Duration(TimeSpan.FromSeconds(instant ? 0 : Math.Max(0.01, a.Duration)));
        var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        var easeIn = new CubicEase { EasingMode = EasingMode.EaseIn };
        double W = _p.Width, H = _p.Height;
        int repeat = Math.Max(1, a.Repeat);

        DoubleAnimation To(double to, IEasingFunction? ease = null, double? from = null) =>
            new() { From = from, To = to, BeginTime = bt, Duration = dur, EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd };

        void Opacity(double from, double to, bool discrete = false)
        {
            if (discrete || instant)
            {
                var k = new DoubleAnimationUsingKeyFrames { BeginTime = bt, FillBehavior = FillBehavior.HoldEnd };
                k.KeyFrames.Add(new DiscreteDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                fe.BeginAnimation(UIElement.OpacityProperty, k);
            }
            else fe.BeginAnimation(UIElement.OpacityProperty, To(to, null, from));
        }

        (double dx, double dy) Offscreen(AnimDirection d) => d switch
        {
            AnimDirection.Left => (-(el.X + el.W + 40), 0),
            AnimDirection.Right => (W - el.X + 40, 0),
            AnimDirection.Top => (0, -(el.Y + el.H + 40)),
            _ => (0, H - el.Y + 40),
        };
        (double dx, double dy) Near(AnimDirection d) => d switch
        {
            AnimDirection.Left => (-70, 0), AnimDirection.Right => (70, 0), AnimDirection.Top => (0, -70), _ => (0, 70),
        };
        void Move(double fromX, double fromY, double toX, double toY, IEasingFunction ease)
        {
            xf.T.BeginAnimation(TranslateTransform.XProperty, To(toX, ease, fromX));
            xf.T.BeginAnimation(TranslateTransform.YProperty, To(toY, ease, fromY));
        }
        void Scale(double? from, double to, IEasingFunction? ease = null, bool reverse = false)
        {
            foreach (var prop in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            {
                var an = To(to, ease, from);
                if (reverse && !instant) { an.AutoReverse = true; an.RepeatBehavior = new RepeatBehavior(repeat); an.FillBehavior = FillBehavior.Stop; }
                xf.S.BeginAnimation(prop, instant && reverse ? null : an);
            }
        }
        void Wipe(bool show)
        {
            if (instant) { fe.OpacityMask = null; Opacity(show ? 0 : baseOpacity, show ? baseOpacity : 0, true); return; }
            var (sx, sy, ex, ey) = a.Direction switch
            {
                AnimDirection.Left => (0.0, 0.0, 1.0, 0.0),
                AnimDirection.Right => (1.0, 0.0, 0.0, 0.0),
                AnimDirection.Top => (0.0, 0.0, 0.0, 1.0),
                _ => (0.0, 1.0, 0.0, 0.0),
            };
            var mask = new LinearGradientBrush { StartPoint = new Point(sx, sy), EndPoint = new Point(ex, ey), MappingMode = BrushMappingMode.RelativeToBoundingBox };
            var s1 = new GradientStop(show ? Colors.Black : Colors.Transparent, 0);
            var s2 = new GradientStop(show ? Colors.Transparent : Colors.Black, 0);
            mask.GradientStops.Add(s1);
            mask.GradientStops.Add(s2);
            fe.OpacityMask = mask;
            Opacity(show ? 0 : baseOpacity, show ? baseOpacity : baseOpacity, true);
            var a1 = new DoubleAnimation(0, 1, dur) { BeginTime = bt };
            var a2 = new DoubleAnimation(0.02, 1.02, dur) { BeginTime = bt };
            a2.Completed += (_, _) =>
            {
                fe.OpacityMask = null;
                if (!show) Opacity(baseOpacity, 0, true);
            };
            s1.BeginAnimation(GradientStop.OffsetProperty, a1);
            s2.BeginAnimation(GradientStop.OffsetProperty, a2);
        }

        switch (a.Effect)
        {
            // ----- Entrances -----
            case AnimEffect.Appear: Opacity(0, baseOpacity, true); break;
            case AnimEffect.Fade: Opacity(0, baseOpacity); break;
            case AnimEffect.FlyIn:
            {
                var (dx, dy) = Offscreen(a.Direction);
                Opacity(0, baseOpacity, true);
                Move(dx, dy, 0, 0, easeOut);
                break;
            }
            case AnimEffect.FloatIn:
            {
                var (dx, dy) = Near(a.Direction);
                Opacity(0, baseOpacity);
                Move(dx, dy, 0, 0, easeOut);
                break;
            }
            case AnimEffect.Wipe: Wipe(true); break;
            case AnimEffect.Zoom: Opacity(0, baseOpacity); Scale(0.3, 1, easeOut); break;
            case AnimEffect.Grow:
                Opacity(0, baseOpacity);
                Scale(0.05, 1, easeOut);
                xf.R.BeginAnimation(RotateTransform.AngleProperty, To(el.Rotation, easeOut, el.Rotation - 90));
                break;
            case AnimEffect.Bounce:
                Opacity(0, baseOpacity, true);
                Move(0, -Math.Min(260, el.Y + el.H), 0, 0, new BounceEase { Bounces = 3, Bounciness = 2.4, EasingMode = EasingMode.EaseOut });
                break;
            case AnimEffect.Swivel:
                Opacity(0, baseOpacity);
                xf.S.BeginAnimation(ScaleTransform.ScaleXProperty, To(1, new ElasticEase { Oscillations = 2, Springiness = 4, EasingMode = EasingMode.EaseOut }, 0));
                break;

            // ----- Emphasis -----
            case AnimEffect.Pulse: Scale(null, 1.08, new SineEase(), reverse: true); break;
            case AnimEffect.GrowShrink: Scale(null, 1.2, easeOut); break;
            case AnimEffect.Spin:
            {
                var spin = new DoubleAnimation { By = 360, BeginTime = bt, Duration = dur, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }, RepeatBehavior = instant ? new RepeatBehavior(1) : new RepeatBehavior(repeat) };
                if (instant) xf.R.BeginAnimation(RotateTransform.AngleProperty, null);
                else xf.R.BeginAnimation(RotateTransform.AngleProperty, spin);
                break;
            }
            case AnimEffect.Teeter:
            {
                if (instant) break;
                var k = new DoubleAnimationUsingKeyFrames { BeginTime = bt, RepeatBehavior = new RepeatBehavior(repeat), FillBehavior = FillBehavior.Stop };
                double r0 = el.Rotation, step = dur.TimeSpan.TotalSeconds / 4;
                k.KeyFrames.Add(new EasingDoubleKeyFrame(r0 - 6, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(step))));
                k.KeyFrames.Add(new EasingDoubleKeyFrame(r0 + 6, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(step * 2))));
                k.KeyFrames.Add(new EasingDoubleKeyFrame(r0 - 3, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(step * 3))));
                k.KeyFrames.Add(new EasingDoubleKeyFrame(r0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(step * 4))));
                xf.R.BeginAnimation(RotateTransform.AngleProperty, k);
                break;
            }
            case AnimEffect.Transparency: fe.BeginAnimation(UIElement.OpacityProperty, To(baseOpacity * 0.45)); break;
            case AnimEffect.ColorPulse:
            {
                if (instant) break;
                var glow = new DropShadowEffect { Color = SlideRenderer.C("accent", _p.Theme), ShadowDepth = 0, BlurRadius = 0, Opacity = 0.95 };
                fe.Effect = glow;
                var g = new DoubleAnimation(0, 36, dur) { BeginTime = bt, AutoReverse = true, RepeatBehavior = new RepeatBehavior(repeat) };
                g.Completed += (_, _) => { if (fe.Effect == glow) fe.Effect = null; };
                glow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, g);
                break;
            }

            // ----- Exits -----
            case AnimEffect.Disappear: Opacity(baseOpacity, 0, true); break;
            case AnimEffect.FadeOut: Opacity(baseOpacity, 0); break;
            case AnimEffect.FlyOut:
            {
                var (dx, dy) = Offscreen(a.Direction);
                Move(0, 0, dx, dy, easeIn);
                var hide = new DoubleAnimationUsingKeyFrames { BeginTime = bt, FillBehavior = FillBehavior.HoldEnd };
                hide.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(dur.TimeSpan)));
                fe.BeginAnimation(UIElement.OpacityProperty, hide);
                break;
            }
            case AnimEffect.FloatOut:
            {
                var (dx, dy) = Near(a.Direction);
                Opacity(baseOpacity, 0);
                Move(0, 0, dx, dy, easeIn);
                break;
            }
            case AnimEffect.WipeOut: Wipe(false); break;
            case AnimEffect.ZoomOut: Opacity(baseOpacity, 0); Scale(1, 0.3, easeIn); break;
            case AnimEffect.Shrink: Opacity(baseOpacity, 0); Scale(1, 0.05, easeIn); break;
        }
    }

    /// <summary>Puts an element straight into the state an animation leaves it in (skipping ahead, or the self-test).</summary>
    private static void Settle(SlideAnimation a, SlideElement el, FrameworkElement fe, (ScaleTransform S, RotateTransform R, TranslateTransform T) xf)
    {
        void Hold(DependencyObject o, DependencyProperty p, double v)
        {
            ((IAnimatable)o).BeginAnimation(p, null);
            o.SetValue(p, v);
        }
        fe.OpacityMask = null;
        var cat = Animations.Category(a.Effect);
        if (cat != AnimCategory.Emphasis)
        {
            Hold(xf.T, TranslateTransform.XProperty, 0);
            Hold(xf.T, TranslateTransform.YProperty, 0);
            Hold(xf.S, ScaleTransform.ScaleXProperty, 1);
            Hold(xf.S, ScaleTransform.ScaleYProperty, 1);
            Hold(xf.R, RotateTransform.AngleProperty, el.Rotation);
            Hold(fe, UIElement.OpacityProperty, cat == AnimCategory.Entrance ? el.Opacity : 0);
            return;
        }
        switch (a.Effect)
        {
            case AnimEffect.GrowShrink:
                Hold(xf.S, ScaleTransform.ScaleXProperty, 1.2);
                Hold(xf.S, ScaleTransform.ScaleYProperty, 1.2);
                break;
            case AnimEffect.Transparency: Hold(fe, UIElement.OpacityProperty, el.Opacity * 0.45); break;
            case AnimEffect.Spin: Hold(xf.R, RotateTransform.AngleProperty, el.Rotation); break;
        }
    }

    // ===== Video and sound =====

    private void SetUpMedia(Canvas canvas)
    {
        foreach (var clip in Slide.Elements.OfType<MediaClip>())
        {
            if (clip.MediaId == null || _p.MediaData(clip.MediaId) == null) continue;
            if (clip.Kind == MediaKind.Audio && clip.PlayAcrossSlides) { AcrossSlides.Add(clip); continue; }
            var path = MediaCache.PathFor(_p, clip.MediaId);
            if (path == null) continue;
            var player = new MediaElement
            {
                LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, Volume = clip.Volume, Stretch = Stretch.UniformToFill,
                Width = clip.W, Height = clip.H, Visibility = Visibility.Hidden, IsHitTestVisible = false, ScrubbingEnabled = true,
            };
            Canvas.SetLeft(player, clip.X);
            Canvas.SetTop(player, clip.Y);
            if (clip.Kind == MediaKind.Video) canvas.Children.Add(player);
            else { player.Width = player.Height = 0; canvas.Children.Add(player); }
            var c = clip;
            player.MediaOpened += (_, _) =>
            {
                if (c.TrimStart > 0) player.Position = TimeSpan.FromSeconds(c.TrimStart);
                if (c.Kind == MediaKind.Video) player.Visibility = Visibility.Visible;
            };
            player.MediaEnded += (_, _) =>
            {
                if (c.Loop) { player.Position = TimeSpan.FromSeconds(c.TrimStart); player.Play(); }
                else if (c.Kind == MediaKind.Video) player.Visibility = Visibility.Hidden;
            };
            if (c.TrimEnd > 0)
            {
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                timer.Tick += (_, _) =>
                {
                    if (!player.NaturalDuration.HasTimeSpan) return;
                    var end = player.NaturalDuration.TimeSpan - TimeSpan.FromSeconds(c.TrimEnd);
                    if (player.Position >= end)
                    {
                        if (c.Loop) player.Position = TimeSpan.FromSeconds(c.TrimStart);
                        else { player.Pause(); timer.Stop(); }
                    }
                };
                player.Loaded += (_, _) => timer.Start();
                player.Unloaded += (_, _) => timer.Stop();
            }
            player.Source = new Uri(path);
            _media.Add((clip, player));
        }
    }

    private readonly HashSet<MediaElement> _playing = [];

    private void Play(MediaClip clip, MediaElement player)
    {
        if (Instant) return;
        try { player.Play(); _playing.Add(player); } catch { }
    }

    /// <summary>Clicking a video or sound in the show plays or pauses it. Returns true if the point hit one.</summary>
    public bool ToggleMediaAt(Point slidePoint)
    {
        foreach (var (clip, player) in _media)
        {
            if (!clip.Bounds.Contains(slidePoint)) continue;
            if (_playing.Contains(player)) { player.Pause(); _playing.Remove(player); }
            else Play(clip, player);
            return true;
        }
        return false;
    }

    public bool HasMediaAt(Point slidePoint) => _media.Any(m => m.Clip.Bounds.Contains(slidePoint));
}

/// <summary>Video and sound files written out to a temporary folder so Windows Media can play them.</summary>
public static class MediaCache
{
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "SlideHawk", "media");

    public static string? PathFor(Presentation p, string mediaId)
    {
        if (p.MediaData(mediaId) is not byte[] data || !p.Media.TryGetValue(mediaId, out var item)) return null;
        try
        {
            Directory.CreateDirectory(Folder);
            var path = Path.Combine(Folder, mediaId + item.Extension);
            if (!File.Exists(path) || new FileInfo(path).Length != data.Length) File.WriteAllBytes(path, data);
            return path;
        }
        catch { return null; }
    }
}

/// <summary>Morph: things that appear on both slides glide from where they were to where they are now.</summary>
public static class Morph
{
    /// <summary>Pairs each element of <paramref name="to"/> with the element of <paramref name="from"/> it continues:
    /// copies made by duplicating a slide, then the same "!!name", then the same text, picture or shape.</summary>
    public static Dictionary<string, SlideElement> Match(Slide from, Slide to)
    {
        var map = new Dictionary<string, SlideElement>();
        var used = new HashSet<string>();
        void Pass(Func<SlideElement, SlideElement, bool> same)
        {
            foreach (var b in to.Elements)
            {
                if (map.ContainsKey(b.Id)) continue;
                var cands = from.Elements.Where(a => !used.Contains(a.Id) && a.GetType() == b.GetType() && same(a, b)).ToList();
                if (cands.Count == 0) continue;
                map[b.Id] = cands[0];
                used.Add(cands[0].Id);
            }
        }
        Pass((a, b) => a.MorphId == b.MorphId);
        Pass((a, b) => b.Name.StartsWith("!!") && a.Name == b.Name);
        Pass((a, b) => Key(a) is string k && k == Key(b));
        return map;
    }

    private static string? Key(SlideElement e) => e switch
    {
        ShapeElement s => $"shape:{s.Shape}:{s.Fill}:{s.PlainText}",
        TextFrame t when t.HasText => $"text:{t.Role}:{t.PlainText}",
        PictureElement p when p.MediaId != null => $"pic:{p.MediaId}",
        PictureElement p when p.Illustration != PictureKind.None => $"ill:{p.Illustration}",
        MediaClip m when m.MediaId != null => $"media:{m.MediaId}",
        _ => null,
    };

    /// <summary>Plays Morph from the slide showing in <paramref name="oldView"/> to <paramref name="next"/>, which must
    /// already be on the stage on top. Calls <paramref name="done"/> at the end.</summary>
    public static void Play(Slide from, FrameworkElement oldView, Dictionary<string, FrameworkElement> oldVisuals, SlidePlayer next, double seconds, Action done)
    {
        var dur = new Duration(TimeSpan.FromSeconds(seconds));
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        var match = Match(from, next.Slide);
        var hiddenAtStart = Animations.HiddenAtStart(next.Slide);
        // New background fades in over the old slide
        var elementsCanvas = next.View.Children.OfType<Canvas>().LastOrDefault();
        foreach (UIElement layer in next.View.Children)
            if (layer != elementsCanvas) layer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, dur) { EasingFunction = ease });
        foreach (var b in next.Slide.Elements)
        {
            var fe = next.VisualOf(b.Id);
            if (fe == null || hiddenAtStart.Contains(b.Id)) continue;
            if (match.TryGetValue(b.Id, out var a) && next.TransformOf(b.Id) is { } xf)
            {
                var (s, r, t) = xf;
                if (oldVisuals.TryGetValue(a.Id, out var oldFe)) { oldFe.BeginAnimation(UIElement.OpacityProperty, null); oldFe.Opacity = 0; }
                double sx = b.W > 0 ? a.W / b.W : 1, sy = b.H > 0 ? a.H / b.H : 1;
                double dx = a.X + a.W / 2 - (b.X + b.W / 2), dy = a.Y + a.H / 2 - (b.Y + b.H / 2);
                s.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(sx, 1, dur) { EasingFunction = ease });
                s.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(sy, 1, dur) { EasingFunction = ease });
                r.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(a.Rotation, b.Rotation, dur) { EasingFunction = ease });
                t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(dx, 0, dur) { EasingFunction = ease });
                t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(dy, 0, dur) { EasingFunction = ease });
                fe.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(a.Opacity, b.Opacity, dur) { EasingFunction = ease });
            }
            else fe.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, b.Opacity, dur) { EasingFunction = ease });
        }
        // What's left of the old slide (things that don't continue) fades out
        var fade = new DoubleAnimation(1, 0, dur) { EasingFunction = ease };
        fade.Completed += (_, _) => done();
        oldView.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    /// <summary>The visual of each element in a slide view drawn by <see cref="SlideRenderer.Render"/>.</summary>
    public static Dictionary<string, FrameworkElement> Visuals(FrameworkElement view)
    {
        var map = new Dictionary<string, FrameworkElement>();
        var grid = view as Grid ?? (view as Viewbox)?.Child as Grid;
        var canvas = grid?.Children.OfType<Canvas>().LastOrDefault();
        if (canvas != null) foreach (FrameworkElement fe in canvas.Children) if (fe.Tag is string id) map[id] = fe;
        return map;
    }
}
