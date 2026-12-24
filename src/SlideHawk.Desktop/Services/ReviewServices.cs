using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SlideHawk.Models;

namespace SlideHawk.Services;

// ===================== Narration =====================

/// <summary>Records the microphone to a WAV file with Windows' built-in recorder (MCI), one take at a time.</summary>
public sealed class NarrationRecorder : IDisposable
{
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern int mciSendString(string command, StringBuilder? ret, int retLength, IntPtr callback);
    [DllImport("winmm.dll")] private static extern int waveInGetNumDevs();

    private const string Alias = "slidehawkrec";
    public bool IsRecording { get; private set; }

    /// <summary>True when Windows has at least one recording device.</summary>
    public static bool HasMicrophone
    {
        get { try { return waveInGetNumDevs() > 0; } catch { return false; } }
    }

    private static int Send(string cmd)
    {
        try { return mciSendString(cmd, null, 0, IntPtr.Zero); } catch { return -1; }
    }

    public bool Start()
    {
        if (IsRecording) return true;
        Send($"close {Alias}");
        if (Send($"open new type waveaudio alias {Alias}") != 0) return false;
        Send($"set {Alias} bitspersample 16 samplespersec 22050 channels 1 bytespersec 44100 alignment 2");
        IsRecording = Send($"record {Alias}") == 0;
        if (!IsRecording) Send($"close {Alias}");
        return IsRecording;
    }

    /// <summary>Stops and returns the WAV file's bytes (null if nothing was recorded).</summary>
    public byte[]? Stop()
    {
        if (!IsRecording) return null;
        IsRecording = false;
        Send($"stop {Alias}");
        var path = Path.Combine(Path.GetTempPath(), $"slidehawk-take-{Guid.NewGuid():N}.wav");
        try
        {
            if (Send($"save {Alias} \"{path}\"") != 0) return null;
            var bytes = File.Exists(path) ? File.ReadAllBytes(path) : null;
            return bytes is { Length: > 1000 } ? bytes : null;
        }
        finally
        {
            Send($"close {Alias}");
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }

    public void Cancel()
    {
        if (!IsRecording) return;
        IsRecording = false;
        Send($"stop {Alias}");
        Send($"close {Alias}");
    }

    public void Dispose() => Cancel();

    /// <summary>Length in seconds of a 16-bit PCM WAV (from its header).</summary>
    public static double WavSeconds(byte[] wav)
    {
        if (wav.Length < 44) return 0;
        int byteRate = BitConverter.ToInt32(wav, 28);
        return byteRate > 0 ? (wav.Length - 44) / (double)byteRate : 0;
    }

    /// <summary>A silent WAV of the given length (for tests and as a placeholder).</summary>
    public static byte[] SilentWav(double seconds)
    {
        int rate = 22050, bytes = (int)(rate * 2 * seconds);
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8.ToArray()); w.Write(36 + bytes); w.Write("WAVE"u8.ToArray());
        w.Write("fmt "u8.ToArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8.ToArray()); w.Write(bytes); w.Write(new byte[bytes]);
        w.Flush();
        return ms.ToArray();
    }
}

public static class Narration
{
    public static MediaClip? Of(Slide s) => s.Elements.OfType<MediaClip>().FirstOrDefault(m => m.IsNarration);

    /// <summary>Puts a recording on a slide as its narration, replacing any earlier one.</summary>
    public static MediaClip Set(Presentation p, Slide s, byte[] wav)
    {
        s.Elements.RemoveAll(e => e is MediaClip { IsNarration: true });
        var id = p.AddMedia(wav, ".wav");
        var clip = new MediaClip
        {
            Kind = MediaKind.Audio, MediaId = id, IsNarration = true, Name = "Narration", FileName = $"Narration, slide {s.Number}.wav",
            AutoPlay = true, HideDuringShow = true, W = 56, H = 56, X = p.Width - 88, Y = p.Height - 88, Length = NarrationRecorder.WavSeconds(wav),
        };
        s.Elements.Add(clip);
        return clip;
    }

    public static int Clear(Presentation p, IEnumerable<Slide> slides) => slides.Sum(s => s.Elements.RemoveAll(e => e is MediaClip { IsNarration: true }));
}

