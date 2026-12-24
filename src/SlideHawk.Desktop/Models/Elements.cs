using System.Text.Json.Serialization;
using System.Windows.Media;

namespace SlideHawk.Models;

/// <summary>Anything on a slide. Positions and sizes are in slide units (1280 × 720 for 16:9; 96 per inch).</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(TextFrame), "text")]
[JsonDerivedType(typeof(ShapeElement), "shape")]
[JsonDerivedType(typeof(PictureElement), "picture")]
[JsonDerivedType(typeof(TableElement), "table")]
[JsonDerivedType(typeof(ChartElement), "chart")]
[JsonDerivedType(typeof(MediaClip), "media")]
public abstract class SlideElement
{
    public string Id { get; set; } = Ids.New();
    public string Name { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; } = 200;
    public double H { get; set; } = 100;
    /// <summary>Degrees, clockwise.</summary>
    public double Rotation { get; set; }
    public bool FlipH { get; set; }
    public bool FlipV { get; set; }
    public double Opacity { get; set; } = 1;
    public bool Locked { get; set; }
    /// <summary>Placeholder role from the layout: "title", "subtitle", "body", "body2", "heading", "heading2", "big",
    /// "kicker", "chart", "picture", or "" for things you added yourself.</summary>
    public string Role { get; set; } = "";
    /// <summary>Description for screen readers and the accessibility checker.</summary>
    public string AltText { get; set; } = "";
    /// <summary>Ties copies of an element on duplicated slides together, so Morph moves it from one slide to the next.</summary>
    public string? MorphKey { get; set; }
    /// <summary>Clicking it in the slide show opens this: a web address, "mailto:", a file, or "slide:…" (see <see cref="Links"/>).</summary>
    public string? Link { get; set; }

    [JsonIgnore] public string MorphId => MorphKey ?? Id;

    [JsonIgnore] public abstract string KindName { get; }

    [JsonIgnore] public System.Windows.Rect Bounds => new(X, Y, Math.Max(0, W), Math.Max(0, H));

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? KindName : Name;
}

public enum TextAlign { Left, Center, Right, Justify }
public enum BulletKind { None, Bullet, Number }
public enum TextAnchor { Top, Middle, Bottom }

public sealed class TextRun
{
    public string Text { get; set; } = "";
    public bool Bold { get; set; }
    public bool Italic { get; set; }
    public bool Underline { get; set; }
    public bool Strike { get; set; }
    /// <summary>Slide units (px). Null uses the element's size.</summary>
    public double? Size { get; set; }
    /// <summary>Color token or #RRGGBB. Null uses the element's color.</summary>
    public string? Color { get; set; }
    /// <summary>"title", "body" or a font name. Null uses the element's font.</summary>
    public string? Font { get; set; }

    public TextRun Clone() => (TextRun)MemberwiseClone();
    public bool SameStyle(TextRun o) => Bold == o.Bold && Italic == o.Italic && Underline == o.Underline && Strike == o.Strike && Size == o.Size && Color == o.Color && Font == o.Font;
}

public sealed class TextPara
{
    public List<TextRun> Runs { get; set; } = [];
    public TextAlign Align { get; set; }
    public BulletKind Bullet { get; set; }
    /// <summary>Indent level 0–4.</summary>
    public int Level { get; set; }
    /// <summary>Line height as a multiple of the font size.</summary>
    public double LineSpacing { get; set; } = 1.2;
    /// <summary>Space after the paragraph as a multiple of the font size.</summary>
    public double SpaceAfter { get; set; } = 0.35;

    [JsonIgnore] public string Text => string.Concat(Runs.Select(r => r.Text));

    public TextPara Clone()
    {
        var p = (TextPara)MemberwiseClone();
        p.Runs = Runs.Select(r => r.Clone()).ToList();
        return p;
    }
}

/// <summary>A text box (and the base of shapes, which can hold text too).</summary>
public class TextFrame : SlideElement
{
    public List<TextPara> Paragraphs { get; set; } = [];
    /// <summary>Default size in slide units (px). 1 pt = 4/3 px.</summary>
    public double FontSize { get; set; } = 28;
    public string Color { get; set; } = "text";
    public string Font { get; set; } = "body";
    public bool Bold { get; set; }
    public bool Italic { get; set; }
    public TextAnchor Anchor { get; set; } = TextAnchor.Top;
    /// <summary>Box fill (null: none). Color token or #RRGGBB.</summary>
    public string? Fill { get; set; }
    public string? Line { get; set; }
    public double LineWidth { get; set; } = 2;
    public double Padding { get; set; } = 8;
    /// <summary>Shrink the text to fit the box when it's too long.</summary>
    public bool AutoFit { get; set; } = true;
    public bool Shadow { get; set; }

