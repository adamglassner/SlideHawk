using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>
/// Animations for every slide at once: what's animated on each slide, how many clicks it takes, and quick ways to
/// build a slide one click at a time, change every effect, or clear a slide. Opening a slide goes to the Slides view
/// with the animation pane.
/// </summary>
public sealed class AnimationsView : UserControl
{
    private readonly DocumentSession _doc;
    private readonly StackPanel _root = new();
    public int RowCount { get; private set; }

    public AnimationsView(DocumentSession doc)
    {
        _doc = doc;
        Content = _root;
        Build();
        Loaded += (_, _) => { _doc.Changed += OnChanged; _doc.Reloaded += Build; };
        Unloaded += (_, _) => { _doc.Changed -= OnChanged; _doc.Reloaded -= Build; };
    }

    private void OnChanged(string? _) => Build();
    private Presentation P => _doc.Pres;

    private void Build()
    {
        _root.Children.Clear();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 20) };
        var play = EditorView.LabeledButton("Play slide show", Ic.Play, "PrimaryButton", "Play from the first slide (F5)", () => MainWindow.Instance?.Present(_doc));
        play.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(play, Dock.Right);
        head.Children.Add(play);
        var titles = new StackPanel();
        titles.Children.Add(new TextBlock { Text = "Animations", Style = Ui.S("PageTitle") });
        int animated = P.Slides.Count(s => s.Animations.Count > 0);
        int total = P.Slides.Sum(s => s.Animations.Count);
        int clicks = P.Slides.Sum(Animations.Clicks);
        titles.Children.Add(new TextBlock { Text = $"{_doc.DisplayName}  ·  {total} animation{(total == 1 ? "" : "s")} on {animated} slide{(animated == 1 ? "" : "s")}  ·  {clicks} click{(clicks == 1 ? "" : "s")} in all", Style = Ui.S("Muted"), FontSize = 14, Margin = new Thickness(0, 4, 0, 0) });
        head.Children.Add(titles);
        _root.Children.Add(head);

        // Whole presentation
        var bulk = new StackPanel();
        bulk.Children.Add(Ui.CardHeader(Ic.Animation, "Every slide"));
        var row = new WrapPanel();
        foreach (var (label, effect) in new[] { ("Build every slide: float in", AnimEffect.FloatIn), ("Build every slide: fade", AnimEffect.Fade), ("Build every slide: wipe", AnimEffect.Wipe) })
        {
            var ef = effect;
            row.Children.Add(Chip(label, () =>
            {
                foreach (var s in P.Slides.Where(s => s.Layout is not (SlideLayout.Title or SlideLayout.Section or SlideLayout.Closing)))
                {
                    s.Animations.Clear();
                    foreach (var e in s.Elements.Where(e => !e.Locked && e.Role is not ("title" or "deco" or "subtitle" or "kicker")).OrderBy(e => e.Y).ThenBy(e => e.X))
                        s.Animations.Add(new SlideAnimation { ElementId = e.Id, Effect = ef, Duration = AnimationOps.DefaultDuration(ef) });
                }
                _doc.Commit();
                Toaster.Show("Every content slide now builds one click at a time.");
            }));
        }
        row.Children.Add(Chip("Remove every animation", () =>
        {
            if (total == 0) return;
            if (!HawkDialog.Confirm("Remove every animation?", $"{total} animation{(total == 1 ? "" : "s")} will be removed from {animated} slide{(animated == 1 ? "" : "s")}. You can undo this.", "Remove", "Cancel", Ic.Delete, danger: true)) return;
            foreach (var s in P.Slides) s.Animations.Clear();
            _doc.Commit();
        }));
        bulk.Children.Add(row);
        bulk.Children.Add(Ui.Wrap("To animate one thing, open its slide, select it and pick an effect on the Animations tab. Videos, sounds, Morph and animations are kept in .slidehawk files; PowerPoint files get the slides without animations for now.", muted: true, size: 12.5).Also(t => t.Margin = new Thickness(0, 6, 0, 0)));
        _root.Children.Add(Ui.Card(bulk).Also(c => c.Margin = new Thickness(0, 0, 0, 18)));

        var list = new StackPanel();
        list.Children.Add(new TextBlock { Text = "Slides", Style = Ui.S("CardTitle"), Margin = new Thickness(0, 0, 0, 10) });
        RowCount = 0;
        foreach (var s in P.Slides) { list.Children.Add(Row(s)); RowCount++; }
        _root.Children.Add(Ui.Card(list));
    }

    private static Button Chip(string label, Action click)
    {
        var b = new Button { Style = Ui.S("GhostButton"), Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(12, 6, 12, 6), Content = label };
        b.Click += (_, _) => click();
        return b;
    }

    private FrameworkElement Row(Slide s)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(132) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var thumb = new Button { Style = Ui.S("CardButton"), ToolTip = "Open in the Slides view with the animation pane", VerticalAlignment = VerticalAlignment.Top };
        thumb.Content = new Border { CornerRadius = new CornerRadius(6), ClipToBounds = true, Width = 120, Opacity = s.Hidden ? 0.45 : 1, Child = SlideRenderer.View(s, 120) };
        thumb.Click += (_, _) => Open(s);
        grid.Children.Add(thumb.At(0));
        var info = new StackPanel { Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(Ui.Text($"{s.Number}. {s.Label}", size: 14, weight: FontWeights.SemiBold).Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis));
        int clicks = Animations.Clicks(s);
        if (s.Animations.Count == 0)
            info.Children.Add(Ui.Text($"No animations  ·  {(s.Transition == TransitionKind.None ? "no transition" : s.Transition + " transition")}", muted: true, size: 12));
        else
        {
            info.Children.Add(Ui.Text($"{s.Animations.Count} animation{(s.Animations.Count == 1 ? "" : "s")}  ·  {clicks} click{(clicks == 1 ? "" : "s")}  ·  {s.Transition} transition", muted: true, size: 12));
            var chips = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            foreach (var a in s.Animations.Take(8))
            {
                var el = s.Elements.FirstOrDefault(e => e.Id == a.ElementId);
                if (el == null) continue;
                var cat = Animations.Category(a.Effect);
                var color = cat switch { AnimCategory.Entrance => Color.FromRgb(46, 150, 80), AnimCategory.Emphasis => Color.FromRgb(214, 150, 20), _ => Color.FromRgb(200, 60, 50) };
                chips.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 6, 4),
                    Background = new SolidColorBrush(Color.FromArgb(38, color.R, color.G, color.B)),
                    Child = new TextBlock { Text = $"{FormatPane.Label(el)}: {Animations.Name(a.Effect)}", FontSize = 11.5, Foreground = new SolidColorBrush(color) },
                });
            }
            if (s.Animations.Count > 8) chips.Children.Add(Ui.Text($"+{s.Animations.Count - 8} more", muted: true, size: 11.5));
            info.Children.Add(chips);
        }
        grid.Children.Add(info.At(1));
        var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        tools.Children.Add(EditorView.SmallButton(Ic.NumberList, "Build this slide one click at a time", () => { AnimationOps.BuildSlide(_doc, s); }));
        tools.Children.Add(EditorView.SmallButton(Ic.Timeline, "Open with the animation pane", () => Open(s)));
        tools.Children.Add(EditorView.SmallButton(Ic.Play, "Play from this slide", () => MainWindow.Instance?.Present(_doc, s)));
        if (s.Animations.Count > 0) tools.Children.Add(EditorView.SmallButton(Ic.Delete, "Remove this slide's animations", () => { s.Animations.Clear(); _doc.Commit(s.Id); }));
        grid.Children.Add(tools.At(2));
        return grid;
    }

    private static void Open(Slide s)
    {
        var m = MainWindow.Instance;
        if (m == null) return;
        m.WithSlideEditor(s, e => { e.SetTab("Animations"); if (!e.AnimationPaneVisible) e.ToggleAnimationPane(); });
    }
}