// ===================== Version history =====================

public sealed class VersionInfo
{
    public string Path { get; init; } = "";
    public DateTime When { get; init; }
    public string Label { get; set; } = "";
    public long Size { get; init; }
}

/// <summary>Keeps a copy of a presentation each time it's saved (up to 40), so earlier versions can be opened or restored.</summary>
public static class VersionHistory
{
    public const int Keep = 40;
    public static string Root => Path.Combine(AppSettings.Root, "History");

    public static string FolderFor(string filePath)
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(filePath).ToLowerInvariant())))[..16];
        return Path.Combine(Root, key);
    }

    /// <summary>Stores a version unless it's the same as the latest one. Returns the version, or null if nothing changed.</summary>
    public static VersionInfo? Snapshot(Presentation p, string filePath, string label = "")
    {
        var folder = FolderFor(filePath);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "file.txt"), Path.GetFullPath(filePath));
        var json = DocJson.Serialize(p);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)))[..16];
        var latest = List(filePath).FirstOrDefault();
        if (latest != null && label.Length == 0 && File.Exists(latest.Path + ".hash") && File.ReadAllText(latest.Path + ".hash") == hash) return null;
        var when = DateTime.Now;
        var path = Path.Combine(folder, when.ToString("yyyyMMdd-HHmmss-fff") + PresentationFile.Extension);
        PresentationFile.Save(p, path);
        File.WriteAllText(path + ".hash", hash);
        if (label.Length > 0) File.WriteAllText(path + ".label", label);
        foreach (var old in List(filePath).Skip(Keep)) Delete(old);
        return new VersionInfo { Path = path, When = when, Label = label, Size = new FileInfo(path).Length };
    }

    public static List<VersionInfo> List(string? filePath)
    {
        if (filePath == null) return [];
        var folder = FolderFor(filePath);
        if (!Directory.Exists(folder)) return [];
        return Directory.GetFiles(folder, "*" + PresentationFile.Extension)
            .Select(f => new VersionInfo
            {
                Path = f, Size = new FileInfo(f).Length,
                When = DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f), "yyyyMMdd-HHmmss-fff", null, System.Globalization.DateTimeStyles.None, out var d) ? d : File.GetLastWriteTime(f),
                Label = File.Exists(f + ".label") ? File.ReadAllText(f + ".label") : "",
            })
            .OrderByDescending(v => v.When).ToList();
    }

    public static void Delete(VersionInfo v)
    {
        foreach (var f in new[] { v.Path, v.Path + ".hash", v.Path + ".label" })
            try { if (File.Exists(f)) File.Delete(f); } catch { }
    }

    public static void SetLabel(VersionInfo v, string label)
    {
        v.Label = label.Trim();
        if (v.Label.Length == 0) { if (File.Exists(v.Path + ".label")) File.Delete(v.Path + ".label"); }
        else File.WriteAllText(v.Path + ".label", v.Label);
    }
}

// ===================== Compare =====================

public enum DiffKind { Same, Changed, Added, Removed }

/// <summary>How one slide differs between your presentation and another one.</summary>
public sealed class SlideDiff
{
    public DiffKind Kind { get; init; }
    public Slide? Mine { get; init; }
    public Slide? Theirs { get; init; }
    public List<string> Changes { get; } = [];
    public bool Applied { get; set; }
}