    [JsonIgnore] public override string KindName => Role switch { "title" => "Title", "subtitle" => "Subtitle", "" => "Text box", _ => "Text" };

    [JsonIgnore] public string PlainText => string.Join("\n", Paragraphs.Select(p => p.Text));
    [JsonIgnore] public bool HasText => Paragraphs.Any(p => p.Runs.Any(r => r.Text.Length > 0));

    /// <summary>What an empty placeholder says in the editor.</summary>
    [JsonIgnore]
    public string Prompt => Role switch
    {
        "title" => "Click to add title",
        "subtitle" => "Click to add subtitle",
        "body" or "body2" => "Click to add text",
        "heading" or "heading2" => "Click to add heading",
        "big" => "00",
        "kicker" => "01",
        _ => "",
    };

    /// <summary>Replaces the text, one paragraph per line, keeping the first paragraph's and run's formatting.</summary>
    public void SetText(string text, BulletKind? bullet = null)
    {
        var templatePara = Paragraphs.FirstOrDefault()?.Clone() ?? new TextPara();
        var templateRun = templatePara.Runs.FirstOrDefault()?.Clone() ?? new TextRun();
        templatePara.Runs.Clear();
        Paragraphs = text.Replace("\r\n", "\n").Split('\n').Select(line =>
        {
            var p = templatePara.Clone();
            if (bullet is BulletKind b) p.Bullet = b;
            var r = templateRun.Clone();
            r.Text = line;
            p.Runs.Add(r);
            return p;
        }).ToList();
    }

    /// <summary>Sets a run property on every run (when the whole box is selected rather than being edited).</summary>
    public void ForEachRun(Action<TextRun> change)
    {
        foreach (var p in Paragraphs) foreach (var r in p.Runs) change(r);
    }
}

public enum ShapeKind
{
    Rectangle, RoundRect, Ellipse, Triangle, RightTriangle, Diamond, Parallelogram, Trapezoid, Pentagon, Hexagon, Octagon,
    Star5, Star8, Heart, Plus, ArrowRight, ArrowLeft, ArrowUp, ArrowDown, ArrowLeftRight, Chevron, Callout, Cloud, Line, Arrow,
}

public sealed class ShapeElement : TextFrame
{
    public ShapeKind Shape { get; set; } = ShapeKind.Rectangle;
    /// <summary>Corner roundness for rounded rectangles (0–0.5 of the shorter side).</summary>
    public double Adjust { get; set; } = 0.18;
    /// <summary>Lines and arrows: draw from bottom-left to top-right instead.</summary>
    public bool LineUp { get; set; }

    public ShapeElement()
    {
        Fill = "accent";
        Color = "#FFFFFF";
        Anchor = TextAnchor.Middle;
        FontSize = 24;
        Padding = 12;
    }

    [JsonIgnore] public bool IsLine => Shape is ShapeKind.Line or ShapeKind.Arrow;

    [JsonIgnore]
    public override string KindName => Shape switch
    {
        ShapeKind.Line => "Line",
        ShapeKind.Arrow => "Arrow",
        _ => ShapeNames.Name(Shape),
    };
}

public static class ShapeNames
{
    public static string Name(ShapeKind k) => k switch
    {
        ShapeKind.RoundRect => "Rounded rectangle",
        ShapeKind.RightTriangle => "Right triangle",
        ShapeKind.Star5 => "Star",
        ShapeKind.Star8 => "8-point star",
        ShapeKind.ArrowRight => "Right arrow",
        ShapeKind.ArrowLeft => "Left arrow",
        ShapeKind.ArrowUp => "Up arrow",
        ShapeKind.ArrowDown => "Down arrow",
        ShapeKind.ArrowLeftRight => "Left-right arrow",
        ShapeKind.Callout => "Speech bubble",
        _ => System.Text.RegularExpressions.Regex.Replace(k.ToString(), "(?<=[a-z])([A-Z])", " $1").ToLowerInvariant() is var s && s.Length > 0 ? char.ToUpperInvariant(s[0]) + s[1..] : k.ToString(),
    };
}

public enum PictureFit { Crop, Fit, Stretch }

