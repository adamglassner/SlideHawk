using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using SlideHawk.Models;

namespace SlideHawk.Views;

/// <summary>
/// Draws slides as WPF elements at their real size (1280 × 720 for 16:9) in their presentation's theme. Callers put
/// the result in a Viewbox (<see cref="View"/>) so the same drawing serves thumbnails, the editor, the slide show,
/// exports and printing. In editing mode empty placeholders show their prompts ("Click to add title").
/// </summary>
public static class SlideRenderer
{
    /// <summary>A slide scaled to <paramref name="width"/> (height follows the slide's shape). NaN stretches to fit.</summary>
    public static Viewbox View(Slide slide, double width = double.NaN, DeckTheme? theme = null, bool editing = false)
    {
        var p = slide.Presentation;
        double ratio = p == null ? 9.0 / 16 : p.Height / p.Width;
        return new Viewbox
        {
            Width = width,
            Height = double.IsNaN(width) ? double.NaN : width * ratio,
            Stretch = Stretch.Uniform,
            Child = Render(slide, theme, editing),
        };
    }

    /// <summary>The whole slide: background, theme decoration and every element.</summary>
    public static Grid Render(Slide slide, DeckTheme? theme = null, bool editing = false)
    {
        var p = slide.Presentation ?? new Presentation();
        var t = theme ?? p.Theme;
        var root = new Grid { Width = p.Width, Height = p.Height, ClipToBounds = true, SnapsToDevicePixels = true };
        root.Children.Add(Background(slide, t, p));
        if (slide.Background?.HideDecor != true) root.Children.Add(Decor(t, slide, p.Width, p.Height));
        var canvas = new Canvas { Width = p.Width, Height = p.Height };
        foreach (var e in slide.Elements) canvas.Children.Add(Element(e, t, p, editing));
        root.Children.Add(canvas);
        if (p.Footer.Any && !(p.Footer.SkipTitleSlides && slide.Layout == SlideLayout.Title)) root.Children.Add(Footer(slide, t, p));
        return root;
    }

