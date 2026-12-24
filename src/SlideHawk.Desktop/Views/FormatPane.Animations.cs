using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>The animation pane (every animation on the slide in order) and the video/sound card.</summary>
public sealed partial class FormatPane
{
    /// <summary>Shows the animation pane instead of the formatting cards.</summary>
    public bool AnimationMode
    {
        get => _animMode;
        set { _animMode = value; if (value) _commentMode = false; }
    }
    private bool _animMode;

    /// <summary>Shows the comments pane instead of the formatting cards.</summary>
    public bool CommentMode
    {
        get => _commentMode;
        set { _commentMode = value; if (value) _animMode = false; }
    }
    private bool _commentMode;

    /// <summary>The animation picked in the pane, if any.</summary>
    public SlideAnimation? PickedAnimation { get; private set; }

    public int AnimationRows { get; private set; }

    private void AnimationPane()
    {
        var slide = Canvas.Slide;
        var sp = Card(Ic.Timeline, "Animation pane");
        var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        top.Children.Add(ActionButton("Play all", Ic.Play, _editor.PreviewAnimations).Also(b => b.Margin = new Thickness(0, 0, 6, 0)));
        top.Children.Add(ActionButton("Close", Ic.Dismiss, _editor.ToggleAnimationPane));
        sp.Children.Add(top);
        AnimationRows = 0;
        if (PickedAnimation != null && !slide.Animations.Contains(PickedAnimation)) PickedAnimation = null;
        if (slide.Animations.Count == 0)
        {
            sp.Children.Add(Ui.Wrap("Nothing on this slide is animated. Select something and pick an effect on the Animations tab, or use Build slide to bring things in one click at a time.", muted: true, size: 12.5));
            return;
        }
        var numbers = Animations.ClickNumbers(slide);
        int lastClick = -1;
        foreach (var a in slide.Animations)
        {
            var el = slide.Elements.FirstOrDefault(e => e.Id == a.ElementId);
            if (el == null) continue;
            int click = numbers.GetValueOrDefault(a.Id);
            if (click != lastClick)
            {
                sp.Children.Add(new TextBlock { Text = click == 0 ? "WHEN THE SLIDE ARRIVES" : $"CLICK {click}", Style = Ui.S("SectionLabel"), Margin = new Thickness(2, lastClick < 0 ? 0 : 10, 0, 4) });
                lastClick = click;
            }
            sp.Children.Add(AnimRow(slide, a, el));
            AnimationRows++;
        }
        if (PickedAnimation is SlideAnimation picked && slide.Elements.FirstOrDefault(e => e.Id == picked.ElementId) is SlideElement pe)
        {
            var details = Card(Ic.Clock, Animations.Name(picked.Effect));
            details.Children.Add(Ui.Text(pe.DisplayName, muted: true, size: 12.5).Also(t => t.Margin = new Thickness(0, -6, 0, 8)));
            details.Children.Add(Row("Start", Chips(["Click", "With", "After"], (int)picked.Start, i => AnimationOps.Update(Doc, slide, [picked], x => x.Start = (AnimStart)i))));
            details.Children.Add(Row("Duration", Number(picked.Duration, v => { if (v > 0) AnimationOps.Update(Doc, slide, [picked], x => x.Duration = v); }, "0.##")));
            details.Children.Add(Row("Delay", Number(picked.Delay, v => { if (v >= 0) AnimationOps.Update(Doc, slide, [picked], x => x.Delay = v); }, "0.##")));
            if (Animations.HasDirection(picked.Effect))
                details.Children.Add(Row("From", Chips(["Bottom", "Left", "Right", "Top"], (int)picked.Direction, i => AnimationOps.Update(Doc, slide, [picked], x => x.Direction = (AnimDirection)i))));
            if (Animations.Category(picked.Effect) == AnimCategory.Emphasis)
                details.Children.Add(Row("Repeat", Number(picked.Repeat, v => { if (v >= 1 && v <= 20) AnimationOps.Update(Doc, slide, [picked], x => x.Repeat = (int)Math.Round(v)); }, "0")));
        }
    }

