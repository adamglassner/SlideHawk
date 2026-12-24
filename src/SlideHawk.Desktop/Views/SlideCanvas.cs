using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>
/// The slide being edited, at its real size (the editor scales it with a Viewbox). Click to select, drag to move,
/// handles to resize and rotate, smart guides to line things up, double-click to edit text, and the draw tools to add
/// shapes and text boxes. Every finished change is committed to the document (one undo step).
/// </summary>
public sealed class SlideCanvas : Grid
{
    public DocumentSession Doc { get; }
    public Slide Slide { get; private set; }
    private Presentation Pres => Doc.Pres;
    private DeckTheme Theme => Pres.Theme;

    private readonly Canvas _layer = new();
    private readonly Canvas _gridLayer = new() { IsHitTestVisible = false };
    private readonly Canvas _adorn = new();
    private readonly List<SlideElement> _sel = [];

    /// <summary>Screen pixels per slide unit (set by the editor), so handles stay the same size on screen.</summary>
    public double ScreenScale { get; set; } = 0.6;

    public IReadOnlyList<SlideElement> Selection => _sel;
    public SlideElement? Single => _sel.Count == 1 ? _sel[0] : null;
    public event Action? SelectionChanged;
    /// <summary>Double-click on a picture, table or chart (the editor opens the right dialog).</summary>
    public event Action<SlideElement>? EditRequested;
    /// <summary>Right-click menu: the editor fills it.</summary>
    public event Action<ContextMenu, SlideElement?>? MenuOpening;

    /// <summary>What a drag on the slide draws: a shape kind name, "text", or null for selecting.</summary>
    public string? DrawTool { get; set; }
    public event Action? DrawToolDone;

    public bool ShowGrid { get => _gridLayer.Visibility == Visibility.Visible; set { _gridLayer.Visibility = value ? Visibility.Visible : Visibility.Collapsed; DrawGrid(); } }
    public bool SnapToGrid { get; set; }
    public bool SmartGuides { get; set; } = true;
    public const double GridSize = 40;

    // Text editing
    private RichTextBox? _editor;
    private TextFrame? _editing;
    private Grid? _editorHost;
    public bool IsEditingText => _editor != null;
    public RichTextBox? TextEditor => _editor;
    public TextFrame? EditingElement => _editing;
    public event Action? TextEditingChanged;

    public SlideCanvas(DocumentSession doc, Slide slide)
    {
        Doc = doc;
        Slide = slide;
        Width = Pres.Width;
        Height = Pres.Height;
        ClipToBounds = false;
        Background = Brushes.Transparent;
        Focusable = true;
        FocusVisualStyle = null;
        _gridLayer.Visibility = Visibility.Collapsed;
        Children.Add(_layer);
        Children.Add(_gridLayer);
        Children.Add(_adorn);
        Rebuild();
    }

    // ===== Drawing =====

    /// <summary>Redraws the whole slide (after a reload, a theme change or a different slide).</summary>
    public void Rebuild(Slide? slide = null)
    {
        EndEdit(commit: false);
        if (slide != null) Slide = slide;
        Width = Pres.Width;
        Height = Pres.Height;
        _layer.Children.Clear();
        _layer.Width = Pres.Width;
        _layer.Height = Pres.Height;
        _layer.Children.Add(SlideRenderer.Background(Slide, Theme, Pres));
        if (Slide.Background?.HideDecor != true) _layer.Children.Add(SlideRenderer.Decor(Theme, Slide, Pres.Width, Pres.Height));
        foreach (var e in Slide.Elements) _layer.Children.Add(SlideRenderer.Element(e, Theme, Pres, editing: true));
        // keep only selected items that still exist
        var ids = _sel.Select(s => s.Id).ToList();
        _sel.Clear();
        foreach (var id in ids) if (Slide.Find(id) is SlideElement e) _sel.Add(e);
        DrawGrid();
        DrawAdorners();
    }

    /// <summary>Redraws one element in place (after its format changed).</summary>
    public void Refresh(SlideElement e)
    {
        var old = _layer.Children.OfType<FrameworkElement>().FirstOrDefault(c => c.Tag as string == e.Id);
        var fresh = SlideRenderer.Element(e, Theme, Pres, editing: true);
        if (old != null)
        {
            int i = _layer.Children.IndexOf(old);
            _layer.Children.RemoveAt(i);
            _layer.Children.Insert(i, fresh);
        }
        else _layer.Children.Add(fresh);
        DrawAdorners();
    }

    private FrameworkElement? VisualOf(SlideElement e) => _layer.Children.OfType<FrameworkElement>().FirstOrDefault(c => c.Tag as string == e.Id);

    private void DrawGrid()
    {
        _gridLayer.Children.Clear();
        if (!ShowGrid) return;
        var brush = new SolidColorBrush(Color.FromArgb(70, 128, 128, 128));
        for (double x = GridSize; x < Pres.Width; x += GridSize)
            _gridLayer.Children.Add(new Line { X1 = x, X2 = x, Y1 = 0, Y2 = Pres.Height, Stroke = brush, StrokeThickness = 1 / ScreenScale });
        for (double y = GridSize; y < Pres.Height; y += GridSize)
            _gridLayer.Children.Add(new Line { X1 = 0, X2 = Pres.Width, Y1 = y, Y2 = y, Stroke = brush, StrokeThickness = 1 / ScreenScale });
    }

    // ===== Selection =====

    public void Select(SlideElement? e, bool add = false)
    {
        if (!add) _sel.Clear();
        if (e != null && !_sel.Contains(e)) _sel.Add(e);
        DrawAdorners();
        SelectionChanged?.Invoke();
    }

    public void SelectMany(IEnumerable<SlideElement> items)
    {
        _sel.Clear();
        _sel.AddRange(items.Distinct());
        DrawAdorners();
        SelectionChanged?.Invoke();
    }

    public void SelectAll() => SelectMany(Slide.Elements);

    public void ClearSelection()
    {
        if (_sel.Count == 0) return;
        _sel.Clear();
        DrawAdorners();
        SelectionChanged?.Invoke();
    }

    private static readonly (string Tag, double Sx, double Sy, Cursor Cursor)[] HandleDefs =
    [
        ("nw", -1, -1, Cursors.SizeNWSE), ("n", 0, -1, Cursors.SizeNS), ("ne", 1, -1, Cursors.SizeNESW), ("e", 1, 0, Cursors.SizeWE),
        ("se", 1, 1, Cursors.SizeNWSE), ("s", 0, 1, Cursors.SizeNS), ("sw", -1, 1, Cursors.SizeNESW), ("w", -1, 0, Cursors.SizeWE),
    ];