public static class Compare
{
    /// <summary>Pairs slides by id (copies and versions of the same file), then by title, and lists what changed.</summary>
    public static List<SlideDiff> Run(Presentation mine, Presentation theirs)
    {
        var pairs = new Dictionary<Slide, Slide>(); // theirs -> mine
        var usedMine = new HashSet<Slide>();
        foreach (var t in theirs.Slides)
            if (mine.Slides.FirstOrDefault(m => m.Id == t.Id) is Slide m) { pairs[t] = m; usedMine.Add(m); }
        foreach (var t in theirs.Slides.Where(t => !pairs.ContainsKey(t)))
        {
            var m = mine.Slides.FirstOrDefault(m => !usedMine.Contains(m) && m.Title.Trim().Length > 0 && string.Equals(m.Title.Trim(), t.Title.Trim(), StringComparison.CurrentCultureIgnoreCase));
            if (m != null) { pairs[t] = m; usedMine.Add(m); }
        }
        var result = new List<SlideDiff>();
        foreach (var m in mine.Slides)
        {
            var t = pairs.FirstOrDefault(kv => kv.Value == m).Key;
            if (t == null) { result.Add(new SlideDiff { Kind = DiffKind.Removed, Mine = m }); continue; }
            var d = new SlideDiff { Kind = DiffKind.Same, Mine = m, Theirs = t };
            Describe(m, t, d.Changes);
            result.Add(d.Changes.Count == 0 ? d : new SlideDiff { Kind = DiffKind.Changed, Mine = m, Theirs = t }.Also(x => x.Changes.AddRange(d.Changes)));
        }
        // Their new slides go after the slide they follow
        foreach (var t in theirs.Slides.Where(t => !pairs.ContainsKey(t)))
        {
            var before = t.Previous;
            int at = result.Count;
            while (before != null)
            {
                int i = result.FindIndex(r => r.Theirs == before || r.Mine != null && pairs.TryGetValue(before, out var bm) && r.Mine == bm);
                if (i >= 0) { at = i + 1; break; }
                before = before.Previous;
            }
            if (t.Previous == null) at = 0;
            while (at < result.Count && result[at].Kind == DiffKind.Added) at++;
            result.Insert(Math.Min(at, result.Count), new SlideDiff { Kind = DiffKind.Added, Theirs = t });
        }
        return result;
    }

    private static T Also<T>(this T x, Action<T> a) { a(x); return x; }