    private FrameworkElement AnimRow(Slide slide, SlideAnimation a, SlideElement el)
    {
        var cat = Animations.Category(a.Effect);
        var color = cat switch { AnimCategory.Entrance => Color.FromRgb(46, 150, 80), AnimCategory.Emphasis => Color.FromRgb(214, 150, 20), _ => Color.FromRgb(200, 60, 50) };
        var glyph = cat switch { AnimCategory.Entrance => Ic.Entrance, AnimCategory.Emphasis => Ic.Emphasis, _ => Ic.Exit };
        var row = new DockPanel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        buttons.Children.Add(Mini(Ic.ArrowUp, "Move earlier", () => AnimationOps.Move(Doc, slide, a, -1)));
        buttons.Children.Add(Mini(Ic.ArrowDown, "Move later", () => AnimationOps.Move(Doc, slide, a, 1)));
        buttons.Children.Add(Mini(Ic.Delete, "Remove", () => AnimationOps.Remove(Doc, slide, [a])));
        DockPanel.SetDock(buttons, Dock.Right);
        row.Children.Add(buttons);
        var icon = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.FromArgb(40, color.R, color.G, color.B)), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        icon.Child = Ui.Icon(glyph, 13).Also(i => { i.Foreground = new SolidColorBrush(color); i.HorizontalAlignment = HorizontalAlignment.Center; i.VerticalAlignment = VerticalAlignment.Center; });
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Ui.Text(Label(el), size: 12.5, weight: FontWeights.SemiBold).Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis));
        string when = a.Start == AnimStart.OnClick ? "" : a.Start == AnimStart.WithPrevious ? " · with previous" : " · after previous";
        text.Children.Add(Ui.Text($"{Animations.Name(a.Effect)} · {a.Duration:0.##} s{(a.Delay > 0 ? $" · wait {a.Delay:0.##} s" : "")}{when}", muted: true, size: 11.5).Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis));
        row.Children.Add(text);
        var b = new Button { Style = Ui.S("CardButton"), HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 0, 4) };
        var inner = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 5, 4, 5), Child = row };
        if (a == PickedAnimation) inner.SetResourceReference(Border.BackgroundProperty, "Brush.AccentSoft");
        b.Content = inner;
        b.Click += (_, _) =>
        {
            PickedAnimation = a;
            Canvas.Select(el);
            Show();
        };
        System.Windows.Automation.AutomationProperties.SetName(b, $"{Label(el)}: {Animations.Name(a.Effect)}");
        return b;
    }

    /// <summary>What to call an element in the pane: the start of its text, or its name.</summary>
    public static string Label(SlideElement el)
    {
        if (!string.IsNullOrWhiteSpace(el.Name) && el.Name is not ("Picture" or "Table" or "Chart")) return el.Name;
        if (el is TextFrame t && t.HasText)
        {
            var line = t.PlainText.Replace('\n', ' ').Trim();
            return line.Length > 32 ? line[..30].TrimEnd() + "…" : line;
        }
        return el.DisplayName;
    }

    private static Button Mini(string glyph, string tip, Action act)
    {
        var b = new Button { Style = Ui.S("BaseButton"), Padding = new Thickness(4), MinWidth = 24, MinHeight = 24, ToolTip = tip, Content = Ui.Icon(glyph, 12), Focusable = false };
        b.Click += (_, e) => { act(); e.Handled = true; };
        System.Windows.Automation.AutomationProperties.SetName(b, tip);
        return b;
    }

    /// <summary>On the format pane for one selected element: its animations, with a shortcut to add one.</summary>
    private void AnimationCard(SlideElement e)
    {
        var slide = Canvas.Slide;
        var mine = AnimationOps.Of(slide, e);
        var sp = Card(Ic.Animation, "Animation");
        if (mine.Count == 0)
        {
            sp.Children.Add(Ui.Wrap("Not animated.", muted: true, size: 12.5));
            var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (var ef in new[] { AnimEffect.Fade, AnimEffect.FlyIn, AnimEffect.Zoom })
            {
                var effect = ef;
                row.Children.Add(new Button { Style = Ui.S("GhostButton"), Content = Animations.Name(ef), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 6) }
                    .Also(b => b.Click += (_, _) => AnimationOps.Add(Doc, slide, [e], effect)));
            }
            sp.Children.Add(row);
            return;
        }
        foreach (var a in mine)
            sp.Children.Add(Ui.Text($"{Animations.Name(a.Effect)} · {Animations.StartName(a.Start).ToLowerInvariant()} · {a.Duration:0.##} s", size: 12.5).Also(t => t.Margin = new Thickness(0, 0, 0, 4)));
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        actions.Children.Add(ActionButton("Animation pane", Ic.Timeline, _editor.ToggleAnimationPane).Also(b => b.Margin = new Thickness(0, 0, 6, 0)));
        actions.Children.Add(ActionButton("Remove", Ic.Delete, () => AnimationOps.RemoveAll(Doc, slide, [e])));
        sp.Children.Add(actions);
    }

    private void MediaCard(MediaClip m)
    {
        var sp = Card(m.Kind == MediaKind.Video ? Ic.Video : Ic.Audio, m.Kind == MediaKind.Video ? "Video" : "Audio");
        sp.Children.Add(Ui.Text(m.FileName, muted: true, size: 12.5).Also(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.Margin = new Thickness(0, -6, 0, 8); }));
        if (m.Length > 0) sp.Children.Add(Ui.Text($"{TimeSpan.FromSeconds(m.Length):m\\:ss} long", muted: true, size: 12).Also(t => t.Margin = new Thickness(0, -4, 0, 8)));
        sp.Children.Add(ActionButton("Play", Ic.Play, () => _editor.PlayMediaPreview(m)));
        sp.Children.Add(Row("Start", Chips(["Automatically", "On click"], m.AutoPlay ? 0 : 1, i => Canvas.Change(x => ((MediaClip)x).AutoPlay = i == 0, x => x == m))).Also(r => r.Margin = new Thickness(0, 10, 0, 4)));
        var loop = new CheckBox { Content = "Loop until stopped", IsChecked = m.Loop, Margin = new Thickness(0, 4, 0, 4) };
        loop.Click += (_, _) => Canvas.Change(x => ((MediaClip)x).Loop = loop.IsChecked == true, x => x == m);
        sp.Children.Add(loop);
        if (m.Kind == MediaKind.Audio)
        {
            var across = new CheckBox { Content = "Play across slides", IsChecked = m.PlayAcrossSlides, Margin = new Thickness(0, 4, 0, 4), ToolTip = "Keep playing when the show moves on, like background music" };
            across.Click += (_, _) => Canvas.Change(x => ((MediaClip)x).PlayAcrossSlides = across.IsChecked == true, x => x == m);
            sp.Children.Add(across);
            var hide = new CheckBox { Content = "Hide the icon during the show", IsChecked = m.HideDuringShow, Margin = new Thickness(0, 4, 0, 4) };
            hide.Click += (_, _) => Canvas.Change(x => ((MediaClip)x).HideDuringShow = hide.IsChecked == true, x => x == m);
            sp.Children.Add(hide);
        }
        var volume = new Slider { Minimum = 0, Maximum = 1, Value = m.Volume, Margin = new Thickness(0, 4, 0, 0) };
        volume.PreviewMouseLeftButtonUp += (_, _) => Canvas.Change(x => ((MediaClip)x).Volume = Math.Round(volume.Value, 2), x => x == m);
        sp.Children.Add(Row("Volume", volume));
        sp.Children.Add(Row("Trim start", Number(m.TrimStart, v => { if (v >= 0) Canvas.Change(x => ((MediaClip)x).TrimStart = v, x => x == m); }, "0.#")));
        sp.Children.Add(Row("Trim end", Number(m.TrimEnd, v => { if (v >= 0) Canvas.Change(x => ((MediaClip)x).TrimEnd = v, x => x == m); }, "0.#")));
        sp.Children.Add(Ui.Wrap("Seconds cut from the start and the end when it plays.", muted: true, size: 11.5));
        if (m.Kind == MediaKind.Video)
        {
            var round = new Slider { Minimum = 0, Maximum = Math.Max(1, Math.Min(m.W, m.H) / 2), Value = m.CornerRadius, Margin = new Thickness(0, 8, 0, 0) };
            round.PreviewMouseLeftButtonUp += (_, _) => Canvas.Change(x => ((MediaClip)x).CornerRadius = Math.Round(round.Value), x => x == m);
            sp.Children.Add(Row("Corners", round));
        }
    }
}
