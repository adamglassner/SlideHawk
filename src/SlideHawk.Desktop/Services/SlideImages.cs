using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SlideHawk.Models;
using SlideHawk.Views;

namespace SlideHawk.Services;

/// <summary>Draws slides as pictures (exports, printing, file thumbnails, PowerPoint backgrounds).</summary>
public static class SlideImages
{
    /// <summary>The slide as a picture <paramref name="pixelWidth"/> wide.</summary>
    public static BitmapSource Render(Slide slide, int pixelWidth, bool editing = false)
    {
        var p = slide.Presentation;
        var visual = SlideRenderer.Render(slide, null, editing);
        return Snapshot(visual, p.Width, p.Height, pixelWidth);
    }

    /// <summary>Just the background and the theme's decoration (for PowerPoint export, which keeps them as a picture).</summary>
    public static BitmapSource RenderBackground(Slide slide, int pixelWidth)
    {
        var p = slide.Presentation;
        var t = p.Theme;
        var root = new System.Windows.Controls.Grid { Width = p.Width, Height = p.Height, ClipToBounds = true };
        root.Children.Add(SlideRenderer.Background(slide, t, p));
        if (slide.Background?.HideDecor != true) root.Children.Add(SlideRenderer.Decor(t, slide, p.Width, p.Height));
        return Snapshot(root, p.Width, p.Height, pixelWidth);
    }

    /// <summary>One element on a transparent background (PowerPoint export of things it can't draw itself).</summary>
    public static BitmapSource RenderElement(SlideElement e, Presentation p, double scale = 2)
    {
        var fe = SlideRenderer.Content(e, p.Theme, p, false);
        fe.Width = Math.Max(1, e.W);
        fe.Height = Math.Max(1, e.H);
        return Snapshot(fe, fe.Width, fe.Height, (int)Math.Ceiling(fe.Width * scale), transparent: true);
    }

    public static BitmapSource Snapshot(FrameworkElement visual, double width, double height, int pixelWidth, bool transparent = false)
    {
        double scale = pixelWidth / width;
        int pw = Math.Max(1, (int)Math.Round(width * scale)), ph = Math.Max(1, (int)Math.Round(height * scale));
        visual.Measure(new Size(width, height));
        visual.Arrange(new Rect(0, 0, width, height));
        visual.UpdateLayout();
        var bmp = new RenderTargetBitmap(pw, ph, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        if (!transparent)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen()) dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
            bmp.Render(dv);
        }
        bmp.Render(visual);
        bmp.Freeze();
        return bmp;
    }

    public static byte[] Png(BitmapSource bmp)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    public static byte[] Jpeg(BitmapSource bmp, int quality = 92)
    {
        // JPEG has no transparency: flatten onto white first.
        var flat = new FormatConvertedBitmap(bmp, PixelFormats.Bgr24, null, 0);
        var enc = new JpegBitmapEncoder { QualityLevel = quality };
        enc.Frames.Add(BitmapFrame.Create(flat));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }
}