public sealed class PictureElement : SlideElement
{
    /// <summary>Key into <see cref="Presentation.Media"/>.</summary>
    public string? MediaId { get; set; }
    /// <summary>A drawn illustration, when there's no picture file.</summary>
    public PictureKind Illustration { get; set; }
    public PictureFit Fit { get; set; } = PictureFit.Crop;
    public double CornerRadius { get; set; }
    public string? Line { get; set; }
    public double LineWidth { get; set; } = 3;
    public bool Shadow { get; set; }

    [JsonIgnore] public override string KindName => Role == "picture" && MediaId == null && Illustration == PictureKind.None ? "Picture placeholder" : "Picture";
}

public enum MediaKind { Video, Audio }

/// <summary>A video or a sound on a slide. The file lives in <see cref="Presentation.Media"/>; the poster is a
/// picture shown when it isn't playing (a frame of the video, or nothing for sound).</summary>
public sealed class MediaClip : SlideElement
{
    public MediaKind Kind { get; set; } = MediaKind.Video;
    public string? MediaId { get; set; }
    public string? PosterId { get; set; }
    /// <summary>The original file name, shown in the editor.</summary>
    public string FileName { get; set; } = "";
    /// <summary>Starts playing when the slide comes up in the slide show (otherwise on click).</summary>
    public bool AutoPlay { get; set; } = true;
    public bool Loop { get; set; }
    /// <summary>Keeps playing on the following slides (audio only, like background music).</summary>
    public bool PlayAcrossSlides { get; set; }
    /// <summary>Hides the sound icon during the slide show.</summary>
    public bool HideDuringShow { get; set; }
    /// <summary>0 to 1.</summary>
    public double Volume { get; set; } = 0.8;
    /// <summary>Seconds trimmed from the start and end.</summary>
    public double TrimStart { get; set; }
    public double TrimEnd { get; set; }
    /// <summary>Length in seconds, when known.</summary>
    public double Length { get; set; }
    public double CornerRadius { get; set; }
    /// <summary>Recorded narration for the slide (played automatically, icon hidden, replaced when re-recorded).</summary>
    public bool IsNarration { get; set; }

    [JsonIgnore] public override string KindName => IsNarration ? "Narration" : Kind == MediaKind.Video ? "Video" : "Audio";
}

public sealed class TableElement : SlideElement
{
    public List<List<string>> Cells { get; set; } = [];
    public bool HeaderRow { get; set; } = true;
    public bool FirstColumn { get; set; }
    public bool Banded { get; set; } = true;
    public double FontSize { get; set; } = 22;
    /// <summary>Header color token.</summary>
    public string Accent { get; set; } = "accent";

    [JsonIgnore] public int Rows => Cells.Count;
    [JsonIgnore] public int Cols => Cells.Count == 0 ? 0 : Cells.Max(r => r.Count);
    [JsonIgnore] public override string KindName => "Table";

    public string Cell(int r, int c) => r < Cells.Count && c < Cells[r].Count ? Cells[r][c] : "";

    public static TableElement Create(int rows, int cols)
    {
        var t = new TableElement();
        for (int r = 0; r < rows; r++)
            t.Cells.Add(Enumerable.Range(0, cols).Select(c => r == 0 ? $"Column {c + 1}" : "").ToList());
        return t;
    }
}

public enum ChartKind { Column, Bar, Line, Area, Pie, Doughnut }

public sealed class ChartSeries
{
    public string Name { get; set; } = "Series 1";
    public List<double> Values { get; set; } = [];
    /// <summary>Null picks from the theme.</summary>
    public string? Color { get; set; }
}

public sealed class ChartElement : SlideElement
{
    public ChartKind Chart { get; set; } = ChartKind.Column;
    public List<string> Categories { get; set; } = [];
    public List<ChartSeries> Series { get; set; } = [];
    /// <summary>How values are written, e.g. "{0:0.#}k" or "${0:N0}K".</summary>
    public string ValueFormat { get; set; } = "{0:0.##}";
    public bool ShowValues { get; set; } = true;
    public bool ShowLegend { get; set; }
    public bool ShowGridlines { get; set; } = true;
    /// <summary>Make the biggest value stand out in the second accent color (single-series charts).</summary>
    public bool HighlightMax { get; set; } = true;
    public double FontSize { get; set; } = 24;

    [JsonIgnore] public override string KindName => "Chart";