    /// <summary>Slide number, date and footer text along the bottom (not a Canvas, so players find the elements' canvas).</summary>
    private static Grid Footer(Slide slide, DeckTheme t, Presentation p)
    {
        var f = p.Footer;
        double k = p.Height / 720.0;
        var grid = new Grid { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(56 * k, 0, 56 * k, 22 * k), IsHitTestVisible = false, Tag = "footer" };
        TextBlock T(string text, HorizontalAlignment align) => new()
        {
            Text = text, FontSize = 15 * k, Foreground = Paint("muted", t), FontFamily = Font("body", t), HorizontalAlignment = align, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        if (f.Date)
        {
            string date;
            try { date = f.DateUpdates ? DateTime.Today.ToString(string.IsNullOrWhiteSpace(f.DateFormat) ? "d" : f.DateFormat) : f.FixedDate; }
            catch (FormatException) { date = DateTime.Today.ToString("d"); }
            grid.Children.Add(T(date, HorizontalAlignment.Left));
        }
        if (f.ShowFooter && f.Text.Length > 0) grid.Children.Add(T(f.Text, HorizontalAlignment.Center).Also(x => x.MaxWidth = p.Width * 0.5));
        if (f.SlideNumber) grid.Children.Add(T(slide.Number.ToString(), HorizontalAlignment.Right));
        return grid;
    }

    // ===== Colors and fonts =====

    public static Color C(string? value, DeckTheme t, string fallback = "text") => ColorTokens.Resolve(value, t, fallback);

    public static SolidColorBrush Paint(string? value, DeckTheme t, double opacity = 1, string fallback = "text")
    {
        var b = new SolidColorBrush(C(value, t, fallback)) { Opacity = opacity };
        b.Freeze();
        return b;
    }

    /// <summary>A brush from a plain #RRGGBB (used by the app's own UI for swatches).</summary>
    public static SolidColorBrush B(string hex, double opacity = 1)
    {
        var b = new SolidColorBrush(ColorTokens.Parse(hex)) { Opacity = opacity };
        b.Freeze();
        return b;
    }

    public static FontFamily Font(string? token, DeckTheme t) => new(token switch
    {
        null or "body" => t.BodyFont,
        "title" => t.TitleFont,
        _ => token,
    });

    // ===== Background and decoration =====

    public static FrameworkElement Background(Slide s, DeckTheme t, Presentation p)
    {
        var rect = new Rectangle { Width = p.Width, Height = p.Height, IsHitTestVisible = false };
        var bg = s.Background;
        if (bg == null)
        {
            rect.Fill = new LinearGradientBrush(C("bg", t), C("bg2", t), new Point(0, 0), new Point(1, 1));
            return rect;
        }
        switch (bg.Kind)
        {
            case "Gradient":
                double a = bg.Angle * Math.PI / 180;
                var dir = new Vector(Math.Cos(a), Math.Sin(a));
                rect.Fill = new LinearGradientBrush(C(bg.Color, t), C(bg.Color2, t), new Point(0.5 - dir.X / 2, 0.5 - dir.Y / 2), new Point(0.5 + dir.X / 2, 0.5 + dir.Y / 2));
                break;
            case "Picture" when Picture(p, bg.MediaId) is BitmapSource img:
                var grid = new Grid { Width = p.Width, Height = p.Height, IsHitTestVisible = false };
                grid.Children.Add(new Rectangle { Fill = Paint(bg.Color, t, 1, "bg") });
                grid.Children.Add(new Image { Source = img, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                return grid;
            default:
                rect.Fill = Paint(bg.Color, t, 1, "bg");
                break;
        }
        return rect;
    }

    public static FrameworkElement Decor(DeckTheme t, Slide s, double w, double h)
    {
        var c = new Canvas { Width = w, Height = h, IsHitTestVisible = false, ClipToBounds = true };
        bool hero = SlideFactory.IsHero(s.Layout);
        double k = h / 720; // decoration scales with the slide height
        switch (t.Decor)
        {
            case ThemeDecor.Orbs:
                Add(c, new Ellipse { Width = 620 * k, Height = 620 * k, Fill = Radial(C("accent", t), hero ? 0.30 : 0.16) }, w - (hero ? 420 : 280) * k, (hero ? -220 : -330) * k);
                Add(c, new Ellipse { Width = 460 * k, Height = 460 * k, Fill = Radial(C("accent2", t), hero ? 0.22 : 0.10) }, (hero ? -150 : -230) * k, (hero ? 430 : 520) * k);
                break;
            case ThemeDecor.Band:
                double bh = (hero ? 22 : 12) * k;
                Add(c, new Rectangle { Width = w, Height = bh, Fill = Paint("accent", t) }, 0, h - bh);
                Add(c, new Rectangle { Width = (hero ? 360 : 180) * k, Height = bh, Fill = Paint("accent2", t) }, w - (hero ? 360 : 180) * k, h - bh);
                if (hero) Add(c, new Ellipse { Width = 520 * k, Height = 520 * k, Fill = Paint("accent", t, 0.08) }, w - 380 * k, -200 * k);
                break;
            case ThemeDecor.Stars:
                var r = new Random(7 + s.Number);
                for (int i = 0; i < (hero ? 90 : 55); i++)
                {
                    double size = (r.NextDouble() < 0.12 ? 4 : r.NextDouble() < 0.5 ? 2.5 : 1.6) * k;
                    Add(c, new Ellipse { Width = size, Height = size, Fill = B("#FFFFFF", 0.25 + r.NextDouble() * 0.6) }, r.NextDouble() * w, r.NextDouble() * h);
                }
                Add(c, new Ellipse { Width = 760 * k, Height = 760 * k, Fill = Radial(C("accent", t), hero ? 0.28 : 0.14) }, w - 520 * k, -260 * k);
                break;
            case ThemeDecor.Corner:
                double a1 = (hero ? 260 : 120) * k, a2 = (hero ? 270 : 128) * k, a3 = (hero ? 330 : 156) * k;
                c.Children.Add(new Polygon { Fill = Paint("accent", t, hero ? 1 : 0.95), Points = new PointCollection { new Point(w, 0), new Point(w, a1), new Point(w - a1, 0) } });
                c.Children.Add(new Polygon { Fill = Paint("accent2", t), Points = new PointCollection { new Point(w, a2), new Point(w, a3), new Point(w - a3, 0), new Point(w - a2, 0) } });
                break;
        }
        return c;
    }

    private static RadialGradientBrush Radial(Color col, double opacity)
    {
        var b = new RadialGradientBrush(Color.FromArgb((byte)(opacity * 255), col.R, col.G, col.B), Color.FromArgb(0, col.R, col.G, col.B));
        b.Freeze();
        return b;
    }

    private static void Add(Canvas c, UIElement e, double x, double y)
    {
        Canvas.SetLeft(e, x);
        Canvas.SetTop(e, y);
        c.Children.Add(e);
    }

    // ===== Elements =====

    /// <summary>An element drawn and placed on the slide canvas (position, size, rotation, opacity).</summary>
    public static FrameworkElement Element(SlideElement e, DeckTheme t, Presentation p, bool editing = false)
    {
        var fe = Content(e, t, p, editing);
        Place(fe, e);
        fe.Tag = e.Id;
        return fe;
    }

    public static void Place(FrameworkElement fe, SlideElement e)
    {
        Canvas.SetLeft(fe, e.X);
        Canvas.SetTop(fe, e.Y);
        fe.Width = Math.Max(0, e.W);
        fe.Height = Math.Max(0, e.H);
        fe.Opacity = e.Opacity;
        fe.RenderTransformOrigin = new Point(0.5, 0.5);
        fe.RenderTransform = e.Rotation == 0 ? Transform.Identity : new RotateTransform(e.Rotation);
    }

    /// <summary>The element drawn at its own size, not yet placed.</summary>
    public static FrameworkElement Content(SlideElement e, DeckTheme t, Presentation p, bool editing) => e switch
    {
        ShapeElement s => Shape(s, t, editing),
        TextFrame x => TextBox(x, t, editing),
        PictureElement pic => PictureBox(pic, t, p, editing),
        TableElement tb => Table(tb, t),
        ChartElement ch => Chart(ch, t),
        MediaClip m => MediaBox(m, t, p),
        _ => new Grid(),
    };

    // ----- Video and sound -----

    private static FrameworkElement MediaBox(MediaClip m, DeckTheme t, Presentation p)
    {
        var grid = new Grid();
        var iconFont = (FontFamily)Application.Current.FindResource("IconFont");
        if (m.Kind == MediaKind.Audio)
        {
            double d = Math.Min(m.W, m.H);
            var circle = new Border { Width = d, Height = d, CornerRadius = new CornerRadius(d / 2), Background = Paint("accent", t), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            circle.Child = new TextBlock { Text = Ic.Speaker, FontFamily = iconFont, FontSize = d * 0.5, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            grid.Children.Add(circle);
            return grid;
        }
        var holder = new Border { ClipToBounds = true, CornerRadius = new CornerRadius(m.CornerRadius), Background = new SolidColorBrush(Color.FromRgb(18, 18, 22)) };
        double radius = m.CornerRadius;
        if (radius > 0) holder.SizeChanged += (_, e) => holder.Clip = new RectangleGeometry(new Rect(e.NewSize), radius, radius);
        var inner = new Grid();
        if (Picture(p, m.PosterId) is BitmapSource poster)
            inner.Children.Add(new Image { Source = poster, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        else
        {
            inner.Children.Add(new Rectangle { Fill = new LinearGradientBrush(Color.FromRgb(40, 40, 52), Color.FromRgb(14, 14, 20), 90) });
            inner.Children.Add(new TextBlock
            {
                Text = string.IsNullOrEmpty(m.FileName) ? "Video" : m.FileName, Foreground = new SolidColorBrush(Color.FromArgb(190, 255, 255, 255)),
                FontSize = Math.Max(11, m.H * 0.05), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(12, 0, 12, m.H * 0.08), TextTrimming = TextTrimming.CharacterEllipsis,
            });
        }
        double b = Math.Max(24, Math.Min(m.W, m.H) * 0.22);
        var play = new Border
        {
            Width = b, Height = b, CornerRadius = new CornerRadius(b / 2), Background = new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Tag = "play-badge",
            Child = new TextBlock { Text = Ic.Play, FontFamily = iconFont, FontSize = b * 0.45, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(b * 0.06, 0, 0, 0) },
        };
        inner.Children.Add(play);
        holder.Child = inner;
        grid.Children.Add(holder);
        return grid;
    }

    // ----- Text -----

    private static FrameworkElement TextBox(TextFrame e, DeckTheme t, bool editing)
    {
        var grid = new Grid { ClipToBounds = false };
        if (e.Fill != null || e.Line != null)
        {
            var box = new Border { Background = e.Fill == null ? null : Paint(e.Fill, t), BorderBrush = e.Line == null ? null : Paint(e.Line, t), BorderThickness = new Thickness(e.Line == null ? 0 : e.LineWidth) };
            if (e.Shadow) box.Effect = Shadow();
            grid.Children.Add(box);
        }
        bool prompt = editing && !e.HasText && e.Prompt.Length > 0;
        if (editing && !e.HasText && e.Role != "" && e.Role != "deco")
            grid.Children.Add(new Rectangle { Stroke = Paint("muted", t, 0.7), StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 5, 4 }, IsHitTestVisible = false });
        grid.Children.Add(Text(e, t, prompt));
        if (!editing && e.Shadow && e.Fill == null) grid.Effect = Shadow(0.5);
        return grid;
    }

    /// <summary>The paragraphs of a text box or shape, shrunk to fit when AutoFit is on.</summary>
    public static FrameworkElement Text(TextFrame e, DeckTheme t, bool prompt = false)
    {
        double w = Math.Max(1, e.W - 2 * e.Padding), h = Math.Max(1, e.H - 2 * e.Padding);
        double scale = 1;
        var panel = BuildText(e, t, scale, prompt);
        if (e.AutoFit && !prompt)
        {
            for (int i = 0; i < 14; i++)
            {
                panel.Measure(new Size(w, double.PositiveInfinity));
                if (panel.DesiredSize.Height <= h + 0.5) break;
                scale *= 0.92;
                panel = BuildText(e, t, scale, prompt);
            }
        }
        panel.Margin = new Thickness(e.Padding);
        panel.VerticalAlignment = e.Anchor switch { TextAnchor.Middle => VerticalAlignment.Center, TextAnchor.Bottom => VerticalAlignment.Bottom, _ => VerticalAlignment.Top };
        return panel;
    }

    /// <summary>The scale AutoFit settles on for a text box (exports use it to size text the same way).</summary>
    public static double FitScale(TextFrame e, DeckTheme t)
    {
        if (!e.AutoFit) return 1;
        double w = Math.Max(1, e.W - 2 * e.Padding), h = Math.Max(1, e.H - 2 * e.Padding);
        double scale = 1;
        for (int i = 0; i < 14; i++)
        {
            var panel = BuildText(e, t, scale);
            panel.Measure(new Size(w, double.PositiveInfinity));
            if (panel.DesiredSize.Height <= h + 0.5) break;
            scale *= 0.92;
        }
        return scale;
    }

    /// <summary>Text at a size factor; also used by exports to measure.</summary>
    public static StackPanel BuildText(TextFrame e, DeckTheme t, double scale, bool prompt = false)
    {
        var sp = new StackPanel { IsHitTestVisible = false };
        var paragraphs = prompt
            ? new List<TextPara> { new() { Align = e.Paragraphs.FirstOrDefault()?.Align ?? TextAlign.Left, Runs = [new TextRun { Text = e.Prompt }] } }
            : e.Paragraphs;
        var counters = new int[6];
        BulletKind lastBullet = BulletKind.None;
        foreach (var para in paragraphs)
        {
            double size = Math.Max(1, para.Runs.Select(r => r.Size ?? e.FontSize).DefaultIfEmpty(e.FontSize).Max() * scale);
            int level = Math.Clamp(para.Level, 0, 4);
            if (para.Bullet == BulletKind.Number)
            {
                if (lastBullet != BulletKind.Number) Array.Clear(counters);
                counters[level]++;
                for (int i = level + 1; i < counters.Length; i++) counters[i] = 0;
            }
            lastBullet = para.Bullet;

            var row = new DockPanel { Margin = new Thickness(level * size * 1.3, 0, 0, para.SpaceAfter * size), LastChildFill = true };
            if (para.Bullet != BulletKind.None && !prompt)
            {
                var bullet = new TextBlock
                {
                    Text = para.Bullet == BulletKind.Number ? $"{counters[level]}." : level % 2 == 0 ? "\u25CF" : "\u2013",
                    FontSize = para.Bullet == BulletKind.Number ? size : size * 0.62,
                    FontFamily = Font(e.Font, t),
                    FontWeight = para.Bullet == BulletKind.Number ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = Paint("accent", t),
                    Width = para.Bullet == BulletKind.Number ? size * 1.55 : size * 1.15,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, para.Bullet == BulletKind.Number ? 0 : size * 0.3, 0, 0),
                };
                DockPanel.SetDock(bullet, Dock.Left);
                row.Children.Add(bullet);
            }
            var tb = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = para.Align switch { TextAlign.Center => TextAlignment.Center, TextAlign.Right => TextAlignment.Right, TextAlign.Justify => TextAlignment.Justify, _ => TextAlignment.Left },
                FontSize = e.FontSize * scale,
                FontFamily = Font(e.Font, t),
                FontWeight = e.Bold ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = e.Italic ? FontStyles.Italic : FontStyles.Normal,
                Foreground = Paint(e.Color, t),
                LineHeight = size * para.LineSpacing,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                MinHeight = size * para.LineSpacing,
            };
            foreach (var r in para.Runs)
            {
                if (r.Text.Length == 0) continue;
                var run = new Run(r.Text);
                if (r.Size is double rs) run.FontSize = rs * scale;
                if (r.Bold) run.FontWeight = FontWeights.Bold;
                if (r.Italic) run.FontStyle = FontStyles.Italic;
                if (r.Font != null) run.FontFamily = Font(r.Font, t);
                if (r.Color != null) run.Foreground = Paint(r.Color, t);
                if (prompt) { run.Foreground = Paint("muted", t, 0.85); run.FontWeight = FontWeights.Normal; }
                var deco = new TextDecorationCollection();
                if (r.Underline) deco.Add(TextDecorations.Underline);
                if (r.Strike) deco.Add(TextDecorations.Strikethrough);
                if (deco.Count > 0) run.TextDecorations = deco;
                tb.Inlines.Add(run);
            }
            row.Children.Add(tb);
            sp.Children.Add(row);
        }
        return sp;
    }

    // ----- Shapes -----

    private static FrameworkElement Shape(ShapeElement s, DeckTheme t, bool editing)
    {
        var grid = new Grid { ClipToBounds = false };
        var geometry = ShapeGeometry(s.Shape, Math.Max(1, s.W), Math.Max(1, s.H), s.Adjust, s.LineUp);
        var path = new Path { Data = geometry, Stretch = Stretch.None };
        if (s.IsLine)
        {
            path.Stroke = Paint(s.Line ?? s.Fill ?? "accent", t, 1, "accent");
            path.StrokeThickness = Math.Max(1, s.LineWidth);
            path.StrokeStartLineCap = PenLineCap.Round;
            path.StrokeEndLineCap = PenLineCap.Round;
            if (s.Shape == ShapeKind.Arrow) path.Fill = path.Stroke;
        }
        else
        {
            if (s.Fill != null) path.Fill = Paint(s.Fill, t);
            if (s.Line != null && s.LineWidth > 0) { path.Stroke = Paint(s.Line, t); path.StrokeThickness = s.LineWidth; path.StrokeLineJoin = PenLineJoin.Round; }
        }
        if (s.FlipH || s.FlipV)
        {
            path.RenderTransformOrigin = new Point(0.5, 0.5);
            path.RenderTransform = new ScaleTransform(s.FlipH ? -1 : 1, s.FlipV ? -1 : 1);
        }
        if (s.Shadow) path.Effect = Shadow();
        grid.Children.Add(path);
        if (!s.IsLine && (s.HasText || editing && s.Role != "" && s.Role != "deco"))
            grid.Children.Add(Text(s, t, editing && !s.HasText && s.Prompt.Length > 0));
        return grid;
    }

    /// <summary>The outline of a shape in a w × h box.</summary>
    public static Geometry ShapeGeometry(ShapeKind kind, double w, double h, double adjust = 0.18, bool lineUp = false)
    {
        Geometry g = kind switch
        {
            ShapeKind.Rectangle => new RectangleGeometry(new Rect(0, 0, w, h)),
            ShapeKind.RoundRect => new RectangleGeometry(new Rect(0, 0, w, h), Math.Min(w, h) * Math.Clamp(adjust, 0, 0.5), Math.Min(w, h) * Math.Clamp(adjust, 0, 0.5)),
            ShapeKind.Ellipse => new EllipseGeometry(new Rect(0, 0, w, h)),
            ShapeKind.Triangle => Poly(new Point(w / 2, 0), new Point(w, h), new Point(0, h)),
            ShapeKind.RightTriangle => Poly(new Point(0, 0), new Point(w, h), new Point(0, h)),
            ShapeKind.Diamond => Poly(new Point(w / 2, 0), new Point(w, h / 2), new Point(w / 2, h), new Point(0, h / 2)),
            ShapeKind.Parallelogram => Poly(new Point(w * 0.25, 0), new Point(w, 0), new Point(w * 0.75, h), new Point(0, h)),
            ShapeKind.Trapezoid => Poly(new Point(w * 0.2, 0), new Point(w * 0.8, 0), new Point(w, h), new Point(0, h)),
            ShapeKind.Pentagon => Regular(5, w, h, 1, 1),
            ShapeKind.Hexagon => Poly(new Point(w * 0.25, 0), new Point(w * 0.75, 0), new Point(w, h / 2), new Point(w * 0.75, h), new Point(w * 0.25, h), new Point(0, h / 2)),
            ShapeKind.Octagon => Poly(new Point(w * 0.29, 0), new Point(w * 0.71, 0), new Point(w, h * 0.29), new Point(w, h * 0.71), new Point(w * 0.71, h), new Point(w * 0.29, h), new Point(0, h * 0.71), new Point(0, h * 0.29)),
            ShapeKind.Star5 => Regular(10, w, h, 1, 0.4),
            ShapeKind.Star8 => Regular(16, w, h, 1, 0.62),
            ShapeKind.Heart => System.Windows.Media.Geometry.Parse(string.Format(CultureInfo.InvariantCulture,
                "M {0},{1} C {0},{2} {3},{2} {3},{1} C {3},{4} {0},{5} {0},{6} C {0},{5} {7},{4} {7},{1} C {7},{2} {0},{2} {0},{1} Z",
                w / 2, h * 0.28, -h * 0.02, 0, h * 0.62, h * 0.82, h, w)),
            ShapeKind.Plus => Poly(new Point(w * 0.35, 0), new Point(w * 0.65, 0), new Point(w * 0.65, h * 0.35), new Point(w, h * 0.35), new Point(w, h * 0.65), new Point(w * 0.65, h * 0.65),
                new Point(w * 0.65, h), new Point(w * 0.35, h), new Point(w * 0.35, h * 0.65), new Point(0, h * 0.65), new Point(0, h * 0.35), new Point(w * 0.35, h * 0.35)),
            ShapeKind.ArrowRight => ArrowShape(w, h, false),
            ShapeKind.ArrowLeft => Flip(ArrowShape(w, h, false), w, h, true),
            ShapeKind.ArrowDown => Rotate(ArrowShape(h, w, false), w),
            ShapeKind.ArrowUp => Flip(Rotate(ArrowShape(h, w, false), w), w, h, false),
            ShapeKind.ArrowLeftRight => ArrowShape(w, h, true),
            ShapeKind.Chevron => Chevron(w, h),
            ShapeKind.Callout => new CombinedGeometry(GeometryCombineMode.Union,
                new RectangleGeometry(new Rect(0, 0, w, h * 0.78), Math.Min(w, h) * 0.12, Math.Min(w, h) * 0.12),
                Poly(new Point(w * 0.18, h * 0.7), new Point(w * 0.12, h), new Point(w * 0.4, h * 0.7))),
            ShapeKind.Cloud => Cloud(w, h),
            ShapeKind.Line => LineGeometry(w, h, lineUp),
            ShapeKind.Arrow => ArrowLine(w, h, lineUp),
            _ => new RectangleGeometry(new Rect(0, 0, w, h)),
        };
        if (g.CanFreeze) g.Freeze();
        return g;
    }

    private static Geometry Poly(params Point[] pts)
    {
        var fig = new PathFigure { StartPoint = pts[0], IsClosed = true, IsFilled = true };
        fig.Segments.Add(new PolyLineSegment(pts.Skip(1), true));
        var g = new PathGeometry();
        g.Figures.Add(fig);
        return g;
    }

    private static Geometry Regular(int n, double w, double h, double r1, double r2)
    {
        var pts = new Point[n];
        for (int i = 0; i < n; i++)
        {
            double a = -Math.PI / 2 + i * 2 * Math.PI / n;
            double r = i % 2 == 0 ? r1 : r2;
            pts[i] = new Point(w / 2 + Math.Cos(a) * w / 2 * r, h / 2 + Math.Sin(a) * h / 2 * r);
        }
        return Poly(pts);
    }

    private static Geometry ArrowShape(double w, double h, bool both)
    {
        double hl = Math.Min(w * (both ? 0.3 : 0.45), h * 0.6), top = h * 0.25, bottom = h * 0.75;
        if (!both) return Poly(new Point(0, top), new Point(w - hl, top), new Point(w - hl, 0), new Point(w, h / 2), new Point(w - hl, h), new Point(w - hl, bottom), new Point(0, bottom));
        return Poly(new Point(0, h / 2), new Point(hl, 0), new Point(hl, top), new Point(w - hl, top), new Point(w - hl, 0), new Point(w, h / 2), new Point(w - hl, h), new Point(w - hl, bottom), new Point(hl, bottom), new Point(hl, h));
    }

    private static Geometry Chevron(double w, double h)
    {
        double hl = Math.Min(w * 0.4, h * 0.5);
        return Poly(new Point(0, 0), new Point(w - hl, 0), new Point(w, h / 2), new Point(w - hl, h), new Point(0, h), new Point(hl, h / 2));
    }

    private static Geometry Cloud(double w, double h)
    {
        Geometry g = new EllipseGeometry(new Rect(w * 0.1, h * 0.35, w * 0.8, h * 0.6));
        foreach (var (x, y, rw, rh) in new (double, double, double, double)[] { (0.0, 0.3, 0.42, 0.55), (0.22, 0.05, 0.45, 0.6), (0.5, 0.12, 0.42, 0.55), (0.62, 0.38, 0.38, 0.52) })
            g = new CombinedGeometry(GeometryCombineMode.Union, g, new EllipseGeometry(new Rect(w * x, h * y, w * rw, h * rh)));
        return g;
    }

    private static Geometry LineGeometry(double w, double h, bool up)
        => new LineGeometry(up ? new Point(0, h) : new Point(0, 0), up ? new Point(w, 0) : new Point(w, h));

    private static Geometry ArrowLine(double w, double h, bool up)
    {
        var a = up ? new Point(0, h) : new Point(0, 0);
        var b = up ? new Point(w, 0) : new Point(w, h);
        var v = b - a;
        double len = v.Length;
        if (len < 1) return LineGeometry(w, h, up);
        v /= len;
        var n = new Vector(-v.Y, v.X);
        double head = Math.Min(28, len * 0.4);
        var baseP = b - v * head;
        var g = new GeometryGroup();
        g.Children.Add(new LineGeometry(a, baseP));
        g.Children.Add(Poly(b, baseP + n * head * 0.5, baseP - n * head * 0.5));
        return g;
    }

    private static Geometry Flip(Geometry g, double w, double h, bool horizontal)
    {
        var c = g.Clone();
        c.Transform = horizontal ? new MatrixTransform(-1, 0, 0, 1, w, 0) : new MatrixTransform(1, 0, 0, -1, 0, h);
        return c;
    }

    /// <summary>Turns a shape drawn in an h × w box by 90° into a w × h box (right arrow → down arrow).</summary>
    private static Geometry Rotate(Geometry g, double w)
    {
        var c = g.Clone();
        c.Transform = new MatrixTransform(0, 1, -1, 0, w, 0);
        return c;
    }

    // ----- Pictures -----

    private static readonly Dictionary<string, BitmapSource> PictureCache = [];

    /// <summary>A picture stored in the presentation, decoded once.</summary>
    public static BitmapSource? Picture(Presentation p, string? mediaId)
    {
        if (mediaId == null) return null;
        if (PictureCache.TryGetValue(mediaId, out var cached)) return cached;
        var data = p.MediaData(mediaId);
        if (data == null || data.Length == 0) return null;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.StreamSource = new System.IO.MemoryStream(data);
            bmp.EndInit();
            if (bmp.PixelWidth > 3000)
            {
                var small = new BitmapImage();
                small.BeginInit();
                small.CacheOption = BitmapCacheOption.OnLoad;
                small.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                small.DecodePixelWidth = 3000;
                small.StreamSource = new System.IO.MemoryStream(data);
                small.EndInit();
                bmp = small;
            }
            bmp.Freeze();
            if (PictureCache.Count > 200) PictureCache.Clear();
            PictureCache[mediaId] = bmp;
            return bmp;
        }
        catch { return null; }
    }

    private static FrameworkElement PictureBox(PictureElement pic, DeckTheme t, Presentation p, bool editing)
    {
        var outer = new Grid();
        FrameworkElement? content = null;
        if (Picture(p, pic.MediaId) is BitmapSource img)
            content = new Image
            {
                Source = img,
                Stretch = pic.Fit switch { PictureFit.Fit => Stretch.Uniform, PictureFit.Stretch => Stretch.Fill, _ => Stretch.UniformToFill },
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
        else if (pic.Illustration != PictureKind.None)
            content = Illustration(pic.Illustration);
        if (content == null)
        {
            if (!editing) return outer;
            // Empty picture placeholder: dashed box with an icon
            var box = new Border { Background = Paint("surface", t, 0.55), CornerRadius = new CornerRadius(pic.CornerRadius) };
            var hint = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            hint.Children.Add(new TextBlock { Text = Ic.Image, FontFamily = (FontFamily)Application.Current.FindResource("IconFont"), FontSize = Math.Max(12, Math.Min(pic.W, pic.H) * 0.18), Foreground = Paint("muted", t), HorizontalAlignment = HorizontalAlignment.Center });
            hint.Children.Add(new TextBlock { Text = "Double-click to add a picture", FontSize = Math.Max(12, Math.Min(pic.W, pic.H) * 0.045), Foreground = Paint("muted", t), Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Center });
            box.Child = hint;
            outer.Children.Add(box);
            outer.Children.Add(new Rectangle { Stroke = Paint("muted", t, 0.7), StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 5, 4 }, RadiusX = pic.CornerRadius, RadiusY = pic.CornerRadius, IsHitTestVisible = false });
            return outer;
        }
        var holder = new Border { Child = content, ClipToBounds = true };
        double radius = pic.CornerRadius;
        if (radius > 0)
            holder.SizeChanged += (_, e) => holder.Clip = new RectangleGeometry(new Rect(e.NewSize), radius, radius);
        if (pic.FlipH || pic.FlipV)
        {
            content.RenderTransformOrigin = new Point(0.5, 0.5);
            content.RenderTransform = new ScaleTransform(pic.FlipH ? -1 : 1, pic.FlipV ? -1 : 1);
        }
        var frame = new Border { Child = holder, CornerRadius = new CornerRadius(radius) };
        if (pic.Shadow)
        {
            frame.Background = Paint("surface", t);
            frame.Effect = Shadow();
        }
        outer.Children.Add(frame);
        if (pic.Line != null && pic.LineWidth > 0)
            outer.Children.Add(new Border { BorderBrush = Paint(pic.Line, t), BorderThickness = new Thickness(pic.LineWidth), CornerRadius = new CornerRadius(radius), IsHitTestVisible = false });
        return outer;
    }

    private static DropShadowEffect Shadow(double opacity = 0.3) => new() { BlurRadius = 36, ShadowDepth = 8, Opacity = opacity, Direction = 270 };

    // ----- Tables -----

    private static FrameworkElement Table(TableElement tb, DeckTheme t)
    {
        var grid = new Grid();
        int rows = Math.Max(1, tb.Rows), cols = Math.Max(1, tb.Cols);
        for (int c = 0; c < cols; c++) grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int r = 0; r < rows; r++) grid.RowDefinitions.Add(new RowDefinition());
        var accent = C(tb.Accent, t, "accent");
        bool darkAccent = accent.R * 0.299 + accent.G * 0.587 + accent.B * 0.114 < 165;
        Brush headerText = darkAccent ? Brushes.White : Paint("text", t);
        var line = Paint("muted", t, 0.35);
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                bool header = tb.HeaderRow && r == 0;
                bool firstCol = tb.FirstColumn && c == 0 && !header;
                Brush bg = header ? new SolidColorBrush(accent) : tb.Banded && (r - (tb.HeaderRow ? 1 : 0)) % 2 == 0 ? Paint("surface", t, 0.75) : Paint("bg", t, 0.35);
                var cell = new Border
                {
                    Background = bg,
                    BorderBrush = line,
                    BorderThickness = new Thickness(c == 0 ? 1 : 0, r == 0 ? 1 : 0, 1, 1),
                    Padding = new Thickness(tb.FontSize * 0.55, tb.FontSize * 0.3, tb.FontSize * 0.55, tb.FontSize * 0.3),
                    Child = new TextBlock
                    {
                        Text = tb.Cell(r, c),
                        FontSize = tb.FontSize,
                        FontFamily = Font("body", t),
                        FontWeight = header || firstCol ? FontWeights.SemiBold : FontWeights.Normal,
                        Foreground = header ? headerText : Paint("text", t),
                        TextWrapping = TextWrapping.Wrap,
                        VerticalAlignment = VerticalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                    },
                };
                Grid.SetRow(cell, r);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
        }
        return new Border { Child = grid, ClipToBounds = true };
    }

    // ----- Charts -----

    public static FrameworkElement Chart(ChartElement ch, DeckTheme t)
    {
        double w = Math.Max(10, ch.W), h = Math.Max(10, ch.H);
        var canvas = new Canvas { Width = w, Height = h, ClipToBounds = false };
        double fs = Math.Max(8, ch.FontSize);
        var series = ch.Series.Where(s => s.Values.Count > 0).ToList();
        if (series.Count == 0 || ch.Categories.Count == 0) return canvas;
        Color SeriesColor(int i) => series[i].Color != null ? C(series[i].Color, t) : ColorTokens.SeriesColor(i, t);
        var text = Paint("text", t);
        var muted = Paint("muted", t);

        TextBlock Lbl(string s, double size, Brush brush, FontWeight? weight = null) => new()
        {
            Text = s, FontSize = size, Foreground = brush, FontFamily = Font("body", t), FontWeight = weight ?? FontWeights.Normal,
        };
        void Put(FrameworkElement e, double x, double y, double alignX = 0, double alignY = 0)
        {
            e.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(e, x - e.DesiredSize.Width * alignX);
            Canvas.SetTop(e, y - e.DesiredSize.Height * alignY);
            canvas.Children.Add(e);
        }

        // Legend along the top right
        double top = 0;
        if (ch.ShowLegend && ch.Chart is not (ChartKind.Pie or ChartKind.Doughnut))
        {
            double lx = w;
            for (int i = series.Count - 1; i >= 0; i--)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(new Rectangle { Width = fs * 0.7, Height = fs * 0.7, RadiusX = 3, RadiusY = 3, Fill = new SolidColorBrush(SeriesColor(i)), Margin = new Thickness(0, 0, fs * 0.3, 0), VerticalAlignment = VerticalAlignment.Center });
                row.Children.Add(Lbl(series[i].Name, fs * 0.8, text));
                row.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                lx -= row.DesiredSize.Width;
                Put(row, lx, 0);
                lx -= fs;
            }
            top = fs * 1.6;
        }

        if (ch.Chart is ChartKind.Pie or ChartKind.Doughnut)
        {
            var vals = series[0].Values.Take(ch.Categories.Count).Select(v => Math.Max(0, v)).ToList();
            double total = vals.Sum();
            if (total <= 0) return canvas;
            double legendW = ch.ShowLegend ? Math.Min(w * 0.42, fs * 9) : 0;
            double d = Math.Min(w - legendW - fs, h) * 0.96;
            double cx = (w - legendW) / 2, cy = h / 2, r = d / 2;
            double angle = -90;
            for (int i = 0; i < vals.Count; i++)
            {
                double sweep = vals[i] / total * 360;
                if (sweep <= 0) continue;
                var col = ColorTokens.SeriesColor(i, t);
                canvas.Children.Add(new Path { Data = Wedge(cx, cy, r, angle, sweep, ch.Chart == ChartKind.Doughnut ? r * 0.55 : 0), Fill = new SolidColorBrush(col), Stroke = Paint("bg", t), StrokeThickness = Math.Max(1.5, r * 0.012) });
                if (ch.ShowValues && sweep > 12)
                {
                    double mid = (angle + sweep / 2) * Math.PI / 180;
                    double lr = ch.Chart == ChartKind.Doughnut ? r * 0.78 : r * 0.62;
                    bool dark = col.R * 0.299 + col.G * 0.587 + col.B * 0.114 < 150;
                    Put(Lbl($"{vals[i] / total:0%}", fs * 0.85, dark ? Brushes.White : Brushes.Black, FontWeights.SemiBold), cx + Math.Cos(mid) * lr, cy + Math.Sin(mid) * lr, 0.5, 0.5);
                }
                angle += sweep;
            }
            if (ch.ShowLegend)
            {
                double ly = cy - vals.Count * fs * 1.5 / 2;
                for (int i = 0; i < vals.Count; i++)
                {
                    var row = new StackPanel { Orientation = Orientation.Horizontal };
                    row.Children.Add(new Rectangle { Width = fs * 0.75, Height = fs * 0.75, RadiusX = 3, RadiusY = 3, Fill = new SolidColorBrush(ColorTokens.SeriesColor(i, t)), Margin = new Thickness(0, 0, fs * 0.4, 0), VerticalAlignment = VerticalAlignment.Center });
                    row.Children.Add(Lbl(ch.Categories[i], fs * 0.85, text));
                    Put(row, w - legendW + fs * 0.5, ly + i * fs * 1.5);
                }
            }
            return canvas;
        }

        bool horizontal = ch.Chart == ChartKind.Bar;
        int n = ch.Categories.Count;
        var all = series.SelectMany(s => s.Values.Take(n)).DefaultIfEmpty(0).ToList();
        double max = Math.Max(0, all.Max()), min = Math.Min(0, all.Min());
        if (max - min <= 0) max = min + 1;
        double niceMax = max > 0 ? Nice(max) : 0, niceMin = min < 0 ? -Nice(-min) : 0;
        if (niceMax - niceMin <= 0) niceMax = niceMin + 1;
        double range = niceMax - niceMin;

        // Plot area
        double labelH = fs * 1.5;
        double catW = 0;
        if (horizontal)
            foreach (var cat in ch.Categories)
            {
                var l = Lbl(cat, fs * 0.85, muted);
                l.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                catW = Math.Max(catW, l.DesiredSize.Width + fs * 0.6);
            }
        double plotLeft = horizontal ? catW : (ch.Chart is ChartKind.Line or ChartKind.Area ? fs * 2.8 : 0);
        double plotTop = top + (ch.ShowValues && !horizontal ? fs * 1.3 : fs * 0.4);
        double plotBottom = h - (horizontal ? fs * 0.2 : labelH);
        double plotRight = w - (horizontal && ch.ShowValues ? fs * 3.5 : 0);
        double PlotX(double v) => plotLeft + (v - niceMin) / range * (plotRight - plotLeft);
        double PlotY(double v) => plotBottom - (v - niceMin) / range * (plotBottom - plotTop);

        if (ch.ShowGridlines)
        {
            for (int i = 0; i <= 4; i++)
            {
                double v = niceMin + range * i / 4;
                var gl = horizontal
                    ? new Line { X1 = PlotX(v), X2 = PlotX(v), Y1 = plotTop, Y2 = plotBottom }
                    : new Line { X1 = plotLeft, X2 = plotRight, Y1 = PlotY(v), Y2 = PlotY(v) };
                bool axis = Math.Abs(v) < 1e-9;
                gl.Stroke = Paint("muted", t, axis ? 0.6 : 0.22);
                gl.StrokeThickness = axis ? 2 : 1;
                canvas.Children.Add(gl);
                if (ch.Chart is ChartKind.Line or ChartKind.Area)
                    Put(Lbl(ch.Format(v), fs * 0.7, muted), plotLeft - fs * 0.4, PlotY(v), 1, 0.5);
            }
        }

        int highlight = -1;
        if (series.Count == 1 && ch.HighlightMax && series[0].Values.Count > 0)
        {
            var first = series[0].Values.Take(n).ToList();
            highlight = first.IndexOf(first.Max());
        }
        double band = (horizontal ? plotBottom - plotTop : plotRight - plotLeft) / n;
        if (ch.Chart is ChartKind.Column or ChartKind.Bar)
        {
            double groupGap = band * (n > 5 ? 0.22 : 0.3);
            double barW = (band - groupGap) / series.Count;
            for (int s = 0; s < series.Count; s++)
            {
                for (int i = 0; i < n && i < series[s].Values.Count; i++)
                {
                    double v = series[s].Values[i];
                    var col = highlight == i ? C("accent2", t) : SeriesColor(s);
                    var fill = new LinearGradientBrush(col, ColorTokens.Shift(col, -0.18), horizontal ? 0 : 90);
                    double r = Math.Min(barW * 0.18, 12);
                    if (horizontal)
                    {
                        double y = plotTop + band * i + groupGap / 2 + barW * s;
                        double x0 = PlotX(Math.Min(0, v)), x1 = PlotX(Math.Max(0, v));
                        Add(canvas, new Rectangle { Width = Math.Max(1, x1 - x0), Height = Math.Max(1, barW - 2), Fill = fill, RadiusX = r, RadiusY = r }, x0, y);
                        if (ch.ShowValues) Put(Lbl(ch.Format(v), fs * 0.8, text, FontWeights.SemiBold), x1 + fs * 0.3, y + barW / 2, 0, 0.5);
                    }
                    else
                    {
                        double x = plotLeft + band * i + groupGap / 2 + barW * s;
                        double y0 = PlotY(Math.Max(0, v)), y1 = PlotY(Math.Min(0, v));
                        Add(canvas, new Rectangle { Width = Math.Max(1, barW - (series.Count > 1 ? 3 : 0)), Height = Math.Max(1, y1 - y0), Fill = fill, RadiusX = r, RadiusY = r }, x, y0);
                        if (ch.ShowValues) Put(Lbl(ch.Format(v), (n > 5 || series.Count > 2 ? 0.7 : 0.9) * fs, text, FontWeights.SemiBold), x + barW / 2, y0 - fs * 0.25, 0.5, 1);
                    }
                }
            }
        }
        else
        {
            for (int s = 0; s < series.Count; s++)
            {
                var col = SeriesColor(s);
                var pts = new List<Point>();
                for (int i = 0; i < n && i < series[s].Values.Count; i++)
                    pts.Add(new Point(plotLeft + band * i + band / 2, PlotY(series[s].Values[i])));
                if (pts.Count == 0) continue;
                if (ch.Chart == ChartKind.Area)
                {
                    var area = new List<Point> { new(pts[0].X, PlotY(Math.Max(niceMin, 0))) };
                    area.AddRange(pts);
                    area.Add(new Point(pts[^1].X, PlotY(Math.Max(niceMin, 0))));
                    canvas.Children.Add(new Path { Data = Poly(area.ToArray()), Fill = new SolidColorBrush(Color.FromArgb(110, col.R, col.G, col.B)) });
                }
                canvas.Children.Add(new Polyline { Points = new PointCollection(pts), Stroke = new SolidColorBrush(col), StrokeThickness = Math.Max(2, fs * 0.16), StrokeLineJoin = PenLineJoin.Round });
                double d = Math.Max(6, fs * 0.42);
                foreach (var pt in pts)
                    Add(canvas, new Ellipse { Width = d, Height = d, Fill = new SolidColorBrush(col), Stroke = Paint("bg", t), StrokeThickness = 2 }, pt.X - d / 2, pt.Y - d / 2);
                if (ch.ShowValues && series.Count == 1)
                    for (int i = 0; i < pts.Count; i++) Put(Lbl(ch.Format(series[s].Values[i]), fs * 0.75, text, FontWeights.SemiBold), pts[i].X, pts[i].Y - fs * 0.5, 0.5, 1);
            }
        }

        for (int i = 0; i < n; i++)
        {
            var lbl = Lbl(ch.Categories[i], fs * (n > 6 ? 0.7 : 0.85), muted);
            if (horizontal) Put(lbl, plotLeft - fs * 0.4, plotTop + band * i + band / 2, 1, 0.5);
            else
            {
                lbl.MaxWidth = Math.Max(10, band);
                lbl.TextTrimming = TextTrimming.CharacterEllipsis;
                Put(lbl, plotLeft + band * i + band / 2, plotBottom + fs * 0.3, 0.5, 0);
            }
        }
        return canvas;
    }

