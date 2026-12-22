using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using SlideHawk.Models;

namespace SlideHawk.Services;

/// <summary>
/// Copy and paste of slide items and whole slides, inside SlideHawk and between presentations (pictures travel
/// with them). Text and pictures from other apps paste as new text boxes and pictures.
/// </summary>
public static class SlideClipboard
{
    private const string ElementsFormat = "SlideHawk.Elements";
    private const string SlidesFormat = "SlideHawk.Slides";

    private sealed class Payload
    {
        public List<SlideElement> Elements { get; set; } = [];
        public List<Slide> Slides { get; set; } = [];
        public Dictionary<string, string> Media { get; set; } = [];
        public Dictionary<string, string> MediaExt { get; set; } = [];
        public DeckTheme? Theme { get; set; }
    }

    // Kept in memory too, for self-tests and when the Windows clipboard is busy.
    private static string? _lastElements, _lastSlides;

    public static void CopyElements(IEnumerable<SlideElement> items, Presentation p)
    {
        var list = items.ToList();
        if (list.Count == 0) return;
        var payload = new Payload { Elements = list };
        AddMedia(payload, p, list);
        var json = JsonSerializer.Serialize(payload, DocJson.Options);
        _lastElements = json;
        _lastSlides = null;
        var text = string.Join("\n", list.OfType<TextFrame>().Select(t => t.PlainText).Where(s => s.Length > 0));
        Put(ElementsFormat, json, text);
    }

    public static void CopySlides(IEnumerable<Slide> slides, Presentation p)
    {
        var list = slides.ToList();
        if (list.Count == 0) return;
        var payload = new Payload { Slides = list, Theme = p.Theme };
        AddMedia(payload, p, list.SelectMany(s => s.Elements));
        foreach (var s in list) if (s.Background?.MediaId is string id && p.MediaData(id) is byte[] d) { payload.Media[id] = Convert.ToBase64String(d); payload.MediaExt[id] = p.Media[id].Extension; }
        var json = JsonSerializer.Serialize(payload, DocJson.Options);
        _lastSlides = json;
        _lastElements = null;
        Put(SlidesFormat, json, string.Join("\n", list.Select(s => s.Title)));
    }

    private static void AddMedia(Payload payload, Presentation p, IEnumerable<SlideElement> items)
    {
        foreach (var e in items)
            if (e is PictureElement { MediaId: string id } && p.MediaData(id) is byte[] data)
            {
                payload.Media[id] = Convert.ToBase64String(data);
                payload.MediaExt[id] = p.Media[id].Extension;
            }
    }

    private static void Put(string format, string json, string text)
    {
        if (SelfTest.IsRunning) return;
        try
        {
            var data = new DataObject();
            data.SetData(format, json);
            if (!string.IsNullOrEmpty(text)) data.SetText(text);
            Clipboard.SetDataObject(data, true);
        }
        catch { /* clipboard busy: the in-memory copy still works */ }
    }

    private static string? Get(string format, string? fallback)
    {
        if (SelfTest.IsRunning) return fallback;
        try
        {
            if (Clipboard.ContainsData(format)) return Clipboard.GetData(format) as string;
        }
        catch { }
        return null;
    }

    public static bool HasSlides => Get(SlidesFormat, _lastSlides) != null;
    public static bool HasElements => Get(ElementsFormat, _lastElements) != null;

    /// <summary>Slides on the clipboard, with their pictures added to <paramref name="p"/>. Slides keep their look
    /// through the destination's theme (like PowerPoint's "use destination theme").</summary>
    public static List<Slide> PasteSlides(Presentation p)
    {
        var json = Get(SlidesFormat, _lastSlides);
        if (json == null) return [];
        var payload = JsonSerializer.Deserialize<Payload>(json, DocJson.Options);
        if (payload == null) return [];
        RestoreMedia(payload, p);
        var slides = payload.Slides.Select(SlideFactory.CloneSlide).ToList();
        return slides;
    }

    /// <summary>Items on the clipboard: SlideHawk items, else a picture, else text as a new text box.</summary>
    public static List<SlideElement> PasteElements(Presentation p)
    {
        var json = Get(ElementsFormat, _lastElements);
        if (json != null)
        {
            var payload = JsonSerializer.Deserialize<Payload>(json, DocJson.Options);
            if (payload != null)
            {
                RestoreMedia(payload, p);
                return payload.Elements.Select(SlideFactory.CloneElement).ToList();
            }
        }
        if (SelfTest.IsRunning) return [];
        try
        {
            if (Clipboard.ContainsImage() && Clipboard.GetImage() is BitmapSource img)
                return [Pictures.FromBitmap(p, img)];
            if (Clipboard.ContainsFileDropList())
            {
                var files = Clipboard.GetFileDropList().Cast<string>().Where(Pictures.IsPicture).ToList();
                if (files.Count > 0) return files.Select(f => (SlideElement)Pictures.FromFile(p, f)).ToList();
            }
            if (Clipboard.ContainsText())
            {
                var text = Clipboard.GetText().Trim();
                if (text.Length > 0)
                {
                    var t = new TextFrame { Name = "Text box", X = 140, Y = 200, W = 1000, H = 120, FontSize = 28, AutoFit = false };
                    t.Paragraphs = SlideFactory.Paras(text.Replace("\r\n", "\n").Split('\n'));
                    return [t];
                }
            }
        }
        catch { }
        return [];
    }

