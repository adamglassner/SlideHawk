using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows.Media.Imaging;
using SlideHawk.Models;

namespace SlideHawk.Services;

/// <summary>
/// SlideHawk's own file format (.slidehawk): a zip with presentation.json, the pictures under media/ and a
/// thumbnail.png of the first slide (shown in the recent files list). .pptx files go through <see cref="Pptx"/>.
/// </summary>
public static class PresentationFile
{
    public const string Extension = ".slidehawk";
    public const string OpenFilter = "Presentations (*.slidehawk;*.pptx)|*.slidehawk;*.pptx|SlideHawk presentations (*.slidehawk)|*.slidehawk|PowerPoint presentations (*.pptx)|*.pptx|All files (*.*)|*.*";
    public const string SaveFilter = "SlideHawk presentation (*.slidehawk)|*.slidehawk|PowerPoint presentation (*.pptx)|*.pptx";

    public static bool IsSupported(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is Extension or ".pptx";
    }

    public static Presentation Load(string path)
    {
        if (Path.GetExtension(path).Equals(".pptx", StringComparison.OrdinalIgnoreCase)) return Pptx.Load(path);
        using var zip = ZipFile.OpenRead(path);
        var entry = zip.GetEntry("presentation.json") ?? throw new InvalidDataException("This isn't a SlideHawk presentation (presentation.json is missing).");
        string json;
        using (var r = new StreamReader(entry.Open(), Encoding.UTF8)) json = r.ReadToEnd();
        var p = DocJson.Deserialize(json);
        foreach (var (id, item) in p.Media)
        {
            var e = zip.GetEntry($"media/{id}{item.Extension}");
            if (e == null) continue;
            using var s = e.Open();
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            item.Data = ms.ToArray();
        }
        return p.Renumber();
    }

    /// <summary>Saves (to a temporary file first, so a failed save never damages the old file).</summary>
    public static void Save(Presentation live, string path)
    {
        // Save a copy without unused pictures; the open presentation keeps them so undo can still bring them back.
        var p = DocJson.Deserialize(DocJson.Serialize(live), live.Media);
        p.Renumber();
        p.PruneMedia();
        if (Path.GetExtension(path).Equals(".pptx", StringComparison.OrdinalIgnoreCase)) { Pptx.Save(p, path); return; }
        var temp = path + ".saving";
        using (var fs = File.Create(temp))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("presentation.json", CompressionLevel.Optimal);
            using (var w = new StreamWriter(entry.Open(), new UTF8Encoding(false))) w.Write(System.Text.Json.JsonSerializer.Serialize(p, DocJson.Pretty));
            foreach (var (id, item) in p.Media)
            {
                var m = zip.CreateEntry($"media/{id}{item.Extension}", CompressionLevel.NoCompression);
                using var s = m.Open();
                s.Write(item.Data);
            }
            if (p.Slides.Count > 0)
            {
                try
                {
                    var png = SlideImages.Png(SlideImages.Render(p.Slides[0], 480));
                    var t = zip.CreateEntry("thumbnail.png", CompressionLevel.NoCompression);
                    using var s = t.Open();
                    s.Write(png);
                }
                catch { /* a thumbnail is only a nicety */ }
            }
        }
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>The first slide's picture saved in a .slidehawk file (null for .pptx or when it's missing).</summary>
    public static BitmapSource? ReadThumbnail(string path)
    {
        try
        {
            if (!File.Exists(path) || !Path.GetExtension(path).Equals(Extension, StringComparison.OrdinalIgnoreCase)) return null;
            using var zip = ZipFile.OpenRead(path);
            var e = zip.GetEntry("thumbnail.png");
            if (e == null) return null;
            using var s = e.Open();
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            ms.Position = 0;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }
}