    public string Format(double v)
    {
        try { return string.Format(System.Globalization.CultureInfo.CurrentCulture, ValueFormat, v); }
        catch (FormatException) { return v.ToString("0.##"); }
    }

    public static ChartElement Sample(ChartKind kind = ChartKind.Column) => new()
    {
        Chart = kind,
        Categories = ["Category 1", "Category 2", "Category 3", "Category 4"],
        Series = kind is ChartKind.Pie or ChartKind.Doughnut
            ? [new ChartSeries { Name = "Sales", Values = [8.2, 3.2, 1.4, 1.2] }]
            : [new ChartSeries { Name = "Series 1", Values = [4.3, 2.5, 3.5, 4.5] }, new ChartSeries { Name = "Series 2", Values = [2.4, 4.4, 1.8, 2.8] }],
        ShowLegend = true,
        HighlightMax = false,
    };
}

/// <summary>
/// Colors on slides are either #RRGGBB or a theme token, so they follow the theme: text, muted, accent, accent2, bg,
/// bg2, surface. Tokens may carry a lightness change: "accent+40" (40% toward white) or "accent-30" (30% toward black).
/// </summary>
public static class ColorTokens
{
    public static readonly string[] Tokens = ["text", "muted", "accent", "accent2", "bg", "bg2", "surface"];

    public static string Label(string token) => token switch
    {
        "text" => "Text",
        "muted" => "Muted text",
        "accent" => "Accent",
        "accent2" => "Accent 2",
        "bg" => "Background",
        "bg2" => "Background 2",
        "surface" => "Surface",
        _ => token,
    };

    public static Color Resolve(string? value, DeckTheme t, string fallback = "text")
    {
        value ??= fallback;
        if (value.StartsWith('#')) return Parse(value);
        string token = value;
        double shift = 0;
        int i = value.IndexOfAny(['+', '-']);
        if (i > 0 && double.TryParse(value[i..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s)) { token = value[..i]; shift = s / 100; }
        var c = Parse(token switch
        {
            "text" => t.Text,
            "muted" => t.Muted,
            "accent" => t.Accent,
            "accent2" => t.Accent2,
            "bg" => t.Background,
            "bg2" => t.Background2,
            "surface" => t.Surface,
            "white" => "#FFFFFF",
            "black" => "#000000",
            _ => t.Text,
        });
        return shift == 0 ? c : Shift(c, shift);
    }

    public static Color Shift(Color c, double amount)
    {
        if (amount > 0) return Color.FromRgb(Mix(c.R, 255, amount), Mix(c.G, 255, amount), Mix(c.B, 255, amount));
        return Color.FromRgb(Mix(c.R, 0, -amount), Mix(c.G, 0, -amount), Mix(c.B, 0, -amount));
    }

    private static byte Mix(byte a, byte b, double t) => (byte)Math.Round(a + (b - a) * Math.Clamp(t, 0, 1));

    public static Color Parse(string hex)
    {
        try
        {
            hex = hex.TrimStart('#');
            if (hex.Length == 3) hex = string.Concat(hex.Select(ch => $"{ch}{ch}"));
            if (hex.Length == 8) hex = hex[2..];
            return Color.FromRgb(Convert.ToByte(hex[..2], 16), Convert.ToByte(hex[2..4], 16), Convert.ToByte(hex[4..6], 16));
        }
        catch { return Colors.Magenta; }
    }

    public static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    /// <summary>Colors for chart series: accent, accent 2, then lighter and darker versions.</summary>
    public static Color SeriesColor(int i, DeckTheme t) => (i % 6) switch
    {
        0 => Resolve("accent", t),
        1 => Resolve("accent2", t),
        2 => Shift(Resolve("accent", t), t.IsDark ? 0.45 : -0.35),
        3 => Shift(Resolve("accent2", t), t.IsDark ? 0.45 : -0.35),
        4 => Resolve("muted", t),
        _ => Shift(Resolve("accent", t), 0.6),
    };

    /// <summary>A palette for the color pickers: theme tokens plus standard colors.</summary>
    public static readonly string[] Standard =
    [
        "#000000", "#404040", "#7F7F7F", "#BFBFBF", "#FFFFFF",
        "#C00000", "#E53935", "#F97316", "#F2A93B", "#FFD166",
        "#2E7D32", "#3E8E5E", "#0E8577", "#4FC3F7", "#2563EB",
        "#1E3A8A", "#7C3AED", "#B388FF", "#D81B60", "#6D4C41",
    ];
}
