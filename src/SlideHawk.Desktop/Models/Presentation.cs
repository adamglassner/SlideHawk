using System.Text.Json.Serialization;

namespace SlideHawk.Models;

/// <summary>The layouts New slide and Layout offer. Each one places its own placeholders (Models/SlideFactory.cs).</summary>
public enum SlideLayout { Title, Agenda, Content, TwoColumn, Section, BigNumber, Chart, Picture, Quote, Closing, TitleOnly, Blank, Comparison }

public enum TransitionKind { None, Fade, Push, Wipe, Zoom, Morph }

/// <summary>Background decoration drawn behind every slide of a theme.</summary>
public enum ThemeDecor { None, Orbs, Band, Stars, Corner }

/// <summary>A drawn illustration a picture can show instead of a photo (the samples use them).</summary>
public enum PictureKind { None, Mountains, Lake, Space, City }

/// <summary>
/// A presentation theme: colors, fonts and decoration. Elements can use a color token ("accent", "text"…) instead of a
/// fixed color, so changing the theme recolors them. Slides draw in their theme whatever the app's light/dark mode.
/// </summary>
public sealed class DeckTheme
{
    public string Name { get; set; } = "Theme";
    public string Background { get; set; } = "#FFFFFF";
    public string Background2 { get; set; } = "#F4F6FA";
    /// <summary>Cards, table bands and chart tracks.</summary>
    public string Surface { get; set; } = "#E9EEF6";
    public string Text { get; set; } = "#111827";
    public string Muted { get; set; } = "#6B7280";
    public string Accent { get; set; } = "#2563EB";
    public string Accent2 { get; set; } = "#F97316";
    public string TitleFont { get; set; } = "Segoe UI Variable Display, Segoe UI";
    public string BodyFont { get; set; } = "Segoe UI";
    public ThemeDecor Decor { get; set; }

    public DeckTheme Clone() => (DeckTheme)MemberwiseClone();

    /// <summary>True when text on the background is light (a dark theme).</summary>
    [JsonIgnore]
    public bool IsDark
    {
        get
        {
            var c = ColorTokens.Parse(Background);
            return c.R * 0.299 + c.G * 0.587 + c.B * 0.114 < 140;
        }
    }
}

public sealed class SlideBackground
{
    /// <summary>"Solid", "Gradient" or "Picture".</summary>
    public string Kind { get; set; } = "Solid";
    public string Color { get; set; } = "bg";
    public string Color2 { get; set; } = "bg2";
    public double Angle { get; set; } = 45;
    public string? MediaId { get; set; }
    /// <summary>Hide the theme's decoration (orbs, stars…) on this slide.</summary>
    public bool HideDecor { get; set; }

    public SlideBackground Clone() => (SlideBackground)MemberwiseClone();
}

/// <summary>A picture or other file stored inside the presentation.</summary>
public sealed class MediaItem
{
    public string Extension { get; set; } = ".png";
    [JsonIgnore] public byte[] Data { get; set; } = [];
}

public sealed class Slide
{
    public string Id { get; set; } = Ids.New();
    public SlideLayout Layout { get; set; } = SlideLayout.Content;
    public List<SlideElement> Elements { get; set; } = [];
    /// <summary>Null uses the theme's background.</summary>
    public SlideBackground? Background { get; set; }
    public string Notes { get; set; } = "";
    public TransitionKind Transition { get; set; } = TransitionKind.Fade;
    /// <summary>Seconds.</summary>
    public double TransitionDuration { get; set; } = 0.5;
    public bool AdvanceOnClick { get; set; } = true;
    /// <summary>Move on by itself after this many seconds (null: wait for a click).</summary>
    public double? AdvanceAfter { get; set; }
    public bool Hidden { get; set; }
    /// <summary>When set, a new section with this name starts at this slide.</summary>
    public string? SectionName { get; set; }
    /// <summary>Played in order; see <see cref="Models.Animations.Steps"/>.</summary>
    public List<SlideAnimation> Animations { get; set; } = [];

    // Filled in by Presentation.Renumber
    [JsonIgnore] public Presentation Presentation { get; internal set; } = null!;
    [JsonIgnore] public int Number { get; internal set; }
    [JsonIgnore] public string Section { get; internal set; } = "";
    [JsonIgnore] public int Index => Number - 1;

    [JsonIgnore] public Slide? Next => Presentation != null && Number < Presentation.Slides.Count ? Presentation.Slides[Number] : null;
    [JsonIgnore] public Slide? Previous => Presentation != null && Number > 1 ? Presentation.Slides[Number - 2] : null;

    /// <summary>The title placeholder (or the first text) on the slide.</summary>
    [JsonIgnore]
    public TextFrame? TitleElement => Elements.OfType<TextFrame>().FirstOrDefault(e => e.Role == "title");

    [JsonIgnore]
    public string Title
    {
        get
        {
            var t = TitleElement?.PlainText.Trim();
            if (!string.IsNullOrEmpty(t)) return t.Replace('\n', ' ');
            var big = Elements.OfType<TextFrame>().FirstOrDefault(e => e.Role == "big")?.PlainText.Trim();
            var first = Elements.OfType<TextFrame>().Where(e => e is not ShapeElement || e.HasText).Select(e => e.PlainText.Trim()).FirstOrDefault(s => s.Length > 0);
            return big ?? first?.Split('\n')[0] ?? "";
        }
    }