    private static void Describe(Slide m, Slide t, List<string> changes)
    {
        if (m.Title.Trim() != t.Title.Trim()) changes.Add($"Title: \"{Short(m.Title)}\" → \"{Short(t.Title)}\"");
        var mt = Text(m);
        var tt = Text(t);
        var added = tt.Except(mt).ToList();
        var removed = mt.Except(tt).ToList();
        if (added.Count > 0) changes.Add($"Text added: {string.Join("; ", added.Take(3).Select(x => $"\"{Short(x)}\""))}{(added.Count > 3 ? $" and {added.Count - 3} more" : "")}");
        if (removed.Count > 0) changes.Add($"Text removed: {string.Join("; ", removed.Take(3).Select(x => $"\"{Short(x)}\""))}{(removed.Count > 3 ? $" and {removed.Count - 3} more" : "")}");
        if (m.Layout != t.Layout) changes.Add($"Layout: {SlideFactory.LayoutName(m.Layout)} → {SlideFactory.LayoutName(t.Layout)}");
        int mp = m.Elements.Count(e => e is PictureElement or MediaClip), tp = t.Elements.Count(e => e is PictureElement or MediaClip);
        if (mp != tp) changes.Add($"Pictures and media: {mp} → {tp}");
        else if (!m.Elements.OfType<PictureElement>().Select(p => p.MediaId ?? p.Illustration.ToString()).SequenceEqual(t.Elements.OfType<PictureElement>().Select(p => p.MediaId ?? p.Illustration.ToString()))) changes.Add("A picture was changed");
        if (m.Elements.OfType<TableElement>().Count() != t.Elements.OfType<TableElement>().Count() || m.Elements.OfType<ChartElement>().Count() != t.Elements.OfType<ChartElement>().Count()) changes.Add("Tables or charts added or removed");
        else if (!Data(m).SequenceEqual(Data(t))) changes.Add("Table or chart data changed");
        if (Moved(m, t)) changes.Add("Things were moved or resized");
        if ((m.Notes ?? "").Trim() != (t.Notes ?? "").Trim()) changes.Add("Speaker notes changed");
        if (m.Transition != t.Transition) changes.Add($"Transition: {m.Transition} → {t.Transition}");
        if (m.Hidden != t.Hidden) changes.Add(t.Hidden ? "Hidden in theirs" : "Shown in theirs");
        if (m.Animations.Count != t.Animations.Count) changes.Add($"Animations: {m.Animations.Count} → {t.Animations.Count}");
    }

    private static string Short(string s) { s = s.Replace('\n', ' ').Trim(); return s.Length > 48 ? s[..46] + "…" : s; }

    private static List<string> Text(Slide s) => s.Elements.OfType<TextFrame>().Where(t => t.Role != "title")
        .SelectMany(t => t.Paragraphs.Select(p => string.Concat(p.Runs.Select(r => r.Text)).Trim())).Where(x => x.Length > 0).ToList();

    private static IEnumerable<string> Data(Slide s) =>
        s.Elements.OfType<TableElement>().SelectMany(t => t.Cells.SelectMany(r => r))
         .Concat(s.Elements.OfType<ChartElement>().SelectMany(c => c.Categories.Concat(c.Series.SelectMany(x => x.Values.Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture))))));

    private static bool Moved(Slide m, Slide t)
    {
        foreach (var a in m.Elements)
            if (t.Elements.FirstOrDefault(b => b.Id == a.Id) is SlideElement b && (Math.Abs(a.X - b.X) > 2 || Math.Abs(a.Y - b.Y) > 2 || Math.Abs(a.W - b.W) > 2 || Math.Abs(a.H - b.H) > 2))
                return true;
        return false;
    }

    /// <summary>Copies a slide from <paramref name="from"/> into <paramref name="to"/>, with its pictures and media.</summary>
    public static Slide Import(Presentation from, Slide s, Presentation to)
    {
        var copy = DocJson.Deserialize(DocJson.Serialize(new Presentation { Slides = [s], Media = from.Media, Width = from.Width, Height = from.Height }), from.Media).Slides[0];
        foreach (var id in copy.Elements.SelectMany(Presentation.MediaIds).Distinct().ToList())
            if (from.MediaData(id) is byte[] data && !to.Media.ContainsKey(id)) to.AddMedia(data, from.Media[id].Extension);
        if (Math.Abs(from.Width - to.Width) > 1 || Math.Abs(from.Height - to.Height) > 1)
            foreach (var e in copy.Elements) SlideFactory.Scale([e], to.Width / from.Width, to.Height / from.Height);
        return copy;
    }

    /// <summary>Takes their version of a slide: replaces mine in place, inserts theirs, or deletes mine.</summary>
    public static void Apply(DocumentSession doc, Presentation theirs, SlideDiff d)
    {
        var p = doc.Pres;
        switch (d.Kind)
        {
            case DiffKind.Changed when d.Mine != null && d.Theirs != null:
            {
                int i = p.Slides.IndexOf(d.Mine);
                if (i < 0) return;
                var copy = Import(theirs, d.Theirs, p);
                copy.Id = d.Mine.Id;
                p.Slides[i] = copy;
                break;
            }
            case DiffKind.Added when d.Theirs != null:
            {
                var copy = Import(theirs, d.Theirs, p);
                if (p.Slides.Any(s => s.Id == copy.Id)) copy.Id = Ids.New();
                int at = p.Slides.Count;
                var prev = d.Theirs.Previous;
                while (prev != null)
                {
                    int j = p.Slides.FindIndex(s => s.Id == prev.Id || s.Title.Trim().Length > 0 && s.Title.Trim() == prev.Title.Trim());
                    if (j >= 0) { at = j + 1; break; }
                    prev = prev.Previous;
                }
                if (d.Theirs.Previous == null) at = 0;
                p.Slides.Insert(at, copy);
                break;
            }
            case DiffKind.Removed when d.Mine != null:
                if (p.Slides.Count > 1) p.Slides.Remove(d.Mine);
                break;
            default: return;
        }
        d.Applied = true;
        doc.Commit();
    }
}

// ===================== Accessibility =====================

public enum A11ySeverity { Error, Warning, Tip }

public enum A11yKind { AltText, Title, DuplicateTitle, Contrast, SmallText, TableHeader, VideoAlt, EmptyLink }

public sealed class A11yIssue
{
    public A11ySeverity Severity { get; init; }
    public A11yKind Kind { get; init; }
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
    public Slide Slide { get; init; } = null!;
    public SlideElement? Element { get; init; }
}

