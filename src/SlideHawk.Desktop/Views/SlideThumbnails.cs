using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>
/// The slide list on the left of the Slides view: thumbnails grouped by section. Click to show a slide (Ctrl/Shift
/// to pick several), drag to reorder, right-click for slide commands. Arrow keys move through the slides.
/// </summary>
public sealed class SlideThumbnails : ScrollViewer
{
    private readonly DocumentSession _doc;
    private readonly StackPanel _list = new();
    private readonly Canvas _overlay = new() { IsHitTestVisible = false };
    private readonly Border _dropLine = new() { Height = 3, CornerRadius = new CornerRadius(1.5), Visibility = Visibility.Collapsed };
    private readonly Dictionary<string, Border> _frames = [];
    private readonly Dictionary<string, FrameworkElement> _rows = [];
    private const double ThumbWidth = 158;

    public string CurrentId { get; private set; } = "";
    public HashSet<string> SelectedIds { get; } = [];
    public event Action<Slide>? CurrentChanged;
    public event Action<ContextMenu>? MenuOpening;
    public int Count => _frames.Count;

    public IReadOnlyList<Slide> SelectedSlides => _doc.Pres.Slides.Where(s => SelectedIds.Contains(s.Id)).ToList();
    public Slide? Current => _doc.Pres.Slides.FirstOrDefault(s => s.Id == CurrentId);

    public SlideThumbnails(DocumentSession doc)
    {
        _doc = doc;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Padding = new Thickness(0, 0, 8, 0);
        Focusable = true;
        FocusVisualStyle = null;
        AllowDrop = true;
        _dropLine.SetResourceReference(Border.BackgroundProperty, "Brush.Accent");
        _overlay.Children.Add(_dropLine);
        var host = new Grid();
        host.Children.Add(_list);
        host.Children.Add(_overlay);
        Content = host;
        DragOver += OnDragOver;
        DragLeave += (_, _) => _dropLine.Visibility = Visibility.Collapsed;
        Drop += OnDrop;
    }

    public void Rebuild()
    {
        _list.Children.Clear();
        _frames.Clear();
        _rows.Clear();
        var p = _doc.Pres.Renumber();
        SelectedIds.RemoveWhere(id => p.Slides.All(s => s.Id != id));
        if (p.Slides.All(s => s.Id != CurrentId)) CurrentId = p.Slides.FirstOrDefault()?.Id ?? "";
        foreach (var section in p.Sections)
        {
            if (p.HasSections)
            {
                var head = new DockPanel { Margin = new Thickness(4, _list.Children.Count == 0 ? 0 : 8, 0, 8), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "Click to select this section's slides" };
                head.Children.Add(Ui.Icon(Ic.Section, 11, "Brush.Accent").Also(i => { i.Margin = new Thickness(0, 0, 6, 0); DockPanel.SetDock(i, Dock.Left); }));
                head.Children.Add(Ui.Text($"{section.Count()}", muted: true, size: 11).Also(t => DockPanel.SetDock(t, Dock.Right)));
                head.Children.Add(Ui.Text(section.Key, muted: true, size: 11.5, weight: FontWeights.SemiBold));
                var slides = section.ToList();
                head.MouseLeftButtonUp += (_, _) => { SelectedIds.Clear(); foreach (var s in slides) SelectedIds.Add(s.Id); SetCurrent(slides[0], keepSelection: true); };
                _list.Children.Add(head);
            }
            foreach (var slide in section) _list.Children.Add(Row(slide));
        }
        if (SelectedIds.Count == 0 && CurrentId != "") SelectedIds.Add(CurrentId);
        Paint();
    }