    /// <summary>Selection outlines, resize handles and the rotate handle.</summary>
    /// <summary>Types text at the caret of the text being edited. Returns false when nothing is being edited.</summary>
    public bool InsertText(string text)
    {
        if (_editor == null) return false;
        _editor.Selection.Text = text;
        _editor.CaretPosition = _editor.Selection.End;
        _editor.Focus();
        return true;
    }

    /// <summary>Shows the click number of each animation next to its element (on the Animations tab, as in PowerPoint).</summary>
    public bool ShowAnimationTags
    {
        get => _showAnimTags;
        set { _showAnimTags = value; DrawAdorners(); }
    }
    private bool _showAnimTags;

    /// <summary>Speech-bubble markers where there are open comments.</summary>
    public bool ShowCommentMarkers
    {
        get => _showComments;
        set { _showComments = value; DrawAdorners(); }
    }
    private bool _showComments = true;

    public void DrawAdorners()
    {
        _adorn.Children.Clear();
        double k = 1 / Math.Max(0.05, ScreenScale);
        var accent = (Brush)Application.Current.FindResource("Brush.Accent");
        if (_showComments && Slide.Presentation is Presentation pres && pres.Comments.Count > 0)
        {
            int slideLevel = 0;
            foreach (var group in pres.Comments.Where(c => c.SlideId == Slide.Id && !c.Resolved).GroupBy(c => c.ElementId))
            {
                var el = group.Key == null ? null : Slide.Elements.FirstOrDefault(e => e.Id == group.Key);
                var bubble = new Border
                {
                    MinWidth = 26 * k, Height = 24 * k, CornerRadius = new CornerRadius(12 * k, 12 * k, 12 * k, 2 * k), Background = accent, Padding = new Thickness(6 * k, 0, 6 * k, 0),
                    IsHitTestVisible = false, ToolTip = string.Join("\n", group.Select(c => $"{c.Author}: {c.Text}")),
                    Child = new TextBlock { Text = group.Count().ToString(), Foreground = Brushes.White, FontSize = 12 * k, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                    Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 6, ShadowDepth = 1, Opacity = 0.3 },
                };
                double x = el != null ? Math.Min(pres.Width - 30 * k, el.X + el.W - 10 * k) : 10 * k + slideLevel * 34 * k;
                double y = el != null ? Math.Max(2 * k, el.Y - 14 * k) : 10 * k;
                if (el == null) slideLevel++;
                Canvas.SetLeft(bubble, x);
                Canvas.SetTop(bubble, y);
                _adorn.Children.Add(bubble);
            }
        }
        if (_showAnimTags && Slide.Animations.Count > 0)
        {
            var numbers = Animations.ClickNumbers(Slide);
            foreach (var group in Slide.Animations.GroupBy(a => a.ElementId))
            {
                var el = Slide.Elements.FirstOrDefault(e => e.Id == group.Key);
                if (el == null) continue;
                var row = new StackPanel { Orientation = Orientation.Horizontal, IsHitTestVisible = false };
                foreach (var a in group)
                {
                    var tag = new Border
                    {
                        MinWidth = 20 * k, Height = 20 * k, CornerRadius = new CornerRadius(4 * k), Margin = new Thickness(0, 0, 3 * k, 0), Padding = new Thickness(4 * k, 0, 4 * k, 0),
                        Background = Animations.Category(a.Effect) switch { AnimCategory.Entrance => new SolidColorBrush(Color.FromRgb(46, 150, 80)), AnimCategory.Emphasis => new SolidColorBrush(Color.FromRgb(214, 150, 20)), _ => new SolidColorBrush(Color.FromRgb(200, 60, 50)) },
                        Child = new TextBlock { Text = numbers.GetValueOrDefault(a.Id).ToString(), Foreground = Brushes.White, FontSize = 12 * k, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                    };
                    row.Children.Add(tag);
                }
                Canvas.SetLeft(row, el.X < 30 * k ? el.X + 4 * k : el.X - 26 * k);
                Canvas.SetTop(row, el.Y);
                _adorn.Children.Add(row);
            }
        }
        foreach (var e in _sel)
        {
            var box = new Canvas { Width = Math.Max(1, e.W), Height = Math.Max(1, e.H), RenderTransformOrigin = new Point(0.5, 0.5) };
            if (e.Rotation != 0) box.RenderTransform = new RotateTransform(e.Rotation);
            Canvas.SetLeft(box, e.X);
            Canvas.SetTop(box, e.Y);
            box.Children.Add(new Rectangle { Width = Math.Max(1, e.W), Height = Math.Max(1, e.H), Stroke = accent, StrokeThickness = 1.5 * k, StrokeDashArray = e.Locked ? new DoubleCollection { 3, 3 } : null, IsHitTestVisible = false });
            if (_sel.Count == 1 && !e.Locked && !IsEditingText)
            {
                double hs = 10 * k;
                foreach (var (tag, sx, sy, cursor) in HandleDefs)
                {
                    if (e is ShapeElement { IsLine: true } && (sx == 0 || sy == 0)) continue;
                    var h = new Ellipse { Width = hs, Height = hs, Fill = Brushes.White, Stroke = accent, StrokeThickness = 1.5 * k, Tag = "h:" + tag, Cursor = cursor };
                    Canvas.SetLeft(h, (sx + 1) / 2 * e.W - hs / 2);
                    Canvas.SetTop(h, (sy + 1) / 2 * e.H - hs / 2);
                    box.Children.Add(h);
                }
                if (e is not ShapeElement { IsLine: true })
                {
                    double ry = -28 * k;
                    box.Children.Add(new Line { X1 = e.W / 2, X2 = e.W / 2, Y1 = 0, Y2 = ry + hs / 2, Stroke = accent, StrokeThickness = 1.2 * k, IsHitTestVisible = false });
                    var rot = new Ellipse { Width = hs * 1.3, Height = hs * 1.3, Fill = accent, Stroke = Brushes.White, StrokeThickness = 1.5 * k, Tag = "h:rot", Cursor = Cursors.Hand, ToolTip = "Rotate (hold Shift for 15° steps)" };
                    Canvas.SetLeft(rot, e.W / 2 - hs * 0.65);
                    Canvas.SetTop(rot, ry - hs * 0.65);
                    box.Children.Add(rot);
                }
            }
            _adorn.Children.Add(box);
        }
    }

    // ===== Hit testing =====

    /// <summary>The topmost element under a point (slide units), or null.</summary>
    public SlideElement? HitTest(Point p)
    {
        double tol = 6 / Math.Max(0.05, ScreenScale);
        for (int i = Slide.Elements.Count - 1; i >= 0; i--)
        {
            var e = Slide.Elements[i];
            var local = ToLocal(e, p);
            if (e is ShapeElement { IsLine: true } line)
            {
                double fx = line.FlipH ? -1 : 1, fy = line.FlipV ? -1 : 1;
                var a = line.LineUp ? new Point(-e.W / 2 * fx, e.H / 2 * fy) : new Point(-e.W / 2 * fx, -e.H / 2 * fy);
                var b = line.LineUp ? new Point(e.W / 2 * fx, -e.H / 2 * fy) : new Point(e.W / 2 * fx, e.H / 2 * fy);
                if (DistanceToSegment(local, a, b) <= tol + line.LineWidth / 2) return e;
                continue;
            }
            if (Math.Abs(local.X) <= e.W / 2 + tol / 3 && Math.Abs(local.Y) <= e.H / 2 + tol / 3) return e;
        }
        return null;
    }

    /// <summary>A point relative to an element's center, with its rotation undone.</summary>
    private static Point ToLocal(SlideElement e, Point p)
    {
        var c = new Point(e.X + e.W / 2, e.Y + e.H / 2);
        var v = p - c;
        double a = -e.Rotation * Math.PI / 180;
        return new Point(v.X * Math.Cos(a) - v.Y * Math.Sin(a), v.X * Math.Sin(a) + v.Y * Math.Cos(a));
    }

    private static Vector RotateVec(Vector v, double degrees)
    {
        double a = degrees * Math.PI / 180;
        return new Vector(v.X * Math.Cos(a) - v.Y * Math.Sin(a), v.X * Math.Sin(a) + v.Y * Math.Cos(a));
    }

    private static double DistanceToSegment(Point p, Point a, Point b)
    {
        var ab = b - a;
        double len2 = ab.LengthSquared;
        if (len2 < 1e-6) return (p - a).Length;
        double t = Math.Clamp(Vector.Multiply(p - a, ab) / len2, 0, 1);
        return (p - (a + ab * t)).Length;
    }

    // ===== Mouse =====

    private enum Drag { None, Move, Resize, Rotate, Marquee, Create }
    private Drag _drag;
    private Point _start;
    private bool _moved;
    private string _handle = "";
    private Dictionary<string, Rect> _origin = [];
    private double _originRotation;
    private Rectangle? _marquee;
    private SlideElement? _pressedOn;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var p = e.GetPosition(this);
        if (IsEditingText)
        {
            if (_editorHost != null && _editing != null && ToLocal(_editing, p) is var lp && Math.Abs(lp.X) <= _editing.W / 2 && Math.Abs(lp.Y) <= _editing.H / 2) return;
            EndEdit();
        }
        Focus();
        _start = p;
        _moved = false;
        _pressedOn = null;

        if (DrawTool != null)
        {
            _drag = Drag.Create;
            _marquee = NewMarquee();
            CaptureMouse();
            e.Handled = true;
            return;
        }

        if (e.OriginalSource is FrameworkElement { Tag: string tag } && tag.StartsWith("h:") && Single is SlideElement target)
        {
            _handle = tag[2..];
            _drag = _handle == "rot" ? Drag.Rotate : Drag.Resize;
            _origin = new() { [target.Id] = target.Bounds };
            _originRotation = target.Rotation;
            CaptureMouse();
            e.Handled = true;
            return;
        }

        var hit = HitTest(p);
        bool multi = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) || Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if (hit != null)
        {
            if (e.ClickCount >= 2)
            {
                Select(hit);
                if (hit is TextFrame te && (hit is not ShapeElement { IsLine: true })) BeginEdit(te, p);
                else EditRequested?.Invoke(hit);
                e.Handled = true;
                return;
            }
            if (multi)
            {
                if (_sel.Contains(hit)) { _sel.Remove(hit); DrawAdorners(); SelectionChanged?.Invoke(); e.Handled = true; return; }
                Select(hit, add: true);
            }
            else if (!_sel.Contains(hit)) Select(hit);
            _pressedOn = hit;
            _drag = Drag.Move;
            _origin = _sel.ToDictionary(s => s.Id, s => s.Bounds);
            CaptureMouse();
        }
        else
        {
            if (!multi) ClearSelection();
            _drag = Drag.Marquee;
            _marquee = NewMarquee();
            CaptureMouse();
        }
        e.Handled = true;
    }

    private Rectangle NewMarquee()
    {
        double k = 1 / Math.Max(0.05, ScreenScale);
        var accent = (SolidColorBrush)Application.Current.FindResource("Brush.Accent");
        var r = new Rectangle
        {
            Stroke = accent, StrokeThickness = 1.2 * k, StrokeDashArray = new DoubleCollection { 4, 3 },
            Fill = new SolidColorBrush(Color.FromArgb(30, accent.Color.R, accent.Color.G, accent.Color.B)), IsHitTestVisible = false,
        };
        _adorn.Children.Add(r);
        return r;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = e.GetPosition(this);
        if (_drag == Drag.None || !IsMouseCaptured)
        {
            if (DrawTool != null) Cursor = Cursors.Cross;
            else if (!IsEditingText) Cursor = HitTest(p) is SlideElement h && _sel.Contains(h) && !h.Locked ? Cursors.SizeAll : null;
            return;
        }
        var d = p - _start;
        if (!_moved && d.Length < 2 / Math.Max(0.05, ScreenScale)) return;
        _moved = true;
        switch (_drag)
        {
            case Drag.Move: DoMove(d); break;
            case Drag.Resize: DoResize(p); break;
            case Drag.Rotate: DoRotate(p); break;
            case Drag.Marquee:
            case Drag.Create:
                var r = new Rect(_start, p);
                if (_drag == Drag.Create && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) r = Square(_start, p);
                Canvas.SetLeft(_marquee!, r.X);
                Canvas.SetTop(_marquee!, r.Y);
                _marquee!.Width = r.Width;
                _marquee.Height = r.Height;
                break;
        }
    }

    private static Rect Square(Point a, Point b)
    {
        double s = Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
        return new Rect(a, new Point(a.X + Math.Sign(b.X - a.X == 0 ? 1 : b.X - a.X) * s, a.Y + Math.Sign(b.Y - a.Y == 0 ? 1 : b.Y - a.Y) * s));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_drag == Drag.None) return;
        var drag = _drag;
        _drag = Drag.None;
        ReleaseMouseCapture();
        ClearGuides();
        var p = e.GetPosition(this);
        switch (drag)
        {
            case Drag.Move or Drag.Resize or Drag.Rotate:
                if (_moved) Doc.Commit(Slide.Id);
                else if (drag == Drag.Move && _pressedOn != null && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && !Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && _sel.Count > 1)
                    Select(_pressedOn); // a click (no drag) on one of several selected items selects just that one
                DrawAdorners();
                break;
            case Drag.Marquee:
                if (_marquee != null) _adorn.Children.Remove(_marquee);
                if (_moved)
                {
                    var r = new Rect(_start, p);
                    var inside = Slide.Elements.Where(x => r.Contains(RotatedBounds(x))).ToList();
                    if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) || Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) inside = [.. _sel, .. inside];
                    SelectMany(inside);
                }
                break;
            case Drag.Create:
                if (_marquee != null) _adorn.Children.Remove(_marquee);
                var rect = _moved ? new Rect(_start, p) : Rect.Empty;
                if (_moved && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) rect = Square(_start, p);
                CreateFromTool(rect, _start, p);
                break;
        }
    }

    /// <summary>The axis-aligned box around a (possibly rotated) element.</summary>
    public static Rect RotatedBounds(SlideElement e)
    {
        if (e.Rotation == 0) return e.Bounds;
        var c = new Point(e.X + e.W / 2, e.Y + e.H / 2);
        var pts = new[] { new Vector(-e.W / 2, -e.H / 2), new Vector(e.W / 2, -e.H / 2), new Vector(e.W / 2, e.H / 2), new Vector(-e.W / 2, e.H / 2) }.Select(v => c + RotateVec(v, e.Rotation)).ToList();
        return new Rect(new Point(pts.Min(q => q.X), pts.Min(q => q.Y)), new Point(pts.Max(q => q.X), pts.Max(q => q.Y)));
    }

    private void DoMove(Vector d)
    {
        var movable = _sel.Where(s => !s.Locked && _origin.ContainsKey(s.Id)).ToList();
        if (movable.Count == 0) return;
        // Snap the moving group's box to guides
        var group = movable.Select(s => Offset(_origin[s.Id], d)).Aggregate(Rect.Union);
        var snap = Snap(group, movable);
        d += snap;
        foreach (var s in movable)
        {
            var o = _origin[s.Id];
            s.X = Math.Round(o.X + d.X, 1);
            s.Y = Math.Round(o.Y + d.Y, 1);
            if (VisualOf(s) is FrameworkElement fe) { Canvas.SetLeft(fe, s.X); Canvas.SetTop(fe, s.Y); }
        }
        DrawAdorners();
        DrawGuides(movable.Select(s => s.Bounds).Aggregate(Rect.Union), movable);
    }

    private static Rect Offset(Rect r, Vector d) { r.Offset(d); return r; }

    private void DoResize(Point p)
    {
        if (Single is not SlideElement e) return;
        var o = _origin[e.Id];
        var def = HandleDefs.First(h => h.Tag == _handle);
        double sx = def.Sx, sy = def.Sy;
        var center = new Point(o.X + o.Width / 2, o.Y + o.Height / 2);
        var m = ToLocalFrame(center, e.Rotation, p);
        var anchor = new Point(-sx * o.Width / 2, -sy * o.Height / 2);
        double minSize = e is ShapeElement { IsLine: true } ? 0 : 8;
        double w = sx != 0 ? Math.Max(minSize, (m.X - anchor.X) * sx) : o.Width;
        double h = sy != 0 ? Math.Max(minSize, (m.Y - anchor.Y) * sy) : o.Height;
        bool keepAspect = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ^ (e is PictureElement && sx != 0 && sy != 0);
        if (keepAspect && sx != 0 && sy != 0 && o.Width > 0 && o.Height > 0)
        {
            double f = Math.Max(w / o.Width, h / o.Height);
            w = o.Width * f;
            h = o.Height * f;
        }
        if (SnapToGrid && e.Rotation == 0)
        {
            if (sx != 0) w = Math.Max(minSize, Math.Round(w / (GridSize / 4)) * (GridSize / 4));
            if (sy != 0) h = Math.Max(minSize, Math.Round(h / (GridSize / 4)) * (GridSize / 4));
        }
        var newCenterLocal = new Vector(sx == 0 ? 0 : anchor.X + sx * w / 2, sy == 0 ? 0 : anchor.Y + sy * h / 2);
        var newCenter = center + RotateVec(newCenterLocal, e.Rotation);
        e.W = Math.Round(w, 1);
        e.H = Math.Round(h, 1);
        e.X = Math.Round(newCenter.X - w / 2, 1);
        e.Y = Math.Round(newCenter.Y - h / 2, 1);
        Refresh(e);
    }

    private static Point ToLocalFrame(Point center, double rotation, Point p)
    {
        var v = RotateVec(p - center, -rotation);
        return new Point(v.X, v.Y);
    }

    private void DoRotate(Point p)
    {
        if (Single is not SlideElement e) return;
        var c = new Point(e.X + e.W / 2, e.Y + e.H / 2);
        double a = Math.Atan2(p.Y - c.Y, p.X - c.X) * 180 / Math.PI + 90;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) a = Math.Round(a / 15) * 15;
        else if (Math.Abs(((a % 90) + 90) % 90) < 3 || Math.Abs(((a % 90) + 90) % 90) > 87) a = Math.Round(a / 90) * 90; // gentle snap to square
        a = ((a % 360) + 360) % 360;
        e.Rotation = Math.Round(a, 1);
        if (VisualOf(e) is FrameworkElement fe) fe.RenderTransform = e.Rotation == 0 ? Transform.Identity : new RotateTransform(e.Rotation);
        DrawAdorners();
    }

    // ===== Smart guides and snapping =====

    private readonly List<UIElement> _guides = [];

    private IEnumerable<(double X, bool Vertical)> GuideLines(IReadOnlyCollection<SlideElement> moving)
    {
        yield return (0, true); yield return (Pres.Width / 2, true); yield return (Pres.Width, true);
        yield return (0, false); yield return (Pres.Height / 2, false); yield return (Pres.Height, false);
        foreach (var o in Slide.Elements)
        {
            if (moving.Contains(o)) continue;
            var b = RotatedBounds(o);
            yield return (b.Left, true); yield return (b.Left + b.Width / 2, true); yield return (b.Right, true);
            yield return (b.Top, false); yield return (b.Top + b.Height / 2, false); yield return (b.Bottom, false);
        }
    }

    private Vector Snap(Rect r, IReadOnlyCollection<SlideElement> moving)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) return new Vector();
        if (SnapToGrid)
            return new Vector(Math.Round(r.X / (GridSize / 4)) * (GridSize / 4) - r.X, Math.Round(r.Y / (GridSize / 4)) * (GridSize / 4) - r.Y);
        if (!SmartGuides) return new Vector();
        double tol = 7 / Math.Max(0.05, ScreenScale);
        double bestX = double.MaxValue, bestY = double.MaxValue, dx = 0, dy = 0;
        var xs = new[] { r.Left, r.Left + r.Width / 2, r.Right };
        var ys = new[] { r.Top, r.Top + r.Height / 2, r.Bottom };
        foreach (var (v, vertical) in GuideLines(moving))
        {
            foreach (var x in vertical ? xs : ys)
            {
                double diff = v - x;
                if (Math.Abs(diff) > tol) continue;
                if (vertical && Math.Abs(diff) < Math.Abs(bestX)) { bestX = diff; dx = diff; }
                if (!vertical && Math.Abs(diff) < Math.Abs(bestY)) { bestY = diff; dy = diff; }
            }
        }
        return new Vector(dx, dy);
    }

    private void DrawGuides(Rect r, IReadOnlyCollection<SlideElement> moving)
    {
        ClearGuides();
        if (!SmartGuides || SnapToGrid) return;
        double k = 1 / Math.Max(0.05, ScreenScale);
        var brush = new SolidColorBrush(Color.FromRgb(0xFF, 0x3D, 0x8B));
        var xs = new[] { r.Left, r.Left + r.Width / 2, r.Right };
        var ys = new[] { r.Top, r.Top + r.Height / 2, r.Bottom };
        foreach (var (v, vertical) in GuideLines(moving).Distinct())
        {
            if (!(vertical ? xs : ys).Any(x => Math.Abs(x - v) < 0.6)) continue;
            var line = vertical
                ? new Line { X1 = v, X2 = v, Y1 = 0, Y2 = Pres.Height }
                : new Line { X1 = 0, X2 = Pres.Width, Y1 = v, Y2 = v };
            line.Stroke = brush;
            line.StrokeThickness = 1.2 * k;
            line.StrokeDashArray = new DoubleCollection { 4, 3 };
            line.IsHitTestVisible = false;
            _guides.Add(line);
            _adorn.Children.Add(line);
        }
    }

    private void ClearGuides()
    {
        foreach (var g in _guides) _adorn.Children.Remove(g);
        _guides.Clear();
    }

    // ===== Creating =====

    private void CreateFromTool(Rect r, Point start, Point end)
    {
        var tool = DrawTool;
        DrawTool = null;
        Cursor = null;
        DrawToolDone?.Invoke();
        if (tool == null) return;
        SlideElement e;
        if (tool == "text")
        {
            var t = new TextFrame { Name = "Text box", FontSize = 28, Paragraphs = [new TextPara { Runs = [new TextRun()] }], AutoFit = false };
            if (r.IsEmpty || r.Width < 10) { t.X = start.X; t.Y = start.Y; t.W = 420; t.H = 60; }
            else { t.X = r.X; t.Y = r.Y; t.W = r.Width; t.H = Math.Max(40, r.Height); }
            e = t;
        }
        else
        {
            var kind = Enum.TryParse<ShapeKind>(tool, out var k) ? k : ShapeKind.Rectangle;
            var s = new ShapeElement { Shape = kind, Name = ShapeNames.Name(kind), Paragraphs = [] };
            if (s.IsLine)
            {
                s.Fill = null;
                s.Line = "accent";
                s.LineWidth = 4;
                if (r.IsEmpty) { s.X = start.X; s.Y = start.Y; s.W = 240; s.H = 0; }
                else
                {
                    s.X = Math.Min(start.X, end.X); s.Y = Math.Min(start.Y, end.Y);
                    s.W = Math.Abs(end.X - start.X); s.H = Math.Abs(end.Y - start.Y);
                    // The arrow points where the drag ended: mirror it when drawn right to left.
                    s.LineUp = end.Y < start.Y;
                    s.FlipH = end.X < start.X;
                }
            }
            else if (r.IsEmpty || r.Width < 6 || r.Height < 6) { s.W = 240; s.H = kind is ShapeKind.Ellipse or ShapeKind.Star5 or ShapeKind.Star8 or ShapeKind.Heart or ShapeKind.Plus or ShapeKind.Pentagon or ShapeKind.Hexagon or ShapeKind.Octagon ? 240 : 160; s.X = start.X - s.W / 2; s.Y = start.Y - s.H / 2; }
            else { s.X = r.X; s.Y = r.Y; s.W = r.Width; s.H = r.Height; }
            e = s;
        }
        Add(e);
        if (e is TextFrame { } te && tool == "text") BeginEdit(te, null);
    }

    /// <summary>Adds an element to the slide, selects it and commits.</summary>
    public void Add(SlideElement e, bool commit = true)
    {
        Slide.Elements.Add(e);
        _layer.Children.Add(SlideRenderer.Element(e, Theme, Pres, editing: true));
        Select(e);
        if (commit) Doc.Commit(Slide.Id);
    }

    public void AddMany(IEnumerable<SlideElement> items)
    {
        var list = items.ToList();
        foreach (var e in list)
        {
            Slide.Elements.Add(e);
            _layer.Children.Add(SlideRenderer.Element(e, Theme, Pres, editing: true));
        }
        SelectMany(list);
        Doc.Commit(Slide.Id);
    }

    // ===== Changing the selection =====

    /// <summary>Applies a change to every selected item (or the ones that match), redraws them and commits.</summary>
    public void Change(Action<SlideElement> change, Func<SlideElement, bool>? where = null)
    {
        var items = _sel.Where(e => where?.Invoke(e) ?? true).ToList();
        if (items.Count == 0) return;
        foreach (var e in items) { change(e); Refresh(e); }
        Doc.Commit(Slide.Id);
        SelectionChanged?.Invoke();
    }

    public void DeleteSelection()
    {
        var gone = _sel.Where(e => !e.Locked).ToList();
        if (gone.Count == 0) return;
        foreach (var e in gone)
        {
            Slide.Elements.Remove(e);
            if (VisualOf(e) is FrameworkElement fe) _layer.Children.Remove(fe);
        }
        _sel.Clear();
        DrawAdorners();
        SelectionChanged?.Invoke();
        Doc.Commit(Slide.Id);
    }

    public void Nudge(double dx, double dy)
    {
        var items = _sel.Where(e => !e.Locked).ToList();
        if (items.Count == 0) return;
        foreach (var e in items)
        {
            e.X = Math.Round(e.X + dx, 1);
            e.Y = Math.Round(e.Y + dy, 1);
            if (VisualOf(e) is FrameworkElement fe) { Canvas.SetLeft(fe, e.X); Canvas.SetTop(fe, e.Y); }
        }
        DrawAdorners();
        Doc.Commit(Slide.Id);
    }

    public void Duplicate()
    {
        if (_sel.Count == 0) return;
        var copies = _sel.Select(e => { var c = SlideFactory.CloneElement(e); c.X += 24; c.Y += 24; c.Role = ""; c.Locked = false; return c; }).ToList();
        AddMany(copies);
    }

    /// <summary>Bring to front (+2), forward (+1), backward (-1) or to back (-2).</summary>
    public void Arrange(int how)
    {
        if (_sel.Count == 0) return;
        var list = Slide.Elements;
        var chosen = list.Where(_sel.Contains).ToList();
        switch (how)
        {
            case 2: foreach (var e in chosen) { list.Remove(e); list.Add(e); } break;
            case -2: for (int i = chosen.Count - 1; i >= 0; i--) { list.Remove(chosen[i]); list.Insert(0, chosen[i]); } break;
            case 1:
                for (int i = list.Count - 2; i >= 0; i--)
                    if (_sel.Contains(list[i]) && !_sel.Contains(list[i + 1])) (list[i], list[i + 1]) = (list[i + 1], list[i]);
                break;
            case -1:
                for (int i = 1; i < list.Count; i++)
                    if (_sel.Contains(list[i]) && !_sel.Contains(list[i - 1])) (list[i], list[i - 1]) = (list[i - 1], list[i]);
                break;
        }
        Rebuild();
        Doc.Commit(Slide.Id);
    }

    /// <summary>Lines up the selection: "left", "center", "right", "top", "middle", "bottom" (to each other, or to the
    /// slide when one item is selected), "hspace"/"vspace" to space three or more evenly.</summary>
    public void Align(string how)
    {
        var items = _sel.Where(e => !e.Locked).ToList();
        if (items.Count == 0) return;
        var box = items.Count == 1 ? new Rect(0, 0, Pres.Width, Pres.Height) : items.Select(RotatedBounds).Aggregate(Rect.Union);
        if (how is "hspace" or "vspace")
        {
            if (items.Count < 3) return;
            bool h = how == "hspace";
            var ordered = items.OrderBy(e => h ? e.X : e.Y).ToList();
            double total = ordered.Sum(e => h ? e.W : e.H);
            double gap = ((h ? box.Width : box.Height) - total) / (ordered.Count - 1);
            double pos = h ? box.Left : box.Top;
            foreach (var e in ordered)
            {
                if (h) e.X = Math.Round(pos, 1); else e.Y = Math.Round(pos, 1);
                pos += (h ? e.W : e.H) + gap;
            }
        }
        else
        {
            foreach (var e in items)
            {
                var b = RotatedBounds(e);
                switch (how)
                {
                    case "left": e.X += box.Left - b.Left; break;
                    case "center": e.X += box.Left + box.Width / 2 - (b.Left + b.Width / 2); break;
                    case "right": e.X += box.Right - b.Right; break;
                    case "top": e.Y += box.Top - b.Top; break;
                    case "middle": e.Y += box.Top + box.Height / 2 - (b.Top + b.Height / 2); break;
                    case "bottom": e.Y += box.Bottom - b.Bottom; break;
                }
                e.X = Math.Round(e.X, 1);
                e.Y = Math.Round(e.Y, 1);
            }
        }
        foreach (var e in items) Refresh(e);
        Doc.Commit(Slide.Id);
    }

    // ===== Text editing =====

    /// <summary>Starts editing a text box or shape's text in place.</summary>
    public void BeginEdit(TextFrame e, Point? at, string? typed = null)
    {
        if (IsEditingText) EndEdit();
        if (e.Locked) return;
        _editing = e;
        _sel.Clear();
        _sel.Add(e);
        // Draw the element without its text underneath the editor
        if (VisualOf(e) is FrameworkElement old)
        {
            int i = _layer.Children.IndexOf(old);
            var bare = (TextFrame)SlideFactory.CloneElement(e);
            bare.Paragraphs = [];
            bare.Role = "";
            var fe = SlideRenderer.Element(bare, Theme, Pres, editing: true);
            fe.Tag = e.Id;
            _layer.Children.RemoveAt(i);
            _layer.Children.Insert(i, fe);
        }
        var doc = TextBridge.ToDocument(e, Theme);
        _editor = new RichTextBox
        {
            Document = doc,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            Margin = new Thickness(e.Padding),
            AcceptsReturn = true,
            AcceptsTab = true,
            VerticalAlignment = e.Anchor switch { TextAnchor.Middle => VerticalAlignment.Center, TextAnchor.Bottom => VerticalAlignment.Bottom, _ => VerticalAlignment.Top },
            CaretBrush = SlideRenderer.Paint(e.Color, Theme),
            SelectionBrush = (Brush)Application.Current.FindResource("Brush.Accent"),
            FocusVisualStyle = null,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        SpellCheck.SetIsEnabled(_editor, App.Settings.SpellCheck);
        _editorHost = new Grid { Width = e.W, Height = e.H, RenderTransformOrigin = new Point(0.5, 0.5), ClipToBounds = false };
        if (e.Rotation != 0) _editorHost.RenderTransform = new RotateTransform(e.Rotation);
        Canvas.SetLeft(_editorHost, e.X);
        Canvas.SetTop(_editorHost, e.Y);
        _editorHost.Children.Add(_editor);
        var box = new Rectangle { Stroke = (Brush)Application.Current.FindResource("Brush.Accent"), StrokeThickness = 1.5 / Math.Max(0.05, ScreenScale), StrokeDashArray = new DoubleCollection { 4, 3 }, IsHitTestVisible = false };
        _editorHost.Children.Insert(0, box);
        _adorn.Children.Clear();
        _adorn.Children.Add(_editorHost);
        _editor.PreviewKeyDown += (_, k) =>
        {
            if (k.Key == Key.Escape) { EndEdit(); Focus(); k.Handled = true; }
        };
        _editor.SelectionChanged += (_, _) => TextEditingChanged?.Invoke();
        _editor.Loaded += (_, _) =>
        {
            _editor?.Focus();
            if (_editor == null) return;
            if (typed != null)
            {
                _editor.SelectAll();
                _editor.Selection.Text = typed;
                _editor.CaretPosition = _editor.Document.ContentEnd;
            }
            else if (at is Point pt && _editorHost != null)
            {
                var local = _editorHost.TranslatePoint(pt, _editor);
                var pos = _editor.GetPositionFromPoint(new Point(local.X, local.Y), true);
                if (pos != null) _editor.CaretPosition = pos;
                else _editor.CaretPosition = _editor.Document.ContentEnd;
            }
            else if (!e.HasText) _editor.CaretPosition = _editor.Document.ContentStart;
            else _editor.SelectAll();
        };
        SelectionChanged?.Invoke();
        TextEditingChanged?.Invoke();
    }

    /// <summary>Finishes editing text and saves it (one undo step).</summary>
    public void EndEdit(bool commit = true)
    {
        if (_editor == null || _editing == null) return;
        var e = _editing;
        var editor = _editor;
        _editor = null;
        _editing = null;
        _adorn.Children.Remove(_editorHost);
        _editorHost = null;
        if (commit)
        {
            var paras = TextBridge.FromDocument(editor.Document, e, Theme);
            // An empty text box you added yourself is removed when you leave it, like in PowerPoint.
            bool empty = paras.All(p => p.Runs.All(r => r.Text.Length == 0));
            if (empty && e.Role == "" && e is not ShapeElement)
            {
                Slide.Elements.Remove(e);
                if (VisualOf(e) is FrameworkElement fe) _layer.Children.Remove(fe);
                _sel.Remove(e);
                Doc.Commit(Slide.Id);
            }
            else
            {
                e.Paragraphs = empty ? [] : paras;
                if (!empty && e.Paragraphs.Any(p => p.Runs.Any(r => r.Bold)) && e.Bold) e.Bold = false;
                if (!empty && e.Italic) e.Italic = false;
                if (e.Role == "" && e is not ShapeElement && e.AutoFit == false) GrowToFit(e);
                Refresh(e);
                Doc.Commit(Slide.Id);
            }
        }
        else Refresh(e);
        DrawAdorners();
        TextEditingChanged?.Invoke();
        SelectionChanged?.Invoke();
    }

    /// <summary>Text boxes you add grow taller to fit what you type (they don't shrink their text).</summary>
    private void GrowToFit(TextFrame e)
    {
        var panel = SlideRenderer.BuildText(e, Theme, 1);
        panel.Measure(new Size(Math.Max(1, e.W - 2 * e.Padding), double.PositiveInfinity));
        double need = panel.DesiredSize.Height + 2 * e.Padding;
        if (need > e.H) e.H = Math.Round(need, 1);
    }

    // ===== Keyboard =====

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (IsEditingText || e.Handled) return;
        var mods = Keyboard.Modifiers;
        double step = mods.HasFlag(ModifierKeys.Shift) ? 10 : 1;
        switch (e.Key)
        {
            case Key.Delete or Key.Back when _sel.Count > 0 && mods == ModifierKeys.None: DeleteSelection(); e.Handled = true; break;
            case Key.Left when _sel.Count > 0 && !mods.HasFlag(ModifierKeys.Control): Nudge(-step, 0); e.Handled = true; break;
            case Key.Right when _sel.Count > 0 && !mods.HasFlag(ModifierKeys.Control): Nudge(step, 0); e.Handled = true; break;
            case Key.Up when _sel.Count > 0 && !mods.HasFlag(ModifierKeys.Control): Nudge(0, -step); e.Handled = true; break;
            case Key.Down when _sel.Count > 0 && !mods.HasFlag(ModifierKeys.Control): Nudge(0, step); e.Handled = true; break;
            case Key.Escape:
                if (DrawTool != null) { DrawTool = null; Cursor = null; DrawToolDone?.Invoke(); }
                else ClearSelection();
                e.Handled = true;
                break;
            case Key.Tab when mods is ModifierKeys.None or ModifierKeys.Shift && Slide.Elements.Count > 0:
                int i = Single == null ? -1 : Slide.Elements.IndexOf(Single);
                i = mods == ModifierKeys.Shift ? (i <= 0 ? Slide.Elements.Count - 1 : i - 1) : (i + 1) % Slide.Elements.Count;
                Select(Slide.Elements[i]);
                e.Handled = true;
                break;
            case Key.F2 or Key.Enter when Single is TextFrame t && t is not ShapeElement { IsLine: true } && mods == ModifierKeys.None:
                BeginEdit(t, null);
                e.Handled = true;
                break;
            case Key.A when mods == ModifierKeys.Control: SelectAll(); e.Handled = true; break;
            case Key.D when mods == ModifierKeys.Control: Duplicate(); e.Handled = true; break;
        }
    }

    protected override void OnTextInput(TextCompositionEventArgs e)
    {
        base.OnTextInput(e);
        // Typing with one text box or shape selected replaces its text, like PowerPoint.
        if (IsEditingText || e.Handled || string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0])) return;
        if (Single is TextFrame t && t is not ShapeElement { IsLine: true } && !t.Locked)
        {
            BeginEdit(t, null, e.Text);
            e.Handled = true;
        }
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        if (IsEditingText) return;
        var hit = HitTest(e.GetPosition(this));
        if (hit != null && !_sel.Contains(hit)) Select(hit);
        if (hit == null) ClearSelection();
        var menu = new ContextMenu { PlacementTarget = this };
        MenuOpening?.Invoke(menu, hit);
        if (menu.Items.Count > 0) menu.IsOpen = true;
        e.Handled = true;
    }

    // ===== Formatting text (the editor's toolbar calls these) =====

    /// <summary>Changes text formatting: in the text being edited (the selected words), or every run of the selected
    /// text boxes and shapes.</summary>
    public void FormatText(DependencyProperty property, object value, Action<TextRun> runChange, Action<TextFrame>? elementChange = null)
    {
        if (_editor != null)
        {
            var sel = _editor.Selection;
            sel.ApplyPropertyValue(property, value);
            _editor.Focus();
            return;
        }
        Change(e =>
        {
            var t = (TextFrame)e;
            elementChange?.Invoke(t);
            t.ForEachRun(runChange);
        }, e => e is TextFrame);
    }

    /// <summary>Toggles a formatting flag (bold, italic, underline, strikethrough).</summary>
    public void Toggle(string what)
    {
        if (_editor != null)
        {
            switch (what)
            {
                case "bold": EditingCommands.ToggleBold.Execute(null, _editor); break;
                case "italic": EditingCommands.ToggleItalic.Execute(null, _editor); break;
                case "underline": EditingCommands.ToggleUnderline.Execute(null, _editor); break;
                case "strike":
                    var current = _editor.Selection.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
                    bool on = current != null && current.Any(d => d.Location == TextDecorationLocation.Strikethrough);
                    _editor.Selection.ApplyPropertyValue(Inline.TextDecorationsProperty, on ? new TextDecorationCollection() : TextDecorations.Strikethrough);
                    break;
            }
            _editor.Focus();
            return;
        }
        var texts = _sel.OfType<TextFrame>().ToList();
        if (texts.Count == 0) return;
        bool allOn = texts.SelectMany(t => t.Paragraphs.SelectMany(p => p.Runs)).DefaultIfEmpty(new TextRun()).All(r => what switch
        {
            "bold" => r.Bold, "italic" => r.Italic, "underline" => r.Underline, _ => r.Strike,
        }) && texts.Any(t => t.HasText);
        if (what == "bold" && texts.All(t => t.Bold)) allOn = true;
        Change(e =>
        {
            var t = (TextFrame)e;
            if (what == "bold") t.Bold = false;
            if (what == "italic") t.Italic = false;
            t.ForEachRun(r =>
            {
                switch (what)
                {
                    case "bold": r.Bold = !allOn; break;
                    case "italic": r.Italic = !allOn; break;
                    case "underline": r.Underline = !allOn; break;
                    default: r.Strike = !allOn; break;
                }
            });
        }, e => e is TextFrame);
    }

    public void SetAlign(TextAlign align)
    {
        if (_editor != null)
        {
            var ta = align switch { TextAlign.Center => TextAlignment.Center, TextAlign.Right => TextAlignment.Right, TextAlign.Justify => TextAlignment.Justify, _ => TextAlignment.Left };
            _editor.Selection.ApplyPropertyValue(Paragraph.TextAlignmentProperty, ta);
            _editor.Focus();
            return;
        }
        Change(e => { foreach (var p in ((TextFrame)e).Paragraphs) p.Align = align; }, e => e is TextFrame);
    }

    public void SetBullets(BulletKind kind)
    {
        if (_editor != null)
        {
            if (kind == BulletKind.Number) EditingCommands.ToggleNumbering.Execute(null, _editor);
            else EditingCommands.ToggleBullets.Execute(null, _editor);
            _editor.Focus();
            return;
        }
        Change(e =>
        {
            var t = (TextFrame)e;
            bool allOn = t.Paragraphs.All(p => p.Bullet == kind);
            foreach (var p in t.Paragraphs) { p.Bullet = allOn ? BulletKind.None : kind; p.SpaceAfter = p.Bullet == BulletKind.None ? 0.2 : 0.35; }
        }, e => e is TextFrame);
    }

    public void Indent(int delta)
    {
        if (_editor != null)
        {
            (delta > 0 ? EditingCommands.IncreaseIndentation : EditingCommands.DecreaseIndentation).Execute(null, _editor);
            _editor.Focus();
            return;
        }
        Change(e => { foreach (var p in ((TextFrame)e).Paragraphs) p.Level = Math.Clamp(p.Level + delta, 0, 4); }, e => e is TextFrame);
    }

    public void SetFontSize(double px)
    {
        px = Math.Clamp(px, 4, 600);
        FormatText(System.Windows.Documents.TextElement.FontSizeProperty, px, r => r.Size = null, t => t.FontSize = px);
        if (_editor == null) Change(e => ((TableElement)e).FontSize = px, e => e is TableElement);
        if (_editor == null) Change(e => ((ChartElement)e).FontSize = px, e => e is ChartElement);
    }

    /// <summary>Grow (+1) or shrink (-1) text by one step on the usual size ladder.</summary>
    public void StepFontSize(int direction)
    {
        double current = CurrentFontSize() ?? 28;
        double pt = current * 0.75;
        double[] ladder = [8, 9, 10, 10.5, 11, 12, 14, 16, 18, 20, 24, 28, 32, 36, 40, 44, 48, 54, 60, 66, 72, 80, 88, 96, 115, 138, 166, 199];
        double next = direction > 0 ? ladder.FirstOrDefault(v => v > pt + 0.01, pt * 1.2) : ladder.LastOrDefault(v => v < pt - 0.01, pt / 1.2);
        if (_editor != null)
        {
            // Change each run relative to itself inside the selected words
            _editor.Selection.ApplyPropertyValue(System.Windows.Documents.TextElement.FontSizeProperty, next / 0.75);
            _editor.Focus();
            return;
        }
        Change(e =>
        {
            if (e is TextFrame t)
            {
                double f = next / 0.75 / Math.Max(1, t.FontSize);
                t.FontSize = Math.Round(t.FontSize * f, 2);
                t.ForEachRun(r => { if (r.Size is double s) r.Size = Math.Round(s * f, 2); });
            }
            else if (e is TableElement tb) tb.FontSize = next / 0.75;
            else if (e is ChartElement ch) ch.FontSize = next / 0.75;
        });
    }

    /// <summary>The font size (px) of the text being edited or the first selected text box.</summary>
    public double? CurrentFontSize()
    {
        if (_editor != null)
            return _editor.Selection.GetPropertyValue(System.Windows.Documents.TextElement.FontSizeProperty) is double d ? d : null;
        return Single switch
        {
            TextFrame t => t.Paragraphs.SelectMany(p => p.Runs).Select(r => r.Size).FirstOrDefault(s => s != null) ?? t.FontSize,
            TableElement tb => tb.FontSize,
            ChartElement ch => ch.FontSize,
            _ => null,
        };
    }

    public string? CurrentFontName()
    {
        if (_editor != null)
            return _editor.Selection.GetPropertyValue(System.Windows.Documents.TextElement.FontFamilyProperty) is FontFamily f ? f.Source : null;
        if (Single is TextFrame t) return t.Paragraphs.SelectMany(p => p.Runs).Select(r => r.Font).FirstOrDefault(f => f != null) ?? SlideRenderer.Font(t.Font, Theme).Source;
        return null;
    }

    public void SetFont(string name)
    {
        string token = name == FirstFont(Theme.TitleFont) ? "title" : name == FirstFont(Theme.BodyFont) ? "body" : name;
        FormatText(System.Windows.Documents.TextElement.FontFamilyProperty, new FontFamily(name), r => r.Font = null, t => t.Font = token);
    }

    private static string FirstFont(string list) => list.Split(',')[0].Trim();

    public void SetTextColor(string color)
    {
        if (_editor != null)
        {
            _editor.Selection.ApplyPropertyValue(System.Windows.Documents.TextElement.ForegroundProperty, SlideRenderer.Paint(color, Theme));
            _editor.Focus();
            return;
        }
        Change(e =>
        {
            var t = (TextFrame)e;
            t.Color = color;
            t.ForEachRun(r => r.Color = null);
        }, e => e is TextFrame);
    }

    public bool IsToggled(string what)
    {
        if (_editor != null)
        {
            var s = _editor.Selection;
            return what switch
            {
                "bold" => s.GetPropertyValue(System.Windows.Documents.TextElement.FontWeightProperty) is FontWeight w && w.ToOpenTypeWeight() >= 600,
                "italic" => s.GetPropertyValue(System.Windows.Documents.TextElement.FontStyleProperty) is FontStyle st && st == FontStyles.Italic,
                "underline" => s.GetPropertyValue(Inline.TextDecorationsProperty) is TextDecorationCollection d && d.Any(x => x.Location == TextDecorationLocation.Underline),
                _ => false,
            };
        }
        if (Single is not TextFrame t || !t.HasText) return false;
        var runs = t.Paragraphs.SelectMany(p => p.Runs).Where(r => r.Text.Length > 0).ToList();
        return what switch
        {
            "bold" => t.Bold || runs.All(r => r.Bold),
            "italic" => t.Italic || runs.All(r => r.Italic),
            "underline" => runs.All(r => r.Underline),
            "strike" => runs.All(r => r.Strike),
            _ => false,
        };
    }
}