    private static Geometry Wedge(double cx, double cy, double r, double startDeg, double sweepDeg, double inner)
    {
        if (sweepDeg >= 359.99) sweepDeg = 359.99;
        double a0 = startDeg * Math.PI / 180, a1 = (startDeg + sweepDeg) * Math.PI / 180;
        var p0 = new Point(cx + Math.Cos(a0) * r, cy + Math.Sin(a0) * r);
        var p1 = new Point(cx + Math.Cos(a1) * r, cy + Math.Sin(a1) * r);
        var fig = new PathFigure { IsClosed = true };
        if (inner <= 0)
        {
            fig.StartPoint = new Point(cx, cy);
            fig.Segments.Add(new LineSegment(p0, true));
            fig.Segments.Add(new ArcSegment(p1, new Size(r, r), 0, sweepDeg > 180, SweepDirection.Clockwise, true));
        }
        else
        {
            var q0 = new Point(cx + Math.Cos(a0) * inner, cy + Math.Sin(a0) * inner);
            var q1 = new Point(cx + Math.Cos(a1) * inner, cy + Math.Sin(a1) * inner);
            fig.StartPoint = p0;
            fig.Segments.Add(new ArcSegment(p1, new Size(r, r), 0, sweepDeg > 180, SweepDirection.Clockwise, true));
            fig.Segments.Add(new LineSegment(q1, true));
            fig.Segments.Add(new ArcSegment(q0, new Size(inner, inner), 0, sweepDeg > 180, SweepDirection.Counterclockwise, true));
        }
        var g = new PathGeometry();
        g.Figures.Add(fig);
        return g;
    }