/// <summary>Finds things that make a presentation hard to use with a screen reader or hard to see.</summary>
public static class Accessibility
{
    public static List<A11yIssue> Check(Presentation p)
    {
        var issues = new List<A11yIssue>();
        var titles = new Dictionary<string, int>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var s in p.Slides) if (s.Title.Trim().Length > 0) titles[s.Title.Trim()] = titles.GetValueOrDefault(s.Title.Trim()) + 1;
        foreach (var s in p.Slides)
        {
            if (s.Title.Trim().Length == 0)
                issues.Add(new() { Severity = A11ySeverity.Error, Kind = A11yKind.Title, Slide = s, Title = "Missing slide title", Detail = "Screen reader users move between slides by their titles. Give this slide one (you can place it off the slide or make it small if you don't want it seen)." });
            else if (titles[s.Title.Trim()] > 1)
                issues.Add(new() { Severity = A11ySeverity.Warning, Kind = A11yKind.DuplicateTitle, Slide = s, Title = "Same title as another slide", Detail = $"\"{s.Title.Trim()}\" is used on {titles[s.Title.Trim()]} slides. Different titles help people tell slides apart." });
            var bg = Background(s, p);
            foreach (var e in s.Elements)
            {
                switch (e)
                {
                    case PictureElement pic when pic.Role != "deco" && pic.Name != "Ink" && string.IsNullOrWhiteSpace(pic.AltText) && (pic.MediaId != null || pic.Illustration != PictureKind.None):
                        issues.Add(new() { Severity = A11ySeverity.Error, Kind = A11yKind.AltText, Slide = s, Element = e, Title = "Picture without alt text", Detail = "Describe what the picture shows, so people who can't see it get the same information." });
                        break;
                    case ChartElement when string.IsNullOrWhiteSpace(e.AltText):
                        issues.Add(new() { Severity = A11ySeverity.Error, Kind = A11yKind.AltText, Slide = s, Element = e, Title = "Chart without alt text", Detail = "Say what the chart shows in a sentence, for example the trend or the biggest value." });
                        break;
                    case MediaClip { Kind: MediaKind.Video } when string.IsNullOrWhiteSpace(e.AltText):
                        issues.Add(new() { Severity = A11ySeverity.Warning, Kind = A11yKind.VideoAlt, Slide = s, Element = e, Title = "Video without a description", Detail = "Add alt text saying what the video is about." });
                        break;
                    case TableElement t when !t.HeaderRow:
                        issues.Add(new() { Severity = A11ySeverity.Warning, Kind = A11yKind.TableHeader, Slide = s, Element = e, Title = "Table without a header row", Detail = "A header row lets screen readers announce what each column means." });
                        break;
                }
                if (e is TextFrame tf && tf.HasText && e.Role != "deco")
                {
                    var under = tf.Fill != null && tf.Fill != "none" ? ColorTokens.Resolve(tf.Fill, p.Theme) : bg;
                    var fg = ColorTokens.Resolve(tf.Color, p.Theme, "text");
                    double ratio = ContrastRatio(fg, under);
                    bool large = tf.FontSize >= 32 || tf.FontSize >= 24 && tf.Bold;
                    if (ratio < (large ? 3 : 4.5))
                        issues.Add(new() { Severity = A11ySeverity.Warning, Kind = A11yKind.Contrast, Slide = s, Element = e, Title = "Hard-to-read text color", Detail = $"The text and what's behind it have a contrast of {ratio:0.0}:1; aim for at least {(large ? 3 : 4.5):0.#}:1." });
                    if (tf.FontSize < 16 && e.Role is not ("kicker"))
                        issues.Add(new() { Severity = A11ySeverity.Tip, Kind = A11yKind.SmallText, Slide = s, Element = e, Title = "Small text", Detail = $"Text at {tf.FontSize * 0.75:0} pt can be hard to read from the back of a room. 18 pt or more is easier." });
                }
                if (e.Link != null && e is TextFrame { HasText: false } && string.IsNullOrWhiteSpace(e.AltText) && e is not PictureElement)
                    issues.Add(new() { Severity = A11ySeverity.Tip, Kind = A11yKind.EmptyLink, Slide = s, Element = e, Title = "Link without words", Detail = "This link has no text. Add alt text saying where it goes." });
            }
        }
        return issues.OrderBy(i => i.Severity).ThenBy(i => i.Slide.Number).ToList();
    }

    private static Color Background(Slide s, Presentation p)
    {
        var bg = s.Background;
        if (bg != null && bg.Kind is "Solid" or "Gradient" && bg.Color != null) return ColorTokens.Resolve(bg.Color, p.Theme, "bg");
        return ColorTokens.Resolve("bg", p.Theme, "bg");
    }

    public static double Luminance(Color c)
    {
        static double Ch(byte v) { double x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        return 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B);
    }

    public static double ContrastRatio(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }
}

