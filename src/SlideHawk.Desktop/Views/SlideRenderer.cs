using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using SlideHawk.Models;

namespace SlideHawk.Views;

/// <summary>
/// Draws a slide as WPF elements on a fixed 1280 x 720 (16:9) surface in its deck's theme. Callers put it in a Viewbox
/// (<see cref="View"/>) so the same drawing works for thumbnails, the editor and the full-screen slide show.
/// </summary>
public static class SlideRenderer
{
    public const double W = 1280, H = 720;
    private const double Margin = 96;

    /// <summary>A slide scaled to <paramref name="width"/> (height follows 16:9). NaN width stretches to fit.</summary>
    public static Viewbox View(Slide slide, double width = double.NaN, DeckTheme? theme = null) => new()
    {
        Width = width,
        Height = double.IsNaN(width) ? double.NaN : width * H / W,
        Stretch = Stretch.Uniform,
        Child = Render(slide, theme),
        IsHitTestVisible = true,
    };

    public static FrameworkElement Render(Slide slide, DeckTheme? theme = null)
    {
        var t = theme ?? slide.Deck.Theme;
        var root = new Grid { Width = W, Height = H, ClipToBounds = true, SnapsToDevicePixels = true };
        root.Background = new LinearGradientBrush(C(t.Background), C(t.Background2), new Point(0, 0), new Point(1, 1));
        root.Children.Add(Decor(t, slide));
        root.Children.Add(slide.Layout switch
        {
            SlideLayout.Title => TitleSlide(slide, t),
            SlideLayout.Agenda => Agenda(slide, t),
            SlideLayout.Content => ContentSlide(slide, t),
            SlideLayout.TwoColumn => TwoColumn(slide, t),
            SlideLayout.Section => Section(slide, t),
            SlideLayout.BigNumber => BigNumber(slide, t),
            SlideLayout.Chart => Chart(slide, t),
            SlideLayout.Picture => PictureSlide(slide, t),
            SlideLayout.Quote => Quote(slide, t),
            _ => Closing(slide, t),
        });
        return root;
    }

    // ----- Helpers -----

    public static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    public static SolidColorBrush B(string hex, double opacity = 1)
    {
        var b = new SolidColorBrush(C(hex)) { Opacity = opacity };
        b.Freeze();
        return b;
    }

    private static TextBlock T(string text, DeckTheme t, double size, bool title = false, string? color = null, FontWeight? weight = null,
        TextAlignment align = TextAlignment.Left, bool italic = false) => new()
    {
        Text = text,
        FontSize = size,
        FontFamily = new FontFamily(title ? t.TitleFont : t.BodyFont),
        FontWeight = weight ?? (title ? FontWeights.Bold : FontWeights.Normal),
        FontStyle = italic ? FontStyles.Italic : FontStyles.Normal,
        Foreground = B(color ?? t.Text),
        TextWrapping = TextWrapping.Wrap,
        TextAlignment = align,
        LineHeight = size * 1.22,
        LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
    };

    private static Border AccentRule(DeckTheme t, double width = 84, double height = 7, HorizontalAlignment align = HorizontalAlignment.Left) => new()
    {
        Width = width, Height = height, CornerRadius = new CornerRadius(height / 2), Background = B(t.Accent),
        HorizontalAlignment = align, Margin = new Thickness(0, 18, 0, 0),
    };

    /// <summary>The slide title and rule used by most layouts.</summary>
    private static StackPanel Heading(Slide s, DeckTheme t)
    {
        var sp = new StackPanel();
        sp.Children.Add(T(s.Title, t, 54, title: true));
        sp.Children.Add(AccentRule(t));
        return sp;
    }

