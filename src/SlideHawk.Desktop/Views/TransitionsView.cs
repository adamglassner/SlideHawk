using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>
/// Transitions for every slide at once: one row per slide with its transition, speed and timing. Tick slides to change
/// several together, apply one style to the whole presentation, set up a self-running show, or preview a slide.
/// </summary>
public sealed class TransitionsView : UserControl
{
    private readonly DocumentSession _doc;
    private readonly StackPanel _root = new();
    private readonly HashSet<string> _checked = [];
    public int RowCount { get; private set; }

    public TransitionsView(DocumentSession doc)
    {
        _doc = doc;
        Content = _root;
        Build();
        Loaded += (_, _) => { _doc.Changed += OnChanged; _doc.Reloaded += Build; };
        Unloaded += (_, _) => { _doc.Changed -= OnChanged; _doc.Reloaded -= Build; };
    }

    private void OnChanged(string? _) => Build();

    private Presentation P => _doc.Pres;
    private List<Slide> Targets => _checked.Count > 0 ? P.Slides.Where(s => _checked.Contains(s.Id)).ToList() : P.Slides.ToList();

    private void Build()
    {
        _root.Children.Clear();
        _checked.RemoveWhere(id => P.Slides.All(s => s.Id != id));
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 20) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(EditorView.LabeledButton("Play slide show", Ic.Play, "PrimaryButton", "Play from the first slide (F5)", () => MainWindow.Instance?.Present(_doc)));
        DockPanel.SetDock(actions, Dock.Right);
        head.Children.Add(actions);
        var titles = new StackPanel();
        titles.Children.Add(new TextBlock { Text = "Transitions", Style = Ui.S("PageTitle") });
        int with = P.Slides.Count(s => s.Transition != TransitionKind.None);
        int timed = P.Slides.Count(s => s.AdvanceAfter != null);
        titles.Children.Add(new TextBlock { Text = $"{_doc.DisplayName}  ·  {with} of {P.Slides.Count} slides with a transition  ·  {timed} timed  ·  {P.Duration}", Style = Ui.S("Muted"), FontSize = 14, Margin = new Thickness(0, 4, 0, 0) });
        head.Children.Add(titles);
        _root.Children.Add(head);