// ===================== Diagrams =====================

public enum DiagramKind { Process, Cycle, List, Timeline, Pyramid, Hierarchy }

/// <summary>SmartArt-style diagrams made of ordinary shapes and text, so every part can be edited.</summary>
public static class Diagrams
{
    public static string Name(DiagramKind k) => k switch
    {
        DiagramKind.Process => "Process (steps in a row)",
        DiagramKind.Cycle => "Cycle (steps in a circle)",
        DiagramKind.List => "List (cards)",
        DiagramKind.Timeline => "Timeline",
        DiagramKind.Pyramid => "Pyramid",
        _ => "Hierarchy (one on top, the rest below)",
    };

    /// <summary>Shapes for the items, laid out inside the area. The first item of a hierarchy is the top box.</summary>
    public static List<SlideElement> Build(DiagramKind kind, IReadOnlyList<string> items, Rect area)
    {
        var list = new List<SlideElement>();
        int n = Math.Max(1, items.Count);
        string group = Ids.New();
        ShapeElement Box(ShapeKind shape, double x, double y, double w, double h, string text, string fill = "accent", string color = "#FFFFFF", double size = 22, double adjust = 0.12)
        {
            var s = new ShapeElement
            {
                Shape = shape, X = x, Y = y, W = w, H = h, Fill = fill, Color = color, FontSize = size, Adjust = adjust, Bold = true,
                Anchor = TextAnchor.Middle, Name = $"Diagram {list.Count + 1}", MorphKey = group + list.Count,
            };
            s.SetText(text);
            foreach (var p in s.Paragraphs) p.Align = TextAlign.Center;
            list.Add(s);
            return s;
        }
        string Tone(int i) => i % 2 == 0 ? "accent" : "accent2";
        switch (kind)
        {
            case DiagramKind.Process:
            {
                double gap = -area.Width * 0.01, w = (area.Width - gap * (n - 1)) / n, h = Math.Min(area.Height, 150);
                for (int i = 0; i < n; i++) Box(ShapeKind.Chevron, area.X + i * (w + gap), area.Y + (area.Height - h) / 2, w, h, items[i], Tone(i), size: Size(n), adjust: 0.25);
                break;
            }
            case DiagramKind.Cycle:
            {
                double r = Math.Min(area.Width, area.Height) / 2 - 70, cx = area.X + area.Width / 2, cy = area.Y + area.Height / 2, d = Math.Min(170, Math.Max(110, 2 * r * Math.Sin(Math.PI / n) * 0.8));
                list.Add(new ShapeElement { Shape = ShapeKind.Ellipse, X = cx - r, Y = cy - r, W = 2 * r, H = 2 * r, Fill = "none", Line = "muted", LineWidth = 3, Name = "Diagram ring", Paragraphs = [] });
                for (int i = 0; i < n; i++)
                {
                    double a = -Math.PI / 2 + i * 2 * Math.PI / n;
                    Box(ShapeKind.Ellipse, cx + r * Math.Cos(a) - d / 2, cy + r * Math.Sin(a) - d / 2, d, d, items[i], Tone(i), size: Math.Min(22, Size(n)));
                }
                break;
            }
            case DiagramKind.List:
            {
                int cols = n <= 3 ? n : n == 4 ? 2 : 3, rows = (n + cols - 1) / cols;
                double gap = 24, w = (area.Width - gap * (cols - 1)) / cols, h = (area.Height - gap * (rows - 1)) / rows;
                for (int i = 0; i < n; i++)
                    Box(ShapeKind.RoundRect, area.X + i % cols * (w + gap), area.Y + i / cols * (h + gap), w, h, items[i], "surface", "text", Size(n), 0.08).Also(b => { b.Line = Tone(i); b.LineWidth = 3; });
                break;
            }
            case DiagramKind.Timeline:
            {
                double y = area.Y + area.Height / 2;
                list.Add(new ShapeElement { Shape = ShapeKind.Line, X = area.X, Y = y, W = area.Width, H = 0, Line = "muted", LineWidth = 4, Name = "Timeline", Paragraphs = [] });
                double step = area.Width / n;
                for (int i = 0; i < n; i++)
                {
                    double x = area.X + step * (i + 0.5);
                    Box(ShapeKind.Ellipse, x - 14, y - 14, 28, 28, "", Tone(i));
                    var label = SlideFactory.Text("", x - step / 2 + 6, i % 2 == 0 ? y - 130 : y + 30, step - 12, 100, Size(n), align: TextAlign.Center, anchor: i % 2 == 0 ? TextAnchor.Bottom : TextAnchor.Top, text: items[i]);
                    label.Name = $"Timeline label {i + 1}";
                    list.Add(label);
                }
                break;
            }
            case DiagramKind.Pyramid:
            {
                double h = area.Height / n, top = area.Y;
                for (int i = 0; i < n; i++)
                {
                    double w = area.Height * 1.2 * (i + 1) / n;
                    Box(i == 0 ? ShapeKind.Triangle : ShapeKind.Trapezoid, area.X + (area.Width - w) / 2, top + i * h, w, h - 4, items[i], Tone(i), size: Math.Min(22, Size(n)), adjust: i == 0 ? 0.5 : 0.5 / (i + 1));
                }
                break;
            }
            case DiagramKind.Hierarchy:
            {
                double bw = Math.Min(300, area.Width / Math.Max(1, n - 1) - 20), bh = Math.Min(110, area.Height / 3);
                var top = Box(ShapeKind.RoundRect, area.X + (area.Width - bw) / 2, area.Y, bw, bh, items[0], "accent");
                int kids = n - 1;
                if (kids > 0)
                {
                    double gap = 20, kw = (area.Width - gap * (kids - 1)) / kids, ky = area.Y + area.Height - bh;
                    double busY = (top.Y + top.H + ky) / 2;
                    list.Add(new ShapeElement { Shape = ShapeKind.Line, X = top.X + bw / 2, Y = top.Y + top.H, W = 0, H = busY - top.Y - top.H, Line = "muted", LineWidth = 3, Name = "Connector", Paragraphs = [] });
                    if (kids > 1) list.Add(new ShapeElement { Shape = ShapeKind.Line, X = area.X + kw / 2, Y = busY, W = area.Width - kw, H = 0, Line = "muted", LineWidth = 3, Name = "Connector", Paragraphs = [] });
                    for (int i = 0; i < kids; i++)
                    {
                        double x = area.X + i * (kw + gap);
                        list.Add(new ShapeElement { Shape = ShapeKind.Line, X = x + kw / 2, Y = busY, W = 0, H = ky - busY, Line = "muted", LineWidth = 3, Name = "Connector", Paragraphs = [] });
                        Box(ShapeKind.RoundRect, x, ky, kw, bh, items[i + 1], "accent2", size: Size(kids));
                    }
                }
                break;
            }
        }
        return list;
    }

    private static double Size(int n) => n <= 3 ? 26 : n <= 5 ? 22 : 18;

    private static T Also<T>(this T x, Action<T> a) { a(x); return x; }
}

// ===================== Screenshots =====================

/// <summary>Takes a picture of the whole primary screen.</summary>
public static class ScreenCapture
{
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);

    public static BitmapSource? Capture()
    {
        int w = GetSystemMetrics(0), h = GetSystemMetrics(1);
        if (w <= 0 || h <= 0) return null;
        IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), bmp = CreateCompatibleBitmap(screen, w, h);
        var old = SelectObject(mem, bmp);
        try
        {
            BitBlt(mem, 0, 0, w, h, screen, 0, 0, 0x00CC0020 | 0x40000000); // SRCCOPY | CAPTUREBLT
            SelectObject(mem, old);
            var src = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        catch { return null; }
        finally
        {
            DeleteObject(bmp);
            DeleteDC(mem);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }
}