    private static void RestoreMedia(Payload payload, Presentation p)
    {
        foreach (var (id, b64) in payload.Media)
        {
            if (p.Media.ContainsKey(id)) continue;
            p.Media[id] = new MediaItem { Extension = payload.MediaExt.GetValueOrDefault(id, ".png"), Data = Convert.FromBase64String(b64) };
        }
    }
}

/// <summary>Adding pictures from files and the clipboard.</summary>
public static class Pictures
{
    public const string Filter = "Pictures (*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.tif;*.tiff;*.webp)|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.tif;*.tiff;*.webp|All files (*.*)|*.*";

    public static bool IsPicture(string path) => Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".tif" or ".tiff" or ".webp";

    /// <summary>A picture element sized to fit nicely on the slide, keeping the picture's shape.</summary>
    public static PictureElement FromFile(Presentation p, string path)
    {
        var data = File.ReadAllBytes(path);
        var id = p.AddMedia(data, Path.GetExtension(path));
        var pic = new PictureElement { MediaId = id, Name = Path.GetFileNameWithoutExtension(path), Fit = PictureFit.Stretch };
        Size(pic, p, data);
        return pic;
    }

    public static PictureElement FromBitmap(Presentation p, BitmapSource bmp)
    {
        var data = SlideImages.Png(bmp);
        var id = p.AddMedia(data, ".png");
        var pic = new PictureElement { MediaId = id, Name = "Picture", Fit = PictureFit.Stretch };
        Size(pic, p, data);
        return pic;
    }

    /// <summary>A picture already in the presentation, placed again.</summary>
    public static PictureElement FromMedia(Presentation p, string mediaId)
    {
        var pic = new PictureElement { MediaId = mediaId, Name = "Picture", Fit = PictureFit.Stretch };
        Size(pic, p, p.MediaData(mediaId) ?? []);
        return pic;
    }

    /// <summary>Puts a picture into a placeholder (keeps the placeholder's box; the picture is cropped to fill it).</summary>
    public static void FillPlaceholder(PictureElement target, Presentation p, string path)
    {
        var data = File.ReadAllBytes(path);
        target.MediaId = p.AddMedia(data, Path.GetExtension(path));
        target.Illustration = PictureKind.None;
        target.Fit = PictureFit.Crop;
        if (string.IsNullOrEmpty(target.Name) || target.Name == "Picture") target.Name = Path.GetFileNameWithoutExtension(path);
    }

    private static void Size(PictureElement pic, Presentation p, byte[] data)
    {
        double w = 640, h = 480;
        try
        {
            var dec = BitmapDecoder.Create(new MemoryStream(data), BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            var f = dec.Frames[0];
            w = f.PixelWidth;
            h = f.PixelHeight;
        }
        catch { }
        double max = Math.Min(p.Width * 0.7, p.Height * 0.75 * w / Math.Max(1, h));
        double scale = Math.Min(1, max / Math.Max(1, w));
        if (w * scale < 120) scale = 120 / Math.Max(1, w);
        pic.W = Math.Round(w * scale, 1);
        pic.H = Math.Round(h * scale, 1);
        pic.X = Math.Round((p.Width - pic.W) / 2, 1);
        pic.Y = Math.Round((p.Height - pic.H) / 2, 1);
    }

    /// <summary>One of the app's icons as a picture (Insert › Icons).</summary>
    public static PictureElement FromIcon(Presentation p, string glyph, string name, System.Windows.Media.Color color)
    {
        var tb = new System.Windows.Controls.TextBlock
        {
            Text = glyph, FontSize = 400, Foreground = new System.Windows.Media.SolidColorBrush(color),
            FontFamily = (System.Windows.Media.FontFamily)Application.Current.FindResource("IconFont"),
        };
        var holder = new System.Windows.Controls.Grid { Width = 420, Height = 420 };
        tb.HorizontalAlignment = HorizontalAlignment.Center;
        tb.VerticalAlignment = VerticalAlignment.Center;
        holder.Children.Add(tb);
        var bmp = SlideImages.Snapshot(holder, 420, 420, 420, transparent: true);
        var id = p.AddMedia(SlideImages.Png(bmp), ".png");
        return new PictureElement { MediaId = id, Name = name + " icon", AltText = name, Fit = PictureFit.Fit, W = 180, H = 180, X = (p.Width - 180) / 2, Y = (p.Height - 180) / 2 };
    }
}