    /// <summary>A one-line label for thumbnails, the outline and the presenter view.</summary>
    [JsonIgnore]
    public string Label
    {
        get
        {
            if (Layout == SlideLayout.BigNumber)
            {
                var big = Elements.OfType<TextFrame>().FirstOrDefault(e => e.Role == "big")?.PlainText.Trim();
                var title = TitleElement?.PlainText.Trim();
                if (!string.IsNullOrEmpty(big)) return $"{big} {title}".Trim();
            }
            var t = Title;
            return string.IsNullOrWhiteSpace(t) ? $"Slide {Number}" : t;
        }
    }

    [JsonIgnore]
    public string LayoutName => SlideFactory.LayoutName(Layout);

    public SlideElement? Find(string id) => Elements.FirstOrDefault(e => e.Id == id);
}

/// <summary>A whole presentation: its slides, theme, size and the pictures inside it.</summary>
public sealed class Presentation
{
    public const double DefaultWidth = 1280, DefaultHeight = 720;

    public string Title { get; set; } = "Presentation";
    public string Author { get; set; } = "";
    public string Category { get; set; } = "";
    public string Description { get; set; } = "";
    public DeckTheme Theme { get; set; } = SampleDecks.Paper.Clone();
    /// <summary>Slide size in SlideHawk units (96 per inch): 1280 × 720 is 16:9, 960 × 720 is 4:3.</summary>
    public double Width { get; set; } = DefaultWidth;
    public double Height { get; set; } = DefaultHeight;
    public List<Slide> Slides { get; set; } = [];
    public Dictionary<string, MediaItem> Media { get; set; } = [];
    public DateTime Created { get; set; } = DateTime.Now;
    public DateTime Edited { get; set; } = DateTime.Now;
    /// <summary>Show the slide show in a loop until Esc (kiosk).</summary>
    public bool Loop { get; set; }
    /// <summary>Slides with a time move on by themselves in the show (Slide Show › Use timings).</summary>
    public bool UseTimings { get; set; } = true;
    public List<Comment> Comments { get; set; } = [];
    public FooterSettings Footer { get; set; } = new();

    /// <summary>Sets every slide's number, section and back-pointer. Call after adding, removing or moving slides.</summary>
    public Presentation Renumber()
    {
        string section = "Default section";
        bool anyNamed = Slides.Any(s => !string.IsNullOrEmpty(s.SectionName));
        for (int i = 0; i < Slides.Count; i++)
        {
            var s = Slides[i];
            s.Presentation = this;
            s.Number = i + 1;
            if (!string.IsNullOrEmpty(s.SectionName)) section = s.SectionName!;
            s.Section = anyNamed ? section : "";
        }
        return this;
    }

    [JsonIgnore] public bool HasSections => Slides.Any(s => !string.IsNullOrEmpty(s.SectionName));

    /// <summary>Slides grouped by section (one unnamed group when there are no sections).</summary>
    public IEnumerable<IGrouping<string, Slide>> Sections => Slides.GroupBy(s => s.Section);

    [JsonIgnore] public bool IsWide => Width / Height > 1.5;
    [JsonIgnore] public string SizeName => Math.Abs(Width / Height - 16.0 / 9) < 0.01 ? "Widescreen (16:9)" : Math.Abs(Width / Height - 4.0 / 3) < 0.01 ? "Standard (4:3)" : $"{Width / 96:0.##} × {Height / 96:0.##} in";

    /// <summary>About one minute per slide, the usual rule of thumb.</summary>
    [JsonIgnore] public string Duration => $"about {Math.Max(1, Slides.Count(s => !s.Hidden))} min";

    [JsonIgnore]
    public string EditedText
    {
        get
        {
            int days = (DateTime.Today - Edited.Date).Days;
            return days switch { 0 => "Edited today", 1 => "Edited yesterday", < 7 and > 0 => $"Edited {days} days ago", _ => $"Edited {Edited:MMM d}" };
        }
    }

    /// <summary>Stores a picture (or other file) once, by content, and returns its id.</summary>
    public string AddMedia(byte[] data, string extension)
    {
        string id = Ids.Hash(data);
        if (!Media.ContainsKey(id)) Media[id] = new MediaItem { Extension = extension.StartsWith('.') ? extension.ToLowerInvariant() : "." + extension.ToLowerInvariant(), Data = data };
        return id;
    }

    public byte[]? MediaData(string? id) => id != null && Media.TryGetValue(id, out var m) ? m.Data : null;

    /// <summary>Every media file an element uses (picture, video, sound, poster).</summary>
    public static IEnumerable<string> MediaIds(SlideElement e)
    {
        if (e is PictureElement { MediaId: string m }) yield return m;
        if (e is MediaClip me)
        {
            if (me.MediaId != null) yield return me.MediaId;
            if (me.PosterId != null) yield return me.PosterId;
        }
    }

    public void PruneMedia()
    {
        var used = new HashSet<string>();
        foreach (var s in Slides)
        {
            if (s.Background?.MediaId is string b) used.Add(b);
            foreach (var id in s.Elements.SelectMany(MediaIds)) used.Add(id);
        }
        foreach (var id in Media.Keys.Where(k => !used.Contains(k)).ToList()) Media.Remove(id);
    }
}

public static class Ids
{
    public static string New() => Guid.NewGuid().ToString("N")[..12];

    public static string Hash(byte[] data)
    {
        var h = System.Security.Cryptography.SHA256.HashData(data);
        return Convert.ToHexString(h, 0, 10).ToLowerInvariant();
    }
}