    private FrameworkElement Row(Slide slide)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10), Cursor = Cursors.Hand, Background = Brushes.Transparent, Tag = slide.Id };
        var left = new StackPanel { Width = 24, Margin = new Thickness(0, 2, 4, 0) };
        left.Children.Add(Ui.Text($"{slide.Number}", muted: true, size: 12).Also(t => { t.HorizontalAlignment = HorizontalAlignment.Right; if (slide.Hidden) t.TextDecorations = TextDecorations.Strikethrough; }));
        if (slide.Transition != TransitionKind.None)
            left.Children.Add(Ui.Icon(Ic.Transition, 11, "Brush.TextMuted").Also(i => { i.HorizontalAlignment = HorizontalAlignment.Right; i.Margin = new Thickness(0, 5, 0, 0); i.ToolTip = $"{slide.Transition} transition"; }));
        if (slide.Hidden)
            left.Children.Add(Ui.Icon(Ic.Hide, 11, "Brush.TextMuted").Also(i => { i.HorizontalAlignment = HorizontalAlignment.Right; i.Margin = new Thickness(0, 5, 0, 0); i.ToolTip = "Hidden in the slide show"; }));
        DockPanel.SetDock(left, Dock.Left);
        row.Children.Add(left);
        var frame = new Border { BorderThickness = new Thickness(2.5), CornerRadius = new CornerRadius(7), Padding = new Thickness(1.5), Child = Thumb(slide), Opacity = slide.Hidden ? 0.55 : 1 };
        row.Children.Add(frame);
        row.ToolTip = $"{slide.Number}. {slide.Label}";
        System.Windows.Automation.AutomationProperties.SetName(row, $"Slide {slide.Number}: {slide.Label}");
        Point? down = null;
        row.PreviewMouseLeftButtonDown += (_, e) => { down = e.GetPosition(this); };
        row.MouseLeftButtonUp += (_, e) =>
        {
            down = null;
            Click(slide);
            Focus();
        };
        row.MouseMove += (_, e) =>
        {
            if (down is not Point d || e.LeftButton != MouseButtonState.Pressed) return;
            if ((e.GetPosition(this) - d).Length < 6) return;
            down = null;
            if (!SelectedIds.Contains(slide.Id)) { SelectedIds.Clear(); SelectedIds.Add(slide.Id); Paint(); }
            DragDrop.DoDragDrop(row, new DataObject("SlideHawk.SlideIds", string.Join(",", SelectedIds)), DragDropEffects.Move);
            _dropLine.Visibility = Visibility.Collapsed;
        };
        row.MouseRightButtonUp += (_, e) =>
        {
            if (!SelectedIds.Contains(slide.Id)) SetCurrent(slide);
            var menu = new ContextMenu { PlacementTarget = row };
            MenuOpening?.Invoke(menu);
            if (menu.Items.Count > 0) menu.IsOpen = true;
            e.Handled = true;
        };
        _frames[slide.Id] = frame;
        _rows[slide.Id] = row;
        return row;
    }

    private static FrameworkElement Thumb(Slide slide) => SlideRenderer.View(slide, ThumbWidth);

    /// <summary>Redraws one slide's thumbnail (after it was edited).</summary>
    public void RefreshSlide(Slide slide)
    {
        if (_frames.TryGetValue(slide.Id, out var frame)) frame.Child = Thumb(slide);
        else Rebuild();
    }

    private void Click(Slide slide)
    {
        var mods = Keyboard.Modifiers;
        if (mods.HasFlag(ModifierKeys.Control))
        {
            if (!SelectedIds.Remove(slide.Id)) SelectedIds.Add(slide.Id);
            if (SelectedIds.Count == 0) SelectedIds.Add(slide.Id);
            SetCurrent(slide, keepSelection: true);
        }
        else if (mods.HasFlag(ModifierKeys.Shift) && Current is Slide from)
        {
            var slides = _doc.Pres.Slides;
            int a = slides.IndexOf(from), b = slides.IndexOf(slide);
            SelectedIds.Clear();
            for (int i = Math.Min(a, b); i <= Math.Max(a, b); i++) SelectedIds.Add(slides[i].Id);
            SetCurrent(slide, keepSelection: true);
        }
        else SetCurrent(slide);
    }

    public void SetCurrent(Slide slide, bool keepSelection = false, bool raise = true)
    {
        CurrentId = slide.Id;
        if (!keepSelection) { SelectedIds.Clear(); SelectedIds.Add(slide.Id); }
        Paint();
        if (_rows.TryGetValue(slide.Id, out var row) && row.IsLoaded) row.BringIntoView();
        if (raise) CurrentChanged?.Invoke(slide);
    }

    public void SelectAll()
    {
        SelectedIds.Clear();
        foreach (var s in _doc.Pres.Slides) SelectedIds.Add(s.Id);
        Paint();
    }

    private void Paint()
    {
        foreach (var (id, frame) in _frames)
            frame.SetResourceReference(Border.BorderBrushProperty, id == CurrentId ? "Brush.ThumbSelected" : SelectedIds.Contains(id) ? "Brush.Highlight" : "Brush.ThumbBorder");
    }

    // ----- Drag and drop -----

    private int DropIndex(Point p)
    {
        var slides = _doc.Pres.Slides;
        for (int i = 0; i < slides.Count; i++)
        {
            if (!_rows.TryGetValue(slides[i].Id, out var row)) continue;
            var top = row.TranslatePoint(new Point(0, 0), _list).Y;
            if (p.Y < top + row.ActualHeight / 2) return i;
        }
        return slides.Count;
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent("SlideHawk.SlideIds")) { e.Effects = DragDropEffects.None; e.Handled = true; return; }
        e.Effects = DragDropEffects.Move;
        var p = e.GetPosition(_list);
        int index = DropIndex(p);
        var slides = _doc.Pres.Slides;
        double y;
        if (index < slides.Count && _rows.TryGetValue(slides[index].Id, out var row)) y = row.TranslatePoint(new Point(0, 0), _list).Y - 6;
        else if (slides.Count > 0 && _rows.TryGetValue(slides[^1].Id, out var last)) y = last.TranslatePoint(new Point(0, 0), _list).Y + last.ActualHeight - 4;
        else y = 0;
        Canvas.SetLeft(_dropLine, 28);
        Canvas.SetTop(_dropLine, y);
        _dropLine.Width = ThumbWidth + 8;
        _dropLine.Visibility = Visibility.Visible;
        // Scroll while dragging near the edges
        var here = e.GetPosition(this);
        if (here.Y < 30) ScrollToVerticalOffset(VerticalOffset - 12);
        else if (here.Y > ActualHeight - 30) ScrollToVerticalOffset(VerticalOffset + 12);
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        _dropLine.Visibility = Visibility.Collapsed;
        if (e.Data.GetData("SlideHawk.SlideIds") is not string ids) return;
        var set = ids.Split(',').ToHashSet();
        var moving = _doc.Pres.Slides.Where(s => set.Contains(s.Id)).ToList();
        int index = DropIndex(e.GetPosition(_list));
        SlideOps.Move(_doc, moving, index);
        e.Handled = true;
    }

    // ----- Keyboard -----

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        var slides = _doc.Pres.Slides;
        var cur = Current;
        if (cur == null) return;
        int i = slides.IndexOf(cur);
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        switch (e.Key)
        {
            case Key.Up or Key.Left or Key.PageUp when !ctrl: if (i > 0) SetCurrent(slides[i - 1]); e.Handled = true; break;
            case Key.Down or Key.Right or Key.PageDown when !ctrl: if (i < slides.Count - 1) SetCurrent(slides[i + 1]); e.Handled = true; break;
            case Key.Up when ctrl: SlideOps.Move(_doc, SelectedSlides, Math.Max(0, SelectedSlides.Min(s => s.Index) - 1)); e.Handled = true; break;
            case Key.Down when ctrl: SlideOps.Move(_doc, SelectedSlides, Math.Min(slides.Count, SelectedSlides.Max(s => s.Index) + 2)); e.Handled = true; break;
            case Key.Home: SetCurrent(slides[0]); e.Handled = true; break;
            case Key.End: SetCurrent(slides[^1]); e.Handled = true; break;
            case Key.Delete or Key.Back:
                var next = SlideOps.Delete(_doc, SelectedSlides);
                CurrentId = next.Id;
                SelectedIds.Clear();
                SelectedIds.Add(next.Id);
                CurrentChanged?.Invoke(next);
                e.Handled = true;
                break;
            case Key.Enter: var added = SlideOps.NewSlide(_doc, cur); CurrentId = added.Id; SelectedIds.Clear(); SelectedIds.Add(added.Id); CurrentChanged?.Invoke(added); e.Handled = true; break;
            case Key.A when ctrl: SelectAll(); e.Handled = true; break;
        }
    }
}