    /// <summary>A round number at or above <paramref name="v"/> for the top of a chart's scale.</summary>
    public static double Nice(double v)
    {
        if (v <= 0) return 1;
        double mag = Math.Pow(10, Math.Floor(Math.Log10(v)));
        foreach (var step in new[] { 1, 1.2, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10 })
            if (step * mag >= v - 1e-9) return step * mag;
        return 10 * mag;
    }

    // ----- Illustrations (drawn, so the sample decks need no image files) -----

    public static FrameworkElement Illustration(PictureKind kind)
    {
        const double w = 504, h = 608;
        var c = new Canvas { Width = w, Height = h, ClipToBounds = true };
        void PolyFill(string fill, params double[] xy)
        {
            var p = new Polygon { Fill = B(fill) };
            for (int i = 0; i + 1 < xy.Length; i += 2) p.Points.Add(new Point(xy[i], xy[i + 1]));
            c.Children.Add(p);
        }
        void Sky(string topHex, string bottomHex) => c.Children.Add(new Rectangle { Width = w, Height = h, Fill = new LinearGradientBrush(ColorTokens.Parse(topHex), ColorTokens.Parse(bottomHex), 90) });
        void Circle(string fill, double cx, double cy, double d, double opacity = 1) => Add(c, new Ellipse { Width = d, Height = d, Fill = B(fill, opacity) }, cx - d / 2, cy - d / 2);

        switch (kind)
        {
            case PictureKind.Mountains:
                Sky("#7EC8F0", "#FCE7C8");
                Circle("#FFE08A", 360, 170, 110);
                PolyFill("#7D8FB3", 0, 420, 140, 230, 260, 380, 360, 260, 504, 420, 504, h, 0, h);
                PolyFill("#FFFFFF", 140, 230, 112, 268, 132, 262, 150, 280, 168, 258);
                PolyFill("#4D6A8C", 0, 470, 180, 330, 330, 470, 420, 400, 504, 470, 504, h, 0, h);
                PolyFill("#2F7A57", 0, 520, 504, 500, 504, h, 0, h);
                break;
            case PictureKind.Lake:
                Sky("#9AD7F5", "#FFF1D6");
                Circle("#FFD66B", 120, 150, 96);
                PolyFill("#6FA37F", 0, 330, 120, 250, 230, 320, 340, 230, 504, 320, 504, 380, 0, 380);
                Add(c, new Rectangle { Width = w, Height = 150, Fill = new LinearGradientBrush(ColorTokens.Parse("#4FA3D1"), ColorTokens.Parse("#2C6E99"), 90) }, 0, 370);
                for (int i = 0; i < 6; i++) Add(c, new Rectangle { Width = 60 + i * 9 % 40, Height = 3, Fill = B("#FFFFFF", 0.5), RadiusX = 1.5, RadiusY = 1.5 }, 40 + i * 74 % 400, 400 + i * 19);
                PolyFill("#E9D7A8", 0, 500, 504, 470, 504, h, 0, h);
                foreach (var (tx, ty, ts) in new (double X, double Y, double S)[] { (60.0, 330.0, 1.0), (110.0, 345.0, 0.8), (430.0, 330.0, 1.1), (470.0, 350.0, 0.8) })
                {
                    Add(c, new Rectangle { Width = 8 * ts, Height = 30 * ts, Fill = B("#6B4A2B") }, tx - 4 * ts, ty);
                    PolyFill("#2F6E4A", tx, ty - 70 * ts, tx - 30 * ts, ty + 6, tx + 30 * ts, ty + 6);
                }
                PolyFill("#C8471F", 250, 450, 350, 450, 330, 468, 270, 468);
                break;
            case PictureKind.Space:
                c.Children.Add(new Rectangle { Width = w, Height = h, Fill = new LinearGradientBrush(ColorTokens.Parse("#05030F"), ColorTokens.Parse("#1C0F3D"), 90) });
                var starRng = new Random(3);
                for (int i = 0; i < 80; i++) Circle("#FFFFFF", starRng.NextDouble() * w, starRng.NextDouble() * h, starRng.NextDouble() < 0.15 ? 3.5 : 1.8, 0.4 + starRng.NextDouble() * 0.6);
                var sun = new Ellipse { Width = 300, Height = 300, Fill = new RadialGradientBrush(ColorTokens.Parse("#FFF3B0"), ColorTokens.Parse("#FF8A3D")) { GradientOrigin = new Point(0.4, 0.4) } };
                sun.Effect = new DropShadowEffect { Color = ColorTokens.Parse("#FFB347"), BlurRadius = 120, ShadowDepth = 0, Opacity = 0.9 };
                Add(c, sun, 100, 150);
                Circle("#C9B79C", 400, 470, 34);
                Circle("#4FA3D1", 80, 520, 22);
                Circle("#E07A4F", 450, 120, 16);
                break;
            case PictureKind.City:
                Sky("#2B3A67", "#F49D6E");
                Circle("#FFD9A0", 380, 300, 140, 0.9);
                var rnd = new Random(11);
                double bx = 0;
                while (bx < w)
                {
                    double bw = 40 + rnd.Next(0, 50), bh = 150 + rnd.Next(0, 260);
                    Add(c, new Rectangle { Width = bw - 4, Height = bh, Fill = B(rnd.Next(2) == 0 ? "#1B2340" : "#232D52") }, bx, h - bh);
                    for (double wy = h - bh + 16; wy < h - 20; wy += 22)
                        for (double wx = bx + 8; wx < bx + bw - 14; wx += 14)
                            if (rnd.NextDouble() < 0.45) Add(c, new Rectangle { Width = 6, Height = 9, Fill = B("#FFD27A", 0.85) }, wx, wy);
                    bx += bw;
                }
                break;
        }
        return new Viewbox { Stretch = Stretch.UniformToFill, Child = c };
    }
}