    private static Grid Frame(UIElement heading, UIElement body, double gap = 44)
    {
        var g = new Grid { Margin = new Thickness(Margin, 76, Margin, 70) };
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(gap) });
        g.RowDefinitions.Add(new RowDefinition());
        Grid.SetRow(heading, 0);
        Grid.SetRow(body, 2);
        g.Children.Add(heading);
        g.Children.Add(body);
        return g;
    }

    private static StackPanel BulletList(string[] items, DeckTheme t, double size = 31, double spacing = 22)
    {
        var sp = new StackPanel();
        foreach (var item in items)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, spacing) };
            var dot = new Ellipse { Width = 13, Height = 13, Fill = B(t.Accent), Margin = new Thickness(0, size * 0.42, 22, 0), VerticalAlignment = VerticalAlignment.Top };
            DockPanel.SetDock(dot, Dock.Left);
            row.Children.Add(dot);
            row.Children.Add(T(item, t, size));
            sp.Children.Add(row);
        }
        return sp;
    }

    // ----- Decoration -----

    private static FrameworkElement Decor(DeckTheme t, Slide s)
    {
        var c = new Canvas { Width = W, Height = H, IsHitTestVisible = false };
        bool hero = s.Layout is SlideLayout.Title or SlideLayout.Section or SlideLayout.Closing or SlideLayout.Quote;
        switch (t.Decor)
        {
            case ThemeDecor.Orbs:
                Add(c, new Ellipse { Width = 620, Height = 620, Fill = Radial(t.Accent, hero ? 0.30 : 0.16) }, hero ? 860 : 1000, hero ? -220 : -330);
                Add(c, new Ellipse { Width = 460, Height = 460, Fill = Radial(t.Accent2, hero ? 0.22 : 0.10) }, hero ? -150 : -230, hero ? 430 : 520);
                break;
            case ThemeDecor.Band:
                Add(c, new Rectangle { Width = W, Height = hero ? 22 : 12, Fill = B(t.Accent) }, 0, H - (hero ? 22 : 12));
                Add(c, new Rectangle { Width = hero ? 360 : 180, Height = hero ? 22 : 12, Fill = B(t.Accent2) }, W - (hero ? 360 : 180), H - (hero ? 22 : 12));
                if (hero) Add(c, new Ellipse { Width = 520, Height = 520, Fill = B(t.Accent, 0.08) }, 900, -200);
                break;
            case ThemeDecor.Stars:
                var r = new Random(7 + s.Number);
                for (int i = 0; i < (hero ? 90 : 55); i++)
                {
                    double size = r.NextDouble() < 0.12 ? 4 : r.NextDouble() < 0.5 ? 2.5 : 1.6;
                    Add(c, new Ellipse { Width = size, Height = size, Fill = B("#FFFFFF", 0.25 + r.NextDouble() * 0.6) }, r.NextDouble() * W, r.NextDouble() * H);
                }
                Add(c, new Ellipse { Width = 760, Height = 760, Fill = Radial(t.Accent, hero ? 0.28 : 0.14) }, 760, -260);
                break;
            case ThemeDecor.Corner:
                var tri = new Polygon { Fill = B(t.Accent, hero ? 1 : 0.95), Points = new PointCollection { new Point(W, 0), new Point(W, hero ? 260 : 120), new Point(W - (hero ? 260 : 120), 0) } };
                c.Children.Add(tri);
                var tri2 = new Polygon { Fill = B(t.Accent2), Points = new PointCollection { new Point(W, hero ? 270 : 128), new Point(W, hero ? 330 : 156), new Point(W - (hero ? 330 : 156), 0), new Point(W - (hero ? 270 : 128), 0) } };
                c.Children.Add(tri2);
                Add(c, new Rectangle { Width = hero ? 180 : 0, Height = 10, Fill = B(t.Accent) }, Margin, H - 80);
                break;
        }
        return c;
    }

    private static RadialGradientBrush Radial(string hex, double opacity)
    {
        var col = C(hex);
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

    // ----- Layouts -----

    private static FrameworkElement TitleSlide(Slide s, DeckTheme t)
    {
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Margin + 20, 0, Margin + 160, 30) };
        sp.Children.Add(T(s.Deck.Category.ToUpperInvariant(), t, 22, color: t.Accent, weight: FontWeights.SemiBold).Also(x => x.Margin = new Thickness(2, 0, 0, 22)));
        sp.Children.Add(T(s.Title, t, 92, title: true));
        sp.Children.Add(AccentRule(t, 120, 9).Also(r => r.Margin = new Thickness(2, 30, 0, 30)));
        sp.Children.Add(T(s.Subtitle, t, 34, color: t.Muted));
        return sp;
    }

    private static FrameworkElement Agenda(Slide s, DeckTheme t)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        int half = (s.Bullets.Length + 1) / 2;
        for (int i = 0; i < s.Bullets.Length; i++)
        {
            int col = i < half ? 0 : 2, row = i < half ? i : i - half;
            while (grid.RowDefinitions.Count <= row) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var item = new DockPanel { Margin = new Thickness(0, 0, 0, 30) };
            var num = new Border { Width = 66, Height = 66, CornerRadius = new CornerRadius(33), Background = B(t.Accent), Margin = new Thickness(0, 0, 24, 0) };
            num.Child = T($"{i + 1}", t, 30, title: true, color: t.Background, align: TextAlignment.Center).Also(x => { x.VerticalAlignment = VerticalAlignment.Center; x.HorizontalAlignment = HorizontalAlignment.Center; });
            DockPanel.SetDock(num, Dock.Left);
            item.Children.Add(num);
            item.Children.Add(T(s.Bullets[i], t, 32).Also(x => x.VerticalAlignment = VerticalAlignment.Center));
            Grid.SetColumn(item, col);
            Grid.SetRow(item, row);
            grid.Children.Add(item);
        }
        return Frame(Heading(s, t), grid, 56);
    }

    private static FrameworkElement ContentSlide(Slide s, DeckTheme t) => Frame(Heading(s, t), BulletList(s.Bullets, t).Also(b => b.Margin = new Thickness(6, 0, 120, 0)));

    private static FrameworkElement TwoColumn(Slide s, DeckTheme t)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(Column(s.LeftTitle, s.Bullets, t, t.Accent));
        grid.Children.Add(Column(s.RightTitle, s.Right, t, t.Accent2).Also(c => Grid.SetColumn(c, 2)));
        return Frame(Heading(s, t), grid, 40);
    }

    private static Border Column(string title, string[] items, DeckTheme t, string accent)
    {
        var sp = new StackPanel();
        sp.Children.Add(T(title, t, 34, title: true, color: accent).Also(x => x.Margin = new Thickness(0, 0, 0, 22)));
        sp.Children.Add(BulletList(items, t, 27, 14));
        return new Border
        {
            Background = B(t.Surface, 0.75), CornerRadius = new CornerRadius(22), Padding = new Thickness(40, 34, 36, 20),
            BorderBrush = B(accent), BorderThickness = new Thickness(0, 8, 0, 0), Child = sp,
        };
    }

    private static FrameworkElement Section(Slide s, DeckTheme t)
    {
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Margin + 20, 0, Margin, 20) };
        sp.Children.Add(T(s.Kicker, t, 150, title: true, color: t.Accent).Also(x => x.Opacity = 0.95));
        sp.Children.Add(T(s.Title, t, 78, title: true).Also(x => x.Margin = new Thickness(0, 6, 0, 0)));
        sp.Children.Add(T(s.Subtitle, t, 32, color: t.Muted).Also(x => x.Margin = new Thickness(0, 20, 0, 0)));
        return sp;
    }

    private static FrameworkElement BigNumber(Slide s, DeckTheme t)
    {
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(Margin, 0, Margin, 20) };
        var big = T(s.Big, t, 230, title: true, color: t.Accent, align: TextAlignment.Center);
        big.LineHeight = 240;
        sp.Children.Add(big);
        sp.Children.Add(T(s.Title, t, 48, title: true, align: TextAlignment.Center).Also(x => x.Margin = new Thickness(0, 4, 0, 0)));
        sp.Children.Add(AccentRule(t, 120, 8, HorizontalAlignment.Center).Also(r => { r.Background = B(t.Accent2); r.Margin = new Thickness(0, 28, 0, 28); }));
        sp.Children.Add(T(s.Subtitle, t, 28, color: t.Muted, align: TextAlignment.Center).Also(x => x.MaxWidth = 900));
        return sp;
    }

    /// <summary>A column chart with value labels, scaled to the largest value.</summary>
    private static FrameworkElement Chart(Slide s, DeckTheme t)
    {
        var heading = Heading(s, t);
        if (!string.IsNullOrEmpty(s.Subtitle)) heading.Children.Add(T(s.Subtitle, t, 24, color: t.Muted).Also(x => x.Margin = new Thickness(0, 18, 0, 0)));
        double max = s.ChartValues.Length > 0 ? s.ChartValues.Max() : 1;
        if (max <= 0) max = 1;
        var plot = new Grid();
        plot.RowDefinitions.Add(new RowDefinition());
        plot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        // Gridlines
        var lines = new Grid { IsHitTestVisible = false };
        for (int i = 0; i < 4; i++) lines.RowDefinitions.Add(new RowDefinition());
        for (int i = 0; i < 4; i++)
            lines.Children.Add(new Border { BorderBrush = B(t.Muted, 0.25), BorderThickness = new Thickness(0, 1, 0, 0) }.Also(b => Grid.SetRow(b, i)));
        lines.Children.Add(new Border { BorderBrush = B(t.Muted, 0.6), BorderThickness = new Thickness(0, 0, 0, 2) }.Also(b => Grid.SetRowSpan(b, 4)));
        plot.Children.Add(lines);
        int n = Math.Max(1, s.ChartValues.Length);
        var bars = new Grid();
        var labels = new Grid();
        for (int i = 0; i < n; i++)
        {
            bars.ColumnDefinitions.Add(new ColumnDefinition());
            labels.ColumnDefinitions.Add(new ColumnDefinition());
        }
        int top = Array.IndexOf(s.ChartValues, max);
        for (int i = 0; i < s.ChartValues.Length; i++)
        {
            double v = s.ChartValues[i];
            var cell = new Grid { Margin = new Thickness(n > 5 ? 14 : 34, 0, n > 5 ? 14 : 34, 0) };
            cell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Math.Max(0.0001, max - v), GridUnitType.Star) });
            cell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            cell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Math.Max(0.0001, v), GridUnitType.Star) });
            var value = T(string.Format(s.ValueFormat, v), t, n > 5 ? 22 : 28, weight: FontWeights.SemiBold, align: TextAlignment.Center);
            value.Margin = new Thickness(0, 0, 0, 8);
            Grid.SetRow(value, 1);
            cell.Children.Add(value);
            var bar = new Border
            {
                CornerRadius = new CornerRadius(12, 12, 0, 0),
                Background = new LinearGradientBrush(C(i == top ? t.Accent2 : t.Accent), Darker(C(i == top ? t.Accent2 : t.Accent)), 90),
                MinHeight = 4,
            };
            Grid.SetRow(bar, 2);
            cell.Children.Add(bar);
            Grid.SetColumn(cell, i);
            bars.Children.Add(cell);
            var label = T(i < s.ChartLabels.Length ? s.ChartLabels[i] : "", t, n > 5 ? 20 : 25, color: t.Muted, align: TextAlignment.Center);
            label.Margin = new Thickness(0, 14, 0, 0);
            label.TextWrapping = TextWrapping.NoWrap;
            Grid.SetColumn(label, i);
            labels.Children.Add(label);
        }
        plot.Children.Add(bars);
        Grid.SetRow(labels, 1);
        plot.Children.Add(labels);
        return Frame(heading, plot, 34);
    }

    private static FrameworkElement PictureSlide(Slide s, DeckTheme t)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(560) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        // Rounded clip for the drawing; the shadow sits on an outer border so the clip doesn't cut it off.
        var pic = new Border { Child = Illustration(s.Picture) };
        pic.SizeChanged += (_, e) => pic.Clip = new RectangleGeometry(new Rect(e.NewSize), 28, 28);
        var frame = new Border
        {
            Margin = new Thickness(56, 56, 0, 56), CornerRadius = new CornerRadius(28), Background = B(t.Surface), Child = pic,
            Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 8, Opacity = 0.3, Direction = 270 },
        };
        grid.Children.Add(frame);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(70, 0, Margin - 20, 0) };
        text.Children.Add(T(s.Title, t, 56, title: true));
        text.Children.Add(AccentRule(t).Also(r => r.Margin = new Thickness(0, 22, 0, 40)));
        text.Children.Add(BulletList(s.Bullets, t, 28, 20));
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        return grid;
    }

    private static FrameworkElement Quote(Slide s, DeckTheme t)
    {
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Margin + 60, 0, Margin + 60, 10) };
        sp.Children.Add(T("“", t, 220, title: true, color: t.Accent).Also(x => { x.LineHeight = 150; x.Margin = new Thickness(-8, 0, 0, -50); }));
        sp.Children.Add(T(s.Title, t, 56, title: true, italic: true, weight: FontWeights.SemiBold));
        sp.Children.Add(T(s.Subtitle, t, 30, color: t.Accent2, weight: FontWeights.SemiBold).Also(x => x.Margin = new Thickness(0, 34, 0, 0)));
        return sp;
    }

    private static FrameworkElement Closing(Slide s, DeckTheme t)
    {
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(Margin, 0, Margin, 20) };
        sp.Children.Add(T(s.Title, t, 110, title: true, align: TextAlignment.Center));
        sp.Children.Add(AccentRule(t, 140, 9, HorizontalAlignment.Center).Also(r => r.Margin = new Thickness(0, 30, 0, 30)));
        sp.Children.Add(T(s.Subtitle, t, 34, color: t.Muted, align: TextAlignment.Center).Also(x => x.MaxWidth = 960));
        return sp;
    }

    // ----- Illustrations (drawn, so the sample decks need no image files) -----

    public static FrameworkElement Illustration(PictureKind kind)
    {
        const double w = 504, h = 608;
        var c = new Canvas { Width = w, Height = h, ClipToBounds = true };
        void Poly(string fill, params double[] xy)
        {
            var p = new Polygon { Fill = B(fill) };
            for (int i = 0; i + 1 < xy.Length; i += 2) p.Points.Add(new Point(xy[i], xy[i + 1]));
            c.Children.Add(p);
        }
        void Sky(string top, string bottom) => c.Children.Add(new Rectangle { Width = w, Height = h, Fill = new LinearGradientBrush(C(top), C(bottom), 90) });
        void Circle(string fill, double cx, double cy, double d, double opacity = 1) => Add(c, new Ellipse { Width = d, Height = d, Fill = B(fill, opacity) }, cx - d / 2, cy - d / 2);

        switch (kind)
        {
            case PictureKind.Mountains:
                Sky("#7EC8F0", "#FCE7C8");
                Circle("#FFE08A", 360, 170, 110);
                Poly("#7D8FB3", 0, 420, 140, 230, 260, 380, 360, 260, 504, 420, 504, h, 0, h);
                Poly("#FFFFFF", 140, 230, 112, 268, 132, 262, 150, 280, 168, 258);
                Poly("#4D6A8C", 0, 470, 180, 330, 330, 470, 420, 400, 504, 470, 504, h, 0, h);
                Poly("#2F7A57", 0, 520, 504, 500, 504, h, 0, h);
                break;
            case PictureKind.Lake:
                Sky("#9AD7F5", "#FFF1D6");
                Circle("#FFD66B", 120, 150, 96);
                Poly("#6FA37F", 0, 330, 120, 250, 230, 320, 340, 230, 504, 320, 504, 380, 0, 380);
                c.Children.Add(new Rectangle { Width = w, Height = 150, Fill = new LinearGradientBrush(C("#4FA3D1"), C("#2C6E99"), 90) }.Also(rect => Canvas.SetTop(rect, 370)));
                for (int i = 0; i < 6; i++) Add(c, new Rectangle { Width = 60 + i * 9 % 40, Height = 3, Fill = B("#FFFFFF", 0.5), RadiusX = 1.5, RadiusY = 1.5 }, 40 + i * 74 % 400, 400 + i * 19);
                Poly("#E9D7A8", 0, 500, 504, 470, 504, h, 0, h);
                foreach (var (tx, ty, ts) in new (double X, double Y, double S)[] { (60.0, 330.0, 1.0), (110.0, 345.0, 0.8), (430.0, 330.0, 1.1), (470.0, 350.0, 0.8) })
                {
                    Add(c, new Rectangle { Width = 8 * ts, Height = 30 * ts, Fill = B("#6B4A2B") }, tx - 4 * ts, ty);
                    Poly("#2F6E4A", tx, ty - 70 * ts, tx - 30 * ts, ty + 6, tx + 30 * ts, ty + 6);
                }
                // Canoe
                Poly("#C8471F", 250, 450, 350, 450, 330, 468, 270, 468);
                break;
            case PictureKind.Space:
                c.Children.Add(new Rectangle { Width = w, Height = h, Fill = new LinearGradientBrush(C("#05030F"), C("#1C0F3D"), 90) });
                var starRng = new Random(3);
                for (int i = 0; i < 80; i++) Circle("#FFFFFF", starRng.NextDouble() * w, starRng.NextDouble() * h, starRng.NextDouble() < 0.15 ? 3.5 : 1.8, 0.4 + starRng.NextDouble() * 0.6);
                var sun = new Ellipse { Width = 300, Height = 300 };
                sun.Fill = new RadialGradientBrush(C("#FFF3B0"), C("#FF8A3D")) { GradientOrigin = new Point(0.4, 0.4) };
                sun.Effect = new DropShadowEffect { Color = C("#FFB347"), BlurRadius = 120, ShadowDepth = 0, Opacity = 0.9 };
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

    private static Color Darker(Color c, double f = 0.82) => Color.FromRgb((byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));
}
