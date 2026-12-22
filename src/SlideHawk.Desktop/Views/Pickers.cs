using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using SlideHawk.Models;

namespace SlideHawk.Views;

/// <summary>Drop-down pickers that open under a button: colors, layouts, shapes.</summary>
public static class Pickers
{
    /// <summary>Self-test hook: the last popup opened (so tests can close it).</summary>
    public static Popup? Last { get; private set; }

    public static Popup Open(FrameworkElement anchor, UIElement content, double maxHeight = 560)
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(6, 4, 14, 14),
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.22, Direction = 270 },
            Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = maxHeight, Content = content, Focusable = false },
        };
        card.SetResourceReference(Border.BackgroundProperty, "Brush.Surface");
        card.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        var popup = new Popup { PlacementTarget = anchor, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, Child = card, PopupAnimation = PopupAnimation.Fade };
        Last = popup;
        popup.IsOpen = true;
        return popup;
    }

    private static TextBlock Heading(string text) => new()
    {
        Text = text.ToUpperInvariant(), Style = Ui.S("SectionLabel"), Margin = new Thickness(0, 4, 0, 8),
    };

    // ----- Colors -----

    public static readonly string[] ToneSteps = ["", "+70", "+45", "-25", "-50"];
    public static readonly string[] ThemeTokens = ["text", "muted", "accent", "accent2", "bg", "surface"];

    /// <summary>Theme colors (with lighter and darker tones), standard colors, "No color" and a custom color.</summary>
    public static void PickColor(FrameworkElement anchor, DeckTheme theme, Action<string?> pick, bool allowNone = false, string noneLabel = "No fill")
    {
        Popup? popup = null;
        var sp = new StackPanel { Width = 6 * 30 };
        void Done(string? value) { if (popup != null) popup.IsOpen = false; pick(value); }
        sp.Children.Add(Heading("Theme colors"));
        var grid = new UniformGrid { Columns = 6 };
        foreach (var step in ToneSteps)
            foreach (var token in ThemeTokens)
            {
                string value = token + step;
                grid.Children.Add(Swatch(ColorTokens.Resolve(value, theme), $"{ColorTokens.Label(token)}{(step == "" ? "" : step.StartsWith('+') ? $", lighter {step[1..]}%" : $", darker {step[1..]}%")}", () => Done(value), step == "" ? 24 : 18));
            }
        sp.Children.Add(grid);
        sp.Children.Add(Heading("Standard colors").Also(h => h.Margin = new Thickness(0, 12, 0, 8)));
        var std = new UniformGrid { Columns = 5, Width = 5 * 30, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var hex in ColorTokens.Standard) std.Children.Add(Swatch(ColorTokens.Parse(hex), hex, () => Done(hex), 24));
        sp.Children.Add(std);
        var row = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        if (allowNone)
        {
            var none = new Button { Style = Ui.S("GhostButton"), Content = noneLabel, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 0, 6) };
            none.Click += (_, _) => Done(null);
            row.Children.Add(none);
        }
        var custom = new Button { Style = Ui.S("GhostButton"), Content = "Custom color…", HorizontalAlignment = HorizontalAlignment.Stretch };
        custom.Click += (_, _) =>
        {
            if (popup != null) popup.IsOpen = false;
            var hex = HawkDialog.Input("Custom color", "Type a color as a hex code, like #2563EB.", "#", "Use color", glyph: Ic.Color);
            if (hex == null) return;
            hex = hex.Trim();
            if (!hex.StartsWith('#')) hex = "#" + hex;
            if (System.Text.RegularExpressions.Regex.IsMatch(hex, "^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6})$")) pick(hex.ToUpperInvariant());
            else HawkDialog.Error("That's not a color", "Use six hex digits after #, for example #2563EB.");
        };
        row.Children.Add(custom);
        sp.Children.Add(row);
        popup = Open(anchor, sp);
    }

    private static Button Swatch(Color c, string tooltip, Action click, double size)
    {
        var b = new Button
        {
            Width = 26, Height = 26, Padding = new Thickness(0), Margin = new Thickness(2), ToolTip = tooltip, Style = Ui.S("BaseButton"), MinHeight = 0, MinWidth = 0,
            Content = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(c), BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(60, 0, 0, 0)), BorderThickness = new Thickness(1) },
        };
        System.Windows.Automation.AutomationProperties.SetName(b, tooltip);
        b.Click += (_, _) => click();
        return b;
    }

    // ----- Layouts -----

    public static void PickLayout(FrameworkElement anchor, Presentation p, Action<SlideLayout> pick, string title = "Choose a layout")
    {
        Popup? popup = null;
        var sp = new StackPanel { Width = 4 * 156 };
        sp.Children.Add(Heading(title));
        var grid = new UniformGrid { Columns = 4 };
        foreach (var layout in SlideFactory.Layouts)
        {
            var temp = SlideFactory.Create(layout, p);
            var holder = new Presentation { Theme = p.Theme, Width = p.Width, Height = p.Height, Slides = [temp] }.Renumber();
            var item = new StackPanel { Margin = new Thickness(4, 4, 4, 10) };
            var b = new Button { Style = Ui.S("CardButton"), ToolTip = SlideFactory.LayoutName(layout) };
            b.Content = new Border { CornerRadius = new CornerRadius(6), ClipToBounds = true, Child = SlideRenderer.View(temp, 140, null, editing: true) };
            b.Click += (_, _) => { if (popup != null) popup.IsOpen = false; pick(layout); };
            System.Windows.Automation.AutomationProperties.SetName(b, SlideFactory.LayoutName(layout));
            item.Children.Add(b);
            item.Children.Add(Ui.Text(SlideFactory.LayoutName(layout), size: 12).Also(t => { t.Margin = new Thickness(2, 5, 0, 0); t.HorizontalAlignment = HorizontalAlignment.Center; }));
            grid.Children.Add(item);
            GC.KeepAlive(holder);
        }
        sp.Children.Add(grid);
        popup = Open(anchor, sp, 620);
    }

    // ----- Shapes -----

    public static readonly (string Group, ShapeKind[] Kinds)[] ShapeGroups =
    [
        ("Lines", new ShapeKind[] { ShapeKind.Line, ShapeKind.Arrow }),
        ("Basic shapes", new ShapeKind[] { ShapeKind.Rectangle, ShapeKind.RoundRect, ShapeKind.Ellipse, ShapeKind.Triangle, ShapeKind.RightTriangle, ShapeKind.Diamond, ShapeKind.Parallelogram, ShapeKind.Trapezoid, ShapeKind.Pentagon, ShapeKind.Hexagon, ShapeKind.Octagon, ShapeKind.Heart, ShapeKind.Plus, ShapeKind.Cloud }),
        ("Arrows", new ShapeKind[] { ShapeKind.ArrowRight, ShapeKind.ArrowLeft, ShapeKind.ArrowUp, ShapeKind.ArrowDown, ShapeKind.ArrowLeftRight, ShapeKind.Chevron }),
        ("Stars and callouts", new ShapeKind[] { ShapeKind.Star5, ShapeKind.Star8, ShapeKind.Callout }),
    ];

    /// <summary>Picks a shape to draw ("text" for a text box).</summary>
    public static void PickShape(FrameworkElement anchor, Action<string> pick)
    {
        Popup? popup = null;
        var sp = new StackPanel { Width = 7 * 40 };
        var fg = (Brush)Application.Current.FindResource("Brush.Text");
        foreach (var (group, kinds) in ShapeGroups)
        {
            sp.Children.Add(Heading(group).Also(h => h.Margin = new Thickness(0, sp.Children.Count == 0 ? 0 : 10, 0, 6)));
            var wrap = new WrapPanel();
            foreach (var k in kinds)
            {
                var kind = k;
                bool line = kind is ShapeKind.Line or ShapeKind.Arrow;
                var path = new Path
                {
                    Data = SlideRenderer.ShapeGeometry(kind, 24, line ? 24 : 18, 0.25),
                    Stroke = fg, StrokeThickness = line ? 2 : 1.4, Fill = line && kind == ShapeKind.Arrow ? fg : null,
                    Width = 26, Height = 26, Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(1, line ? 1 : 4, 0, 0),
                };
                var b = new Button { Style = Ui.S("BaseButton"), Width = 38, Height = 38, Padding = new Thickness(5), Content = path, ToolTip = ShapeNames.Name(kind) };
                System.Windows.Automation.AutomationProperties.SetName(b, ShapeNames.Name(kind));
                b.Click += (_, _) => { if (popup != null) popup.IsOpen = false; pick(kind.ToString()); };
                wrap.Children.Add(b);
            }
            sp.Children.Add(wrap);
        }
        var text = new Button { Style = Ui.S("GhostButton"), Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch };
        text.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Ui.Icon(Ic.TextBox, 15).Also(i => i.Margin = new Thickness(0, 0, 7, 0)), new TextBlock { Text = "Text box", VerticalAlignment = VerticalAlignment.Center } } };
        text.Click += (_, _) => { if (popup != null) popup.IsOpen = false; pick("text"); };
        sp.Children.Add(text);
        popup = Open(anchor, sp);
    }

    // ----- Icons -----

    /// <summary>Every icon in the app's icon font, by name.</summary>
    public static IReadOnlyList<(string Name, string Glyph)> AllIcons { get; } =
        typeof(Ic).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (System.Text.RegularExpressions.Regex.Replace(f.Name, "(?<=[a-z])([A-Z])", " $1"), (string)f.GetRawConstantValue()!))
            .OrderBy(x => x.Item1)
            .ToList();

    /// <summary>Asks for an icon to insert. Returns (name, glyph) or null.</summary>
    public static (string Name, string Glyph)? PickIcon()
    {
        (string, string)? chosen = null;
        var root = new StackPanel { Width = 470 };
        var search = new TextBox { Margin = new Thickness(0, 0, 0, 10) };
        root.Children.Add(HawkDialog.Field("Search", search));
        var wrap = new WrapPanel();
        var scroll = new ScrollViewer { Height = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = wrap };
        root.Children.Add(scroll);
        var picked = Ui.Text("Pick an icon", muted: true, size: 12.5).Also(t => t.Margin = new Thickness(0, 8, 0, 0));
        root.Children.Add(picked);
        Button? selected = null;
        void Fill()
        {
            wrap.Children.Clear();
            var q = search.Text.Trim();
            foreach (var (name, glyph) in AllIcons.Where(i => q.Length == 0 || i.Name.Contains(q, StringComparison.OrdinalIgnoreCase)))
            {
                var b = new Button { Style = Ui.S("BaseButton"), Width = 48, Height = 48, Padding = new Thickness(4), ToolTip = name, Content = Ui.Icon(glyph, 24) };
                b.SetResourceReference(Control.ForegroundProperty, "Brush.Text");
                var n = name; var g = glyph;
                b.Click += (_, _) =>
                {
                    if (selected != null) selected.ClearValue(Control.BackgroundProperty);
                    selected = b;
                    b.SetResourceReference(Control.BackgroundProperty, "Brush.AccentSoft");
                    chosen = (n, g);
                    picked.Text = n;
                };
                wrap.Children.Add(b);
            }
        }
        search.TextChanged += (_, _) => Fill();
        Fill();
        if (HawkDialog.AutoAnswer != null) chosen = AllIcons.FirstOrDefault(i => i.Name == "Star");
        bool ok = HawkDialog.Form("Insert an icon", "Icons are added as pictures in the theme's accent color.", root, "Insert", Ic.Icons,
            validate: () => { if (chosen == null) { picked.Text = "Pick an icon first."; return false; } return true; });
        return ok ? chosen : null;
    }
}