        // Apply to many
        var bulk = new StackPanel();
        bulk.Children.Add(Ui.CardHeader(Ic.Transition, _checked.Count > 0 ? $"Change {_checked.Count} ticked slide{(_checked.Count == 1 ? "" : "s")}" : "Change every slide"));
        var kinds = Enum.GetValues<TransitionKind>().ToList();
        var chips = new WrapPanel();
        foreach (var k in kinds)
        {
            var kind = k;
            var b = new Button { Style = Ui.S("GhostButton"), Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(12, 6, 12, 6), Content = k.ToString(), ToolTip = k == TransitionKind.Morph ? "Morph: things on both slides glide into place. Duplicate a slide, then move, resize or recolor things on the copy." : $"{k} transition" };
            b.Click += (_, _) => SlideOps.SetTransition(_doc, Targets, kind);
            System.Windows.Automation.AutomationProperties.SetName(b, $"All {k}");
            chips.Children.Add(b);
        }
        bulk.Children.Add(chips);
        var speeds = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        speeds.Children.Add(Ui.Text("Speed", muted: true, size: 12.5).Also(t => { t.Width = 70; t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 0, 8); }));
        foreach (var (label, sec) in new[] { ("Fast 0.3s", 0.3), ("Medium 0.6s", 0.6), ("Slow 1.2s", 1.2) })
        {
            double s = sec;
            var b = new Button { Style = Ui.S("GhostButton"), Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(12, 6, 12, 6), Content = label };
            b.Click += (_, _) => SlideOps.SetTransition(_doc, Targets, duration: s);
            speeds.Children.Add(b);
        }
        bulk.Children.Add(speeds);
        var auto = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        auto.Children.Add(Ui.Text("Timing", muted: true, size: 12.5).Also(t => { t.Width = 70; t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 0, 8); }));
        var secs = new TextBox { Width = 64, Padding = new Thickness(6, 4, 6, 4), Text = "5", Margin = new Thickness(0, 0, 6, 8), VerticalContentAlignment = VerticalAlignment.Center };
        var setAuto = new Button { Style = Ui.S("GhostButton"), Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(12, 6, 12, 6), Content = "Move on after these seconds" };
        setAuto.Click += (_, _) => { if (double.TryParse(secs.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var s) && s >= 0) SlideOps.SetTransition(_doc, Targets, after: s); };
        var clearAuto = new Button { Style = Ui.S("GhostButton"), Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(12, 6, 12, 6), Content = "Clear timings" };
        clearAuto.Click += (_, _) => SlideOps.SetTransition(_doc, Targets, clearAfter: true, onClick: true);
        auto.Children.Add(secs);
        auto.Children.Add(setAuto);
        auto.Children.Add(clearAuto);
        bulk.Children.Add(auto);
        var loop = new CheckBox { Content = "Loop the show until Esc (good for kiosks and lobby screens)", IsChecked = P.Loop, Margin = new Thickness(0, 6, 0, 0) };
        loop.Click += (_, _) => { P.Loop = loop.IsChecked == true; _doc.Commit(); };
        bulk.Children.Add(loop);
        _root.Children.Add(Ui.Card(bulk).Also(c => c.Margin = new Thickness(0, 0, 0, 18)));

        // One row per slide
        var list = new StackPanel();
        var listHead = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var selAll = new Button { Style = Ui.S("LinkButton"), Content = _checked.Count > 0 ? "Clear ticks" : "Tick all" };
        selAll.Click += (_, _) => { if (_checked.Count > 0) _checked.Clear(); else foreach (var s in P.Slides) _checked.Add(s.Id); Build(); };
        DockPanel.SetDock(selAll, Dock.Right);
        listHead.Children.Add(selAll);
        listHead.Children.Add(new TextBlock { Text = "Slides", Style = Ui.S("CardTitle") });
        list.Children.Add(listHead);
        RowCount = 0;
        string? section = null;
        foreach (var slide in P.Slides)
        {
            if (P.HasSections && slide.Section != section)
            {
                section = slide.Section;
                list.Children.Add(new TextBlock { Text = (section ?? "Default section").ToUpperInvariant(), Style = Ui.S("SectionLabel"), Margin = new Thickness(4, 12, 0, 6) });
            }
            list.Children.Add(Row(slide));
            RowCount++;
        }
        _root.Children.Add(Ui.Card(list));
    }

    private FrameworkElement Row(Slide slide)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(132) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int i = 0; i < 3; i++) row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var check = new CheckBox { IsChecked = _checked.Contains(slide.Id), VerticalAlignment = VerticalAlignment.Center };
        check.Click += (_, _) => { if (check.IsChecked == true) _checked.Add(slide.Id); else _checked.Remove(slide.Id); Build(); };
        System.Windows.Automation.AutomationProperties.SetName(check, $"Tick slide {slide.Number}");
        row.Children.Add(check.At(0));
        var thumb = new Button { Style = Ui.S("CardButton"), ToolTip = "Open this slide in the Slides view" };
        thumb.Content = new Border { CornerRadius = new CornerRadius(6), ClipToBounds = true, Width = 120, Opacity = slide.Hidden ? 0.45 : 1, Child = SlideRenderer.View(slide, 120) };
        thumb.Click += (_, _) => MainWindow.Instance?.OpenSlide(slide, "slides");
        row.Children.Add(thumb.At(1));
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) };
        info.Children.Add(Ui.Text($"{slide.Number}. {slide.Label}", size: 14, weight: FontWeights.SemiBold).Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis));
        string timing = slide.AdvanceAfter is double a ? $"moves on after {a:0.#} s" + (slide.AdvanceOnClick ? " or on click" : "") : slide.AdvanceOnClick ? "on click" : "never moves on by itself";
        info.Children.Add(Ui.Text($"{slide.LayoutName}  ·  {timing}{(slide.Hidden ? "  ·  hidden" : "")}", muted: true, size: 12));
        row.Children.Add(info.At(2));
        var kinds = Enum.GetValues<TransitionKind>().ToList();
        var kind = new ComboBox { Width = 110, ItemsSource = kinds, SelectedItem = slide.Transition, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), ToolTip = "Transition" };
        kind.SelectionChanged += (_, _) => { if (kind.SelectedItem is TransitionKind k && k != slide.Transition) SlideOps.SetTransition(_doc, [slide], k); };
        System.Windows.Automation.AutomationProperties.SetName(kind, $"Transition for slide {slide.Number}");
        row.Children.Add(kind.At(3));
        var dur = new TextBox { Width = 64, Padding = new Thickness(6, 4, 6, 4), Text = slide.TransitionDuration.ToString("0.##", CultureInfo.CurrentCulture), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Duration in seconds", IsEnabled = slide.Transition != TransitionKind.None };
        dur.LostKeyboardFocus += (_, _) =>
        {
            if (double.TryParse(dur.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var d) && d > 0 && d <= 10 && Math.Abs(d - slide.TransitionDuration) > 0.001)
                SlideOps.SetTransition(_doc, [slide], duration: d);
        };
        row.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { dur, Ui.Text("s", muted: true, size: 12).Also(t => { t.Margin = new Thickness(4, 0, 10, 0); t.VerticalAlignment = VerticalAlignment.Center; }) } }.At(4));
        var preview = EditorView.SmallButton(Ic.Play, "Preview from the slide before", () => MainWindow.Instance?.Present(_doc, slide.Previous ?? slide));
        row.Children.Add(preview.At(5));
        return row;
    }
}
