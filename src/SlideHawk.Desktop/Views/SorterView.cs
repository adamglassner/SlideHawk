using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>Pages that handle Ctrl+C, Ctrl+X and Ctrl+V themselves.</summary>
public interface IClipboardPage
{
    void Copy();
    void Cut();
    void Paste();
}

/// <summary>
/// Slide Sorter: every slide at once, grouped by section. Click to select (Ctrl/Shift for more), drag to reorder,
/// double-click or Enter to open a slide, right-click for slide commands. Sections can be added, renamed, moved and
/// removed here.
/// </summary>
public sealed class SorterView : UserControl, IClipboardPage
{
    public DocumentSession Doc { get; }
    public Slide Selected => Doc.Pres.Slides.FirstOrDefault(s => s.Id == _currentId) ?? Doc.Pres.Slides[0];
    public IReadOnlyList<Slide> SelectedSlides => Doc.Pres.Slides.Where(s => _selected.Contains(s.Id)).ToList();
    public int ThumbCount => _frames.Count;
    public double ThumbWidth { get; private set; } = 236;

    private readonly HashSet<string> _selected = [];
    private string _currentId;
    private readonly Dictionary<string, Border> _frames = [];
    private readonly Dictionary<string, FrameworkElement> _items = [];
    private readonly StackPanel _sections = new();
    private readonly TextBlock _subtitle = new() { Style = Ui.S("Muted"), FontSize = 14, Margin = new Thickness(0, 4, 0, 0) };
    private readonly TextBlock _sizeLabel = Ui.Text("", muted: true, size: 12.5);
    private readonly Border _dropMark = new() { Width = 4, CornerRadius = new CornerRadius(2), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    private readonly Canvas _overlay = new() { IsHitTestVisible = false };

    public SorterView(DocumentSession doc, Slide? slide = null)
    {
        Doc = doc;
        _currentId = (slide ?? doc.Pres.Slides[0]).Id;
        _selected.Add(_currentId);
        Focusable = true;
        FocusVisualStyle = null;
        AllowDrop = true;
        _dropMark.SetResourceReference(Border.BackgroundProperty, "Brush.Accent");
        _overlay.Children.Add(_dropMark);

        var root = new StackPanel();
        root.Children.Add(Header());
        var body = new Grid();
        body.Children.Add(_sections);
        body.Children.Add(_overlay);
        root.Children.Add(body);
        Content = root;
        DragOver += OnDragOver;
        DragLeave += (_, _) => _dropMark.Visibility = Visibility.Collapsed;
        Drop += OnDrop;
        Build();
        Loaded += (_, _) => { Doc.Changed += OnChanged; Doc.Reloaded += OnReloaded; Focus(); };
        Unloaded += (_, _) => { Doc.Changed -= OnChanged; Doc.Reloaded -= OnReloaded; };
    }

    private void OnChanged(string? id) => Build();
    private void OnReloaded() => Build();

    private FrameworkElement Header()
    {
        var dock = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(EditorView.SmallButton(Ic.ZoomOut, "Smaller thumbnails", () => Zoom(-1)));
        actions.Children.Add(_sizeLabel.Also(t => { t.Margin = new Thickness(6, 0, 6, 0); t.Width = 38; t.TextAlignment = TextAlignment.Center; }));
        actions.Children.Add(EditorView.SmallButton(Ic.ZoomIn, "Larger thumbnails", () => Zoom(1)).Also(b => b.Margin = new Thickness(0, 0, 12, 0)));
        actions.Children.Add(EditorView.SmallButton(Ic.SlideAdd, "New slide after the selection", () => { var s = SlideOps.NewSlide(Doc, Selected); Select(s); }));
        actions.Children.Add(EditorView.SmallButton(Ic.Copy, "Duplicate", () => { var c = SlideOps.Duplicate(Doc, SelectedSlides); if (c.Count > 0) SelectMany(c); }));
        actions.Children.Add(EditorView.SmallButton(Ic.Hide, "Hide or show in the slide show", () => SlideOps.SetHidden(Doc, SelectedSlides)));
        actions.Children.Add(EditorView.SmallButton(Ic.Delete, "Delete", DeleteSelected).Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
        actions.Children.Add(EditorView.LabeledButton("Add section", Ic.Section, "GhostButton", "Start a section at the selected slide", AddSection).Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
        actions.Children.Add(EditorView.LabeledButton("Present", Ic.Play, "PrimaryButton", "Play from the selected slide", () => MainWindow.Instance?.Present(Doc, Selected)));
        DockPanel.SetDock(actions, Dock.Right);
        dock.Children.Add(actions);
        var titles = new StackPanel();
        titles.Children.Add(new TextBlock { Text = "Slide Sorter", Style = Ui.S("PageTitle") });
        titles.Children.Add(_subtitle);
        dock.Children.Add(titles);
        return dock;
    }

    private void Build()
    {
        var p = Doc.Pres.Renumber();
        _selected.RemoveWhere(id => p.Slides.All(s => s.Id != id));
        if (p.Slides.All(s => s.Id != _currentId)) _currentId = p.Slides[0].Id;
        if (_selected.Count == 0) _selected.Add(_currentId);
        _frames.Clear();
        _items.Clear();
        _sections.Children.Clear();
        _sizeLabel.Text = $"{ThumbWidth / 236 * 100:0}%";
        int sectionCount = p.HasSections ? p.Sections.Count() : 0;
        _subtitle.Text = $"{Doc.DisplayName}  ·  {p.Slides.Count} slides{(sectionCount > 0 ? $" in {sectionCount} sections" : "")}{(p.Slides.Any(s => s.Hidden) ? $"  ·  {p.Slides.Count(s => s.Hidden)} hidden" : "")}  ·  {p.Duration}";
        foreach (var section in p.Sections)
        {
            if (p.HasSections) _sections.Children.Add(SectionHeader(section.Key, section.Count()));
            var wrap = new WrapPanel { Margin = new Thickness(0, 0, -18, 16) };
            foreach (var slide in section) wrap.Children.Add(Thumb(slide));
            _sections.Children.Add(wrap);
        }
        Paint();
    }

    private FrameworkElement SectionHeader(string name, int count)
    {
        var head = new DockPanel { Margin = new Thickness(0, 6, 0, 12) };
        var tools = new StackPanel { Orientation = Orientation.Horizontal };
        tools.Children.Add(EditorView.SmallButton(Ic.Rename, "Rename section", () =>
        {
            var n = HawkDialog.Input("Rename section", null, name, "Rename", glyph: Ic.Section);
            if (!string.IsNullOrWhiteSpace(n)) SlideOps.RenameSection(Doc, name, n.Trim());
        }));
        tools.Children.Add(EditorView.SmallButton(Ic.ArrowLeft, "Move section up", () => SlideOps.MoveSection(Doc, name, -1)));
        tools.Children.Add(EditorView.SmallButton(Ic.ArrowRight, "Move section down", () => SlideOps.MoveSection(Doc, name, 1)));
        tools.Children.Add(EditorView.SmallButton(Ic.Dismiss, "Remove section (keeps its slides)", () => SlideOps.RemoveSection(Doc, name)));
        DockPanel.SetDock(tools, Dock.Right);
        head.Children.Add(tools);
        head.Children.Add(Ui.Icon(Ic.Section, 15, "Brush.Accent").Also(i => { i.Margin = new Thickness(0, 0, 9, 0); DockPanel.SetDock(i, Dock.Left); }));
        head.Children.Add(Ui.Text(name, size: 15, weight: FontWeights.SemiBold));
        head.Children.Add(Ui.Text($"   {count} slide{(count == 1 ? "" : "s")}", muted: true, size: 12.5));
        return head;
    }

    private FrameworkElement Thumb(Slide slide)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 0, 18, 18), Width = ThumbWidth + 10, Cursor = Cursors.Hand, Background = Brushes.Transparent, Tag = slide.Id };
        var frame = new Border { BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(9), Padding = new Thickness(2), Child = SlideRenderer.View(slide, ThumbWidth), Opacity = slide.Hidden ? 0.5 : 1 };
        sp.Children.Add(frame);
        var foot = new DockPanel { Margin = new Thickness(4, 7, 4, 0) };
        if (slide.Transition != TransitionKind.None)
            foot.Children.Add(Ui.Icon(Ic.Transition, 13, "Brush.TextMuted").Also(i => { i.ToolTip = $"{slide.Transition} transition"; DockPanel.SetDock(i, Dock.Right); }));
        if (slide.Hidden)
            foot.Children.Add(Ui.Icon(Ic.Hide, 13, "Brush.TextMuted").Also(i => { i.ToolTip = "Hidden in the slide show"; i.Margin = new Thickness(0, 0, 6, 0); DockPanel.SetDock(i, Dock.Right); }));
        if (slide.AdvanceAfter is double after)
            foot.Children.Add(Ui.Text($"{after:0.#}s", muted: true, size: 11.5).Also(t => { t.Margin = new Thickness(0, 0, 6, 0); DockPanel.SetDock(t, Dock.Right); }));
        foot.Children.Add(Ui.Text($"{slide.Number}", size: 12.5, weight: FontWeights.SemiBold).Also(t => { t.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(t, Dock.Left); }));
        foot.Children.Add(Ui.Text(slide.Label, muted: true, size: 12.5));
        sp.Children.Add(foot);
        sp.ToolTip = $"{slide.Number}. {slide.Label}  ·  {slide.LayoutName}\nDouble-click to open";
        Point? down = null;
        sp.MouseLeftButtonDown += (_, e) =>
        {
            Focus();
            if (e.ClickCount >= 2) { MainWindow.Instance?.OpenSlide(slide, "slides"); return; }
            down = e.GetPosition(this);
            Click(slide);
        };
        sp.MouseLeftButtonUp += (_, _) => down = null;
        sp.MouseMove += (_, e) =>
        {
            if (down is not Point d || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(this) - d).Length < 6) return;
            down = null;
            DragDrop.DoDragDrop(sp, new DataObject("SlideHawk.SlideIds", string.Join(",", _selected)), DragDropEffects.Move);
            _dropMark.Visibility = Visibility.Collapsed;
        };
        sp.MouseRightButtonUp += (_, e) =>
        {
            if (!_selected.Contains(slide.Id)) Select(slide);
            var menu = new ContextMenu { PlacementTarget = sp };
            FillMenu(menu);
            menu.IsOpen = true;
            e.Handled = true;
        };
        System.Windows.Automation.AutomationProperties.SetName(sp, $"Slide {slide.Number}: {slide.Label}");
        _frames[slide.Id] = frame;
        _items[slide.Id] = sp;
        return sp;
    }

    private void Click(Slide slide)
    {
        var mods = Keyboard.Modifiers;
        if (mods.HasFlag(ModifierKeys.Control))
        {
            if (!_selected.Remove(slide.Id)) _selected.Add(slide.Id);
            if (_selected.Count == 0) _selected.Add(slide.Id);
            _currentId = slide.Id;
        }
        else if (mods.HasFlag(ModifierKeys.Shift))
        {
            var slides = Doc.Pres.Slides;
            int a = Selected.Index, b = slides.IndexOf(slide);
            _selected.Clear();
            for (int i = Math.Min(a, b); i <= Math.Max(a, b); i++) _selected.Add(slides[i].Id);
            _currentId = slide.Id;
        }
        else if (!_selected.Contains(slide.Id) || _selected.Count == 1)
        {
            _selected.Clear();
            _selected.Add(slide.Id);
            _currentId = slide.Id;
        }
        else _currentId = slide.Id;
        Paint();
        MainWindow.Instance?.SetCurrentSlide(slide);
    }

    public void Select(Slide slide)
    {
        if (!Doc.Pres.Slides.Contains(slide)) return;
        _selected.Clear();
        _selected.Add(slide.Id);
        _currentId = slide.Id;
        Paint();
        MainWindow.Instance?.SetCurrentSlide(slide);
        if (_items.TryGetValue(slide.Id, out var item) && item.IsLoaded) item.BringIntoView();
    }

    private void SelectMany(IEnumerable<Slide> slides)
    {
        _selected.Clear();
        foreach (var s in slides) _selected.Add(s.Id);
        _currentId = _selected.FirstOrDefault() ?? _currentId;
        Paint();
    }

    private void Paint()
    {
        foreach (var (id, frame) in _frames)
            frame.SetResourceReference(Border.BorderBrushProperty, id == _currentId ? "Brush.ThumbSelected" : _selected.Contains(id) ? "Brush.Highlight" : "Brush.ThumbBorder");
    }

    /// <summary>Thumbnail size steps: 60% to 160%.</summary>
    public void Zoom(int direction)
    {
        double next = Math.Clamp(ThumbWidth + direction * 47.2, 141.6, 377.6);
        if (Math.Abs(next - ThumbWidth) < 0.1) return;
        ThumbWidth = next;
        Build();
    }

    private void DeleteSelected()
    {
        if (SelectedSlides.Count == 0) return;
        Select(SlideOps.Delete(Doc, SelectedSlides));
    }

    private void AddSection()
    {
        var start = SelectedSlides.OrderBy(s => s.Index).FirstOrDefault() ?? Selected;
        var name = HawkDialog.Input("Add section", "Name the section that starts at the selected slide.", "Untitled section", "Add", glyph: Ic.Section);
        if (!string.IsNullOrWhiteSpace(name)) SlideOps.AddSection(Doc, start, name.Trim());
    }

    private void FillMenu(ContextMenu menu)
    {
        var slides = SelectedSlides;
        string s = slides.Count == 1 ? "slide" : $"{slides.Count} slides";
        void I(string h, Action a, bool enabled = true) { var mi = new MenuItem { Header = h, IsEnabled = enabled }; mi.Click += (_, _) => a(); menu.Items.Add(mi); }
        I("Open in Slides view", () => MainWindow.Instance?.OpenSlide(Selected, "slides"));
        I("New slide", () => Select(SlideOps.NewSlide(Doc, Selected)));
        I($"Duplicate {s}", () => SelectMany(SlideOps.Duplicate(Doc, slides)));
        I($"Delete {s}", DeleteSelected);
        I(slides.All(x => x.Hidden) ? $"Show {s}" : $"Hide {s}", () => SlideOps.SetHidden(Doc, slides));
        menu.Items.Add(new Separator());
        I("Cut", Cut);
        I("Copy", Copy);
        I("Paste", Paste, SlideClipboard.HasSlides);
        menu.Items.Add(new Separator());
        I("Add section…", AddSection);
        I("Change layout…", () => Pickers.PickLayout(this, Doc.Pres, l => SlideOps.ChangeLayout(Doc, slides, l), "Change the layout"));
    }

    public void Copy() { SlideClipboard.CopySlides(SelectedSlides, Doc.Pres); Toaster.Show(SelectedSlides.Count == 1 ? "Slide copied." : $"{SelectedSlides.Count} slides copied."); }

    public void Cut()
    {
        var slides = SelectedSlides;
        SlideClipboard.CopySlides(slides, Doc.Pres);
        Select(SlideOps.Delete(Doc, slides));
    }

    public void Paste()
    {
        var slides = SlideClipboard.PasteSlides(Doc.Pres);
        if (slides.Count == 0) { Toaster.Show("There are no slides to paste."); return; }
        Doc.Pres.Slides.InsertRange(SelectedSlides.Count > 0 ? SelectedSlides.Max(x => x.Index) + 1 : Doc.Pres.Slides.Count, slides);
        Doc.Commit();
        SelectMany(slides);
    }

    // ----- Drag and drop -----

    private int DropIndex(Point p, out Rect mark)
    {
        var slides = Doc.Pres.Slides;
        mark = Rect.Empty;
        int best = slides.Count;
        double bestDist = double.MaxValue;
        for (int i = 0; i < slides.Count; i++)
        {
            if (!_items.TryGetValue(slides[i].Id, out var item)) continue;
            var tl = item.TranslatePoint(new Point(0, 0), _sections);
            var r = new Rect(tl, new Size(item.ActualWidth, item.ActualHeight));
            foreach (var (x, index) in new[] { (r.Left - 9, i), (r.Right + 9, i + 1) })
            {
                double dy = p.Y < r.Top ? r.Top - p.Y : p.Y > r.Bottom ? p.Y - r.Bottom : 0;
                double d = Math.Abs(p.X - x) + dy * 3;
                if (d < bestDist) { bestDist = d; best = index; mark = new Rect(x - 2, r.Top, 4, r.Height - 30); }
            }
        }
        return best;
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent("SlideHawk.SlideIds")) { e.Effects = DragDropEffects.None; e.Handled = true; return; }
        e.Effects = DragDropEffects.Move;
        DropIndex(e.GetPosition(_sections), out var mark);
        if (!mark.IsEmpty)
        {
            Canvas.SetLeft(_dropMark, mark.X);
            Canvas.SetTop(_dropMark, mark.Y);
            _dropMark.Height = Math.Max(20, mark.Height);
            _dropMark.Visibility = Visibility.Visible;
        }
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        _dropMark.Visibility = Visibility.Collapsed;
        if (e.Data.GetData("SlideHawk.SlideIds") is not string ids) return;
        var set = ids.Split(',').ToHashSet();
        var moving = Doc.Pres.Slides.Where(s => set.Contains(s.Id)).ToList();
        SlideOps.Move(Doc, moving, DropIndex(e.GetPosition(_sections), out _));
        e.Handled = true;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (Keyboard.FocusedElement is TextBox) return;
        var slides = Doc.Pres.Slides;
        int i = Selected.Index;
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        switch (e.Key)
        {
            case Key.Right or Key.Down when !ctrl: if (i < slides.Count - 1) Select(slides[i + 1]); e.Handled = true; break;
            case Key.Left or Key.Up when !ctrl: if (i > 0) Select(slides[i - 1]); e.Handled = true; break;
            case Key.Home: Select(slides[0]); e.Handled = true; break;
            case Key.End: Select(slides[^1]); e.Handled = true; break;
            case Key.Enter: MainWindow.Instance?.OpenSlide(Selected, "slides"); e.Handled = true; break;
            case Key.Delete or Key.Back: DeleteSelected(); e.Handled = true; break;
            case Key.A when ctrl: SelectMany(slides); e.Handled = true; break;
        }
    }
}
