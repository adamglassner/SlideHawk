using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>The Animations tab, the animation pane, previews, and inserting video and sound.</summary>
public sealed partial class EditorView
{
    private AnimSettings? _painter;
    private Border? _preview;

    /// <summary>The animation pane is showing in place of the format pane.</summary>
    public bool AnimationPaneVisible => _formatPane.AnimationMode;

    /// <summary>The animations of what's selected: each selected element's last one (or all of them on one element).</summary>
    public List<SlideAnimation> SelectedAnimations()
    {
        if (_formatPane.AnimationMode && _formatPane.PickedAnimation is SlideAnimation picked && Current.Animations.Contains(picked)) return [picked];
        var sel = Canvas.Selection;
        return sel.Select(e => Current.Animations.LastOrDefault(a => a.ElementId == e.Id)).Where(a => a != null).Cast<SlideAnimation>().ToList();
    }

    private void AnimationsTab()
    {
        var sel = Canvas.Selection.Where(e => e.Role != "deco" || !e.Locked).ToList();
        var anims = SelectedAnimations();
        var current = anims.FirstOrDefault();
        Big("Preview", Ic.Play, PreviewAnimations, "Play this slide's animations here");
        Sep();
        foreach (var effect in new[] { AnimEffect.Appear, AnimEffect.Fade, AnimEffect.FlyIn, AnimEffect.FloatIn, AnimEffect.Wipe, AnimEffect.Zoom, AnimEffect.Pulse, AnimEffect.FadeOut })
        {
            var ef = effect;
            var glyph = Animations.Category(ef) switch { AnimCategory.Entrance => Ic.Entrance, AnimCategory.Emphasis => Ic.Emphasis, _ => Ic.Exit };
            var b = Big(Animations.Name(ef), glyph, () => ApplyEffect(ef), $"{Animations.Category(ef)}: {Animations.Name(ef)}");
            if (current?.Effect == ef) b.SetResourceReference(BackgroundProperty, "Brush.AccentSoft");
            b.IsEnabled = sel.Count > 0;
        }
        Button? more = null;
        more = Big("More", Ic.Animation, () => ShowMenu(more!, m => EffectMenu(m, ApplyEffect)), "Every entrance, emphasis and exit effect", dropdown: true);
        more.IsEnabled = sel.Count > 0;
        Button? options = null;
        options = Big("Effect options", Ic.ArrowRight, () => ShowMenu(options!, m =>
        {
            foreach (var d in Enum.GetValues<AnimDirection>())
            {
                var dir = d;
                var mi = new MenuItem { Header = $"From {d.ToString().ToLowerInvariant()}", IsCheckable = true, IsChecked = current?.Direction == d };
                mi.Click += (_, _) => { AnimationOps.Update(Doc, Current, SelectedAnimations(), a => a.Direction = dir); SetTab("Animations"); };
                m.Items.Add(mi);
            }
        }), "Which way it comes in or goes out", dropdown: true);
        options.IsEnabled = current != null && Animations.HasDirection(current.Effect);
        Sep();
        Button? add = null;
        add = Big("Add animation", Ic.Add, () => ShowMenu(add!, m => EffectMenu(m, ef => { AnimationOps.Add(Doc, Current, Canvas.Selection, ef); SetTab("Animations"); })), "Add another animation to what's selected", dropdown: true);
        add.IsEnabled = sel.Count > 0;
        var pane = Big("Animation pane", Ic.Timeline, ToggleAnimationPane, "Every animation on this slide, in order");
        if (AnimationPaneVisible) pane.SetResourceReference(BackgroundProperty, "Brush.AccentSoft");
        var painter = Big("Painter", Ic.Brush, () =>
        {
            if (current == null) return;
            _painter = current.Clone();
            Toaster.Show("Now click something on the slide to give it the same animation.");
        }, "Copy this animation to something else");
        painter.IsEnabled = current != null;
        Big("Build slide", Ic.NumberList, () =>
        {
            int n = AnimationOps.BuildSlide(Doc, Current);
            Toaster.Show(n == 0 ? "Nothing on this slide to animate." : $"{n} things now float in one click at a time.");
            SetTab("Animations");
        }, "Bring in everything below the title one click at a time");
        Sep();

        // Timing
        var start = new ComboBox { Width = 136, ItemsSource = Enum.GetValues<AnimStart>().Select(Animations.StartName).ToList(), SelectedIndex = current == null ? -1 : (int)current.Start, IsEnabled = current != null, ToolTip = "When it starts" };
        start.SelectionChanged += (_, _) =>
        {
            if (_updatingRibbon || start.SelectedIndex < 0 || current == null || (int)current.Start == start.SelectedIndex) return;
            AnimationOps.Update(Doc, Current, SelectedAnimations(), a => a.Start = (AnimStart)start.SelectedIndex);
        };
        var duration = NumberBox(current?.Duration, "Duration in seconds", v => v > 0 && v <= 60, v => AnimationOps.Update(Doc, Current, SelectedAnimations(), a => a.Duration = v));
        var delay = NumberBox(current?.Delay, "Delay in seconds", v => v >= 0 && v <= 60, v => AnimationOps.Update(Doc, Current, SelectedAnimations(), a => a.Delay = v));
        var timing = new StackPanel { Margin = new Thickness(4, 0, 8, 0) };
        timing.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4), Children = { Ui.Text("Start", muted: true, size: 12).Also(t => { t.Width = 60; t.VerticalAlignment = VerticalAlignment.Center; }), start } });
        timing.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                Ui.Text("Duration", muted: true, size: 12).Also(t => { t.Width = 60; t.VerticalAlignment = VerticalAlignment.Center; }), duration,
                Ui.Text("Delay", muted: true, size: 12).Also(t => { t.Margin = new Thickness(10, 0, 6, 0); t.VerticalAlignment = VerticalAlignment.Center; }), delay,
            },
        });
        Add(timing);
        Group(
            [Small(Ic.ArrowUp, "Move earlier", () => MoveAnimation(-1)), Small(Ic.ArrowDown, "Move later", () => MoveAnimation(1))],
            [Small(Ic.Delete, "Remove animation", () => { AnimationOps.Remove(Doc, Current, SelectedAnimations()); SetTab("Animations"); })]);
        if (sel.Count == 0)
            Add(Ui.Text("Select something on the slide to animate it.", muted: true, size: 12).Also(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(8, 0, 0, 0); }));
    }

    private TextBox NumberBox(double? value, string tooltip, Func<double, bool> ok, Action<double> set)
    {
        var box = new TextBox { Width = 58, Padding = new Thickness(6, 3, 6, 3), Text = value?.ToString("0.##", CultureInfo.CurrentCulture) ?? "", IsEnabled = value != null, ToolTip = tooltip };
        void Commit()
        {
            if (value is not double old || !double.TryParse(box.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var v) || !ok(v)) { box.Text = value?.ToString("0.##", CultureInfo.CurrentCulture) ?? ""; return; }
            if (Math.Abs(v - old) > 0.0001) set(v);
        }
        box.LostKeyboardFocus += (_, _) => Commit();
        box.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { Commit(); e.Handled = true; } };
        return box;
    }

    private static void EffectMenu(ContextMenu menu, Action<AnimEffect> pick)
    {
        foreach (var (title, list) in new[] { ("Entrance", Animations.Entrances), ("Emphasis", Animations.Emphases), ("Exit", Animations.Exits) })
        {
            var head = new MenuItem { Header = title };
            foreach (var e in list)
            {
                var ef = e;
                var mi = new MenuItem { Header = Animations.Name(e) };
                mi.Click += (_, _) => pick(ef);
                head.Items.Add(mi);
            }
            menu.Items.Add(head);
        }
    }

    public void ApplyEffect(AnimEffect effect)
    {
        var sel = Canvas.Selection.ToList();
        if (sel.Count == 0) { Toaster.Show("Select something on the slide first."); return; }
        AnimationOps.Apply(Doc, Current, sel, effect);
        if (CurrentTab == "Animations") SetTab("Animations");
    }

    private void MoveAnimation(int delta)
    {
        var a = SelectedAnimations().FirstOrDefault();
        if (a != null && AnimationOps.Move(Doc, Current, a, delta)) SetTab("Animations");
    }

    public void ToggleAnimationPane()
    {
        _formatPane.AnimationMode = !_formatPane.AnimationMode;
        if (_formatPane.AnimationMode && _formatPane.Visibility != Visibility.Visible)
        {
            _formatPane.Visibility = Visibility.Visible;
            _formatColumn.Width = new GridLength(268);
        }
        Canvas.ShowAnimationTags = _formatPane.AnimationMode || CurrentTab == "Animations";
        _formatPane.Show();
        if (CurrentTab == "Animations") SetTab("Animations");
    }

    /// <summary>The Animation Painter puts its animation on the next thing clicked.</summary>
    private void PaintIfArmed()
    {
        if (_painter == null || Canvas.Selection.Count == 0) return;
        var settings = _painter;
        _painter = null;
        AnimationOps.Paint(Doc, Current, settings, Canvas.Selection.ToList());
        Toaster.Show("Animation copied.");
    }

    // ----- Preview -----

    public bool IsPreviewing => _preview != null;

    /// <summary>Plays the slide's animations (clicks happen by themselves) over the slide in the editor.</summary>
    public void PreviewAnimations()
    {
        StopPreview();
        CommitEdits();
        var player = new SlidePlayer(Current, playMedia: false, showing: false);
        var box = new Viewbox { Child = player.View, Stretch = Stretch.Uniform };
        var frame = new Border { Child = box, Background = Brushes.Black, Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Direction = 270, Opacity = 0.22 } };
        var holder = new Border { Child = frame, Padding = new Thickness(28, 24, 28, 24), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Click to stop the preview" };
        holder.SetResourceReference(Border.BackgroundProperty, "Brush.Workspace");
        holder.MouseLeftButtonUp += (_, _) => StopPreview();
        _preview = holder;
        _workGrid.Children.Add(holder);
        player.Start();
        if (SlidePlayer.Instant) { player.FinishAll(); return; }
        var timer = new DispatcherTimer();
        int index = player.Next;
        void Schedule()
        {
            double wait = (index > 0 && index - 1 < player.Steps.Count ? player.Steps[index - 1].Length : 0) + 0.45;
            timer.Interval = TimeSpan.FromSeconds(wait);
            timer.Start();
        }
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (_preview != holder) return;
            if (!player.Advance()) { Dispatcher.BeginInvoke(StopPreview, DispatcherPriority.Background); return; }
            index = player.Next;
            Schedule();
        };
        Schedule();
    }

    public void StopPreview()
    {
        if (_preview == null) return;
        _workGrid.Children.Remove(_preview);
        _preview = null;
    }

    // ----- Video and sound -----

    public static string VideoFilter => "Videos (*.mp4;*.wmv;*.avi;*.mov;*.m4v)|*.mp4;*.wmv;*.avi;*.mov;*.m4v|All files (*.*)|*.*";
    public static string AudioFilter => "Sounds (*.mp3;*.wav;*.wma;*.m4a;*.aac)|*.mp3;*.wav;*.wma;*.m4a;*.aac|All files (*.*)|*.*";

    public static bool IsVideo(string path) => Path.GetExtension(path).ToLowerInvariant() is ".mp4" or ".wmv" or ".avi" or ".mov" or ".m4v";
    public static bool IsAudio(string path) => Path.GetExtension(path).ToLowerInvariant() is ".mp3" or ".wav" or ".wma" or ".m4a" or ".aac";

    public void InsertVideo()
    {
        var path = FileDialogs.Open("Insert a video", VideoFilter);
        if (path != null) InsertMediaFile(path);
    }

    public void InsertAudio()
    {
        var path = FileDialogs.Open("Insert a sound", AudioFilter);
        if (path != null) InsertMediaFile(path);
    }

    /// <summary>Adds a video or sound file to the slide. Videos are limited to 200 MB, since they're stored in the presentation.</summary>
    public MediaClip? InsertMediaFile(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.Length > 200L * 1024 * 1024) { HawkDialog.Error("That file is too big", "Videos and sounds are saved inside the presentation, so they can be up to 200 MB."); return null; }
            var data = File.ReadAllBytes(path);
            var id = Doc.Pres.AddMedia(data, Path.GetExtension(path));
            bool video = IsVideo(path);
            var p = Doc.Pres;
            var clip = video
                ? new MediaClip { Kind = MediaKind.Video, MediaId = id, FileName = Path.GetFileName(path), Name = Path.GetFileNameWithoutExtension(path), W = 640, H = 360, X = (p.Width - 640) / 2, Y = (p.Height - 360) / 2 }
                : new MediaClip { Kind = MediaKind.Audio, MediaId = id, FileName = Path.GetFileName(path), Name = Path.GetFileNameWithoutExtension(path), W = 72, H = 72, X = p.Width - 120, Y = p.Height - 120 };
            Canvas.Add(clip);
            if (video) CapturePoster(clip, path);
            return clip;
        }
        catch (Exception ex)
        {
            HawkDialog.Error("Couldn't add that file", ex.Message);
            return null;
        }
    }

    /// <summary>Grabs a frame a second in as the video's poster and its real shape and length.</summary>
    private void CapturePoster(MediaClip clip, string path)
    {
        if (SlidePlayer.Instant) return;
        var player = new MediaPlayer { IsMuted = true, ScrubbingEnabled = true };
        var slideId = Current.Id;
        int tries = 0;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        player.MediaOpened += (_, _) =>
        {
            if (player.NaturalDuration.HasTimeSpan) clip.Length = player.NaturalDuration.TimeSpan.TotalSeconds;
            if (player.NaturalVideoWidth > 0 && player.NaturalVideoHeight > 0)
            {
                double ratio = (double)player.NaturalVideoHeight / player.NaturalVideoWidth;
                double cx = clip.X + clip.W / 2, cy = clip.Y + clip.H / 2;
                clip.H = Math.Round(clip.W * ratio);
                clip.X = cx - clip.W / 2;
                clip.Y = cy - clip.H / 2;
            }
            player.Position = TimeSpan.FromSeconds(Math.Min(1, clip.Length / 3));
            player.Pause();
            timer.Start();
        };
        player.MediaFailed += (_, _) => { timer.Stop(); player.Close(); };
        timer.Tick += (_, _) =>
        {
            if (++tries > 10) { timer.Stop(); player.Close(); return; }
            if (player.NaturalVideoWidth == 0) return;
            timer.Stop();
            try
            {
                int w = Math.Min(1280, player.NaturalVideoWidth), h = (int)Math.Round(w * (double)player.NaturalVideoHeight / player.NaturalVideoWidth);
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen()) dc.DrawVideo(player, new Rect(0, 0, w, h));
                var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                bmp.Render(visual);
                bmp.Freeze();
                clip.PosterId = Doc.Pres.AddMedia(SlideImages.Jpeg(bmp, 88), ".jpg");
                Doc.Commit(slideId);
            }
            catch { }
            finally { player.Close(); }
        };
        player.Open(new Uri(path));
    }

    /// <summary>Plays a video or sound in a small window, to check it while editing.</summary>
    public void PlayMediaPreview(MediaClip clip)
    {
        if (clip.MediaId == null || MediaCache.PathFor(Doc.Pres, clip.MediaId) is not string path) return;
        var media = new MediaElement { LoadedBehavior = MediaState.Manual, Source = new Uri(path), Volume = clip.Volume, Stretch = Stretch.Uniform };
        var win = new Window
        {
            Title = clip.DisplayName, Width = clip.Kind == MediaKind.Video ? 720 : 420, Height = clip.Kind == MediaKind.Video ? 460 : 150,
            Owner = Window.GetWindow(this), WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brushes.Black,
        };
        var dock = new DockPanel();
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(8) };
        var playing = true;
        var toggle = new Button { Content = "Pause", Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(4) };
        toggle.Click += (_, _) => { if (playing) media.Pause(); else media.Play(); playing = !playing; toggle.Content = playing ? "Pause" : "Play"; };
        var restart = new Button { Content = "From the start", Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(4) };
        restart.Click += (_, _) => { media.Position = TimeSpan.FromSeconds(clip.TrimStart); media.Play(); playing = true; toggle.Content = "Pause"; };
        bar.Children.Add(toggle);
        bar.Children.Add(restart);
        DockPanel.SetDock(bar, Dock.Bottom);
        dock.Children.Add(bar);
        dock.Children.Add(clip.Kind == MediaKind.Video ? media : new Grid { Children = { media, new TextBlock { Text = clip.FileName, Foreground = Brushes.White, FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } } });
        win.Content = dock;
        media.MediaOpened += (_, _) => { if (clip.TrimStart > 0) media.Position = TimeSpan.FromSeconds(clip.TrimStart); };
        win.Closed += (_, _) => { media.Stop(); media.Close(); };
        win.Loaded += (_, _) => media.Play();
        win.Show();
    }
}
