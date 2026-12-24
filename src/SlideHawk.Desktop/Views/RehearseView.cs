using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>
/// Rehearse &amp; record: practice the talk and keep each slide's time, record narration slide by slide, and see,
/// play or clear the timings and narration on every slide.
/// </summary>
public sealed class RehearseView : UserControl
{
    private readonly DocumentSession _doc;
    private readonly StackPanel _root = new();
    public int RowCount { get; private set; }

    public RehearseView(DocumentSession doc)
    {
        _doc = doc;
        Content = _root;
        Build();
        Loaded += (_, _) => { _doc.Changed += OnChanged; _doc.Reloaded += Build; };
        Unloaded += (_, _) => { _doc.Changed -= OnChanged; _doc.Reloaded -= Build; };
    }

    private void OnChanged(string? _) => Build();
    private Presentation P => _doc.Pres;

    private static string Clock(double s) => TimeSpan.FromSeconds(Math.Round(s)).ToString(s >= 3600 ? @"h\:mm\:ss" : @"m\:ss");

    private void Build()
    {
        _root.Children.Clear();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 20) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(EditorView.LabeledButton("Record", Ic.MicRecord, "GhostButton", "Present while recording your voice and timings", () => MainWindow.Instance?.Present(_doc, null, ShowMode.Record)).Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
        actions.Children.Add(EditorView.LabeledButton("Rehearse", Ic.Timer, "PrimaryButton", "Practice your talk and keep each slide's time", () => MainWindow.Instance?.Present(_doc, null, ShowMode.Rehearse)));
        DockPanel.SetDock(actions, Dock.Right);
        head.Children.Add(actions);
        var titles = new StackPanel();
        titles.Children.Add(new TextBlock { Text = "Rehearse & record", Style = Ui.S("PageTitle") });
        titles.Children.Add(new TextBlock { Text = $"{_doc.DisplayName}  ·  {P.Slides.Count} slides", Style = Ui.S("Muted"), FontSize = 14, Margin = new Thickness(0, 4, 0, 0) });
        head.Children.Add(titles);
        _root.Children.Add(head);

        var timed = P.Slides.Where(s => s.AdvanceAfter != null).ToList();
        var narrated = P.Slides.Where(s => Narration.Of(s) != null).ToList();
        double total = timed.Sum(s => s.AdvanceAfter ?? 0);
        double voice = narrated.Sum(s => Narration.Of(s)!.Length);
        var kpis = new Grid { Margin = new Thickness(0, 0, 0, 18) };
        for (int i = 0; i < 4; i++) { kpis.ColumnDefinitions.Add(new ColumnDefinition()); if (i < 3) kpis.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) }); }
        kpis.Children.Add(Kpi("Timed length", timed.Count == 0 ? "—" : Clock(total), $"{timed.Count} of {P.Slides.Count} slides timed").At(0));
        kpis.Children.Add(Kpi("Narration", narrated.Count == 0 ? "—" : Clock(voice), $"{narrated.Count} slide{(narrated.Count == 1 ? "" : "s")} narrated").At(2));
        kpis.Children.Add(Kpi("Timings in the show", P.UseTimings ? "On" : "Off", P.UseTimings ? "Timed slides move on by themselves" : "You move every slide yourself").At(4));
        bool mic = NarrationRecorder.HasMicrophone;
        kpis.Children.Add(Kpi("Microphone", mic ? "Ready" : "None", mic ? "Windows' default recording device" : "Recording keeps timings only").At(6));
        _root.Children.Add(kpis);

        var opts = new StackPanel();
        opts.Children.Add(Ui.CardHeader(Ic.Settings, "Options"));
        var row = new WrapPanel();
        var use = new CheckBox { Content = "Use timings in the slide show", IsChecked = P.UseTimings, Margin = new Thickness(0, 0, 24, 8), VerticalAlignment = VerticalAlignment.Center };
        use.Click += (_, _) => { P.UseTimings = use.IsChecked == true; _doc.Commit(); };
        row.Children.Add(use);
        row.Children.Add(Chip("Clear all timings", () => { if (timed.Count == 0) return; foreach (var s in P.Slides) s.AdvanceAfter = null; _doc.Commit(); }));
        row.Children.Add(Chip("Clear all narration", () =>
        {
            if (narrated.Count == 0) return;
            if (!HawkDialog.Confirm("Clear all narration?", $"The narration on {narrated.Count} slide{(narrated.Count == 1 ? "" : "s")} will be removed. You can undo this.", "Clear", "Cancel", Ic.Delete, danger: true)) return;
            Narration.Clear(P, P.Slides);
            _doc.Commit();
        }));
        opts.Children.Add(row);
        opts.Children.Add(Ui.Wrap("Rehearse shows a timer while you present; at the end you can keep each slide's time. Record does the same and also records your voice on each slide; the narration plays by itself in the show. Press Esc when you're done.", muted: true, size: 12.5).Also(t => t.Margin = new Thickness(0, 4, 0, 0)));
        _root.Children.Add(Ui.Card(opts).Also(c => c.Margin = new Thickness(0, 0, 0, 18)));

        var list = new StackPanel();
        list.Children.Add(new TextBlock { Text = "Slides", Style = Ui.S("CardTitle"), Margin = new Thickness(0, 0, 0, 10) });
        double max = Math.Max(1, P.Slides.Max(s => Math.Max(s.AdvanceAfter ?? 0, Narration.Of(s)?.Length ?? 0)));
        RowCount = 0;
        foreach (var s in P.Slides) { list.Children.Add(Row(s, max)); RowCount++; }
        _root.Children.Add(Ui.Card(list));
    }

    private static Border Kpi(string label, string value, string detail)
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.Text(label, muted: true, size: 12.5));
        sp.Children.Add(new TextBlock { Text = value, FontSize = 26, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 4, 0, 2) }.Also(t => { t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text"); t.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont"); }));
        sp.Children.Add(Ui.Text(detail, muted: true, size: 12).Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis));
        return Ui.Card(sp);
    }

    private static Button Chip(string label, Action click)
    {
        var b = new Button { Style = Ui.S("GhostButton"), Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(12, 6, 12, 6), Content = label };
        b.Click += (_, _) => click();
        return b;
    }

    private FrameworkElement Row(Slide s, double max)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var thumb = new Button { Style = Ui.S("CardButton"), ToolTip = "Play from this slide" };
        thumb.Content = new Border { CornerRadius = new CornerRadius(5), ClipToBounds = true, Width = 100, Opacity = s.Hidden ? 0.45 : 1, Child = SlideRenderer.View(s, 100) };
        thumb.Click += (_, _) => MainWindow.Instance?.Present(_doc, s);
        grid.Children.Add(thumb.At(0));
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 12, 0) };
        info.Children.Add(Ui.Text($"{s.Number}. {s.Label}", size: 13.5, weight: FontWeights.SemiBold).Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis));
        var narration = Narration.Of(s);
        info.Children.Add(Ui.Text($"{(s.AdvanceAfter is double a ? "moves on after " + Clock(a) : "no timing")}{(narration != null ? " · narration " + Clock(narration.Length) : "")}", muted: true, size: 12));
        grid.Children.Add(info.At(1));
        var bars = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (s.AdvanceAfter is double t)
            bars.Children.Add(new Border { Height = 10, CornerRadius = new CornerRadius(5), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(6, 380 * t / max), ToolTip = $"Timing: {Clock(t)}" }.Also(b => b.SetResourceReference(Border.BackgroundProperty, "Brush.Accent")));
        if (narration != null)
            bars.Children.Add(new Border { Height = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(6, 380 * narration.Length / max), Background = new SolidColorBrush(Color.FromRgb(46, 150, 80)), ToolTip = $"Narration: {Clock(narration.Length)}" });
        grid.Children.Add(bars.At(2));
        var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        tools.Children.Add(EditorView.SmallButton(Ic.MicRecord, "Record from this slide", () => MainWindow.Instance?.Present(_doc, s, ShowMode.Record)));
        if (narration != null)
        {
            tools.Children.Add(EditorView.SmallButton(Ic.Play, "Listen to the narration", () => MainWindow.Instance?.WithSlideEditor(s, e => e.PlayMediaPreview(narration))));
            tools.Children.Add(EditorView.SmallButton(Ic.Mute, "Remove the narration", () => { Narration.Clear(P, [s]); _doc.Commit(s.Id); }));
        }
        if (s.AdvanceAfter != null) tools.Children.Add(EditorView.SmallButton(Ic.Delete, "Clear the timing", () => { s.AdvanceAfter = null; _doc.Commit(s.Id); }));
        grid.Children.Add(tools.At(3));
        return grid;
    }
}
