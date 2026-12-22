using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfSharp.Drawing;
using SlideHawk.Models;
using SlideHawk.Views;
using PdfDoc = PdfSharp.Pdf.PdfDocument;

namespace SlideHawk.Services;

/// <summary>What each printed or exported page holds.</summary>
public enum PageLayout { Slides, Notes, Handouts1, Handouts2, Handouts3, Handouts4, Handouts6, Handouts9 }

/// <summary>
/// PDF export, slides as pictures, and printing. Every page (a slide, a notes page or a handout) is laid out once as a
/// WPF visual; printing sends that visual to the printer and PDF export draws it as a picture on a PDF page.
/// </summary>
public static class Exporter
{
    public static readonly (PageLayout Layout, string Name)[] Layouts =
    [
        (PageLayout.Slides, "Full page slides"),
        (PageLayout.Notes, "Notes pages"),
        (PageLayout.Handouts1, "Handout: 1 slide"),
        (PageLayout.Handouts2, "Handout: 2 slides"),
        (PageLayout.Handouts3, "Handout: 3 slides with lines"),
        (PageLayout.Handouts4, "Handout: 4 slides"),
        (PageLayout.Handouts6, "Handout: 6 slides"),
        (PageLayout.Handouts9, "Handout: 9 slides"),
    ];

    private const double LetterW = 816, LetterH = 1056; // 8.5 × 11 in at 96 per inch

    public static List<Slide> Pick(Presentation p, bool includeHidden, IEnumerable<Slide>? only = null)
        => (only ?? p.Slides).Where(s => includeHidden || !s.Hidden).ToList();

    private static int PerPage(PageLayout l) => l switch
    {
        PageLayout.Handouts1 => 1, PageLayout.Handouts2 => 2, PageLayout.Handouts3 => 3, PageLayout.Handouts4 => 4,
        PageLayout.Handouts6 => 6, PageLayout.Handouts9 => 9, _ => 1,
    };

    public static int PageCount(PageLayout layout, int slides) => (slides + PerPage(layout) - 1) / PerPage(layout);

    /// <summary>The size of one page in 96-per-inch units. Full page slides fit the paper; on their own (PDF) they use the slide size.</summary>
    public static Size PageSize(Presentation p, PageLayout layout, Size? paper = null)
    {
        if (layout == PageLayout.Slides) return paper ?? new Size(p.Width, p.Height);
        return paper ?? new Size(LetterW, LetterH);
    }

    /// <summary>Lays out page <paramref name="index"/> (0-based) of the chosen slides.</summary>
    public static FrameworkElement Page(Presentation p, IReadOnlyList<Slide> slides, PageLayout layout, int index, Size size, bool numbers = true)
    {
        var root = new Grid { Width = size.Width, Height = size.Height, Background = Brushes.White };
        if (layout == PageLayout.Slides)
        {
            var slide = slides[index];
            double s = Math.Min(size.Width / p.Width, size.Height / p.Height);
            root.Children.Add(new Border { Width = p.Width * s, Height = p.Height * s, Child = SlideRenderer.View(slide, p.Width * s) });
            return Done(root, size);
        }
        double margin = size.Width * 0.07;
        var inner = new Grid { Margin = new Thickness(margin, margin * 0.9, margin, margin * 0.9) };
        root.Children.Add(inner);
        inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        inner.RowDefinitions.Add(new RowDefinition());
        inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        header.Children.Add(new TextBlock { Text = DateTime.Today.ToString("MMMM d, yyyy"), FontSize = 10, Foreground = Brushes.Gray }.Also(t => DockPanel.SetDock(t, Dock.Right)));
        header.Children.Add(new TextBlock { Text = p.Title, FontSize = 10, Foreground = Brushes.Gray, TextTrimming = TextTrimming.CharacterEllipsis });
        inner.Children.Add(header);
        if (numbers)
            inner.Children.Add(new TextBlock { Text = $"{index + 1}", FontSize = 10, Foreground = Brushes.Gray, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) }.At(0, 2));
        double avail = size.Width - margin * 2;
        if (layout == PageLayout.Notes)
        {
            var slide = slides[index];
            var sp = new StackPanel();
            double w = avail * 0.86;
            sp.Children.Add(Framed(slide, w).Also(f => f.HorizontalAlignment = HorizontalAlignment.Center));
            sp.Children.Add(new TextBlock { Text = $"Slide {slide.Number}: {slide.Label}", FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 22, 0, 8), Foreground = Brushes.Black });
            sp.Children.Add(new TextBlock { Text = string.IsNullOrWhiteSpace(slide.Notes) ? "No speaker notes." : slide.Notes, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, LineHeight = 19, Foreground = string.IsNullOrWhiteSpace(slide.Notes) ? Brushes.Gray : Brushes.Black });
            inner.Children.Add(sp.At(0, 1));
            return Done(root, size);
        }
        int per = PerPage(layout);
        var chunk = slides.Skip(index * per).Take(per).ToList();
        if (layout == PageLayout.Handouts3)
        {
            var g = new Grid();
            for (int r = 0; r < 3; r++) g.RowDefinitions.Add(new RowDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.46, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.54, GridUnitType.Star) });
            for (int i = 0; i < chunk.Count; i++)
            {
                g.Children.Add(Framed(chunk[i], avail * 0.43).Also(f => { f.VerticalAlignment = VerticalAlignment.Center; f.HorizontalAlignment = HorizontalAlignment.Left; }).At(0, i));
                var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
                for (int l = 0; l < 7; l++) lines.Children.Add(new Border { Height = 24, BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(0, 0, 0, 1) });
                g.Children.Add(lines.At(1, i));
            }
            inner.Children.Add(g.At(0, 1));
            return Done(root, size);
        }
        int cols = per switch { 1 => 1, 2 => 1, 4 => 2, 6 => 2, _ => 3 };
        int rows = (per + cols - 1) / cols;
        var grid = new Grid();
        for (int c = 0; c < cols; c++) grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int r = 0; r < rows; r++) grid.RowDefinitions.Add(new RowDefinition());
        double cellW = avail / cols - 16;
        double cellH = (size.Height - margin * 1.8 - 70) / rows - 16;
        double slideW = Math.Min(cellW, cellH * p.Width / p.Height);
        for (int i = 0; i < chunk.Count; i++)
            grid.Children.Add(Framed(chunk[i], slideW).Also(f => { f.HorizontalAlignment = HorizontalAlignment.Center; f.VerticalAlignment = VerticalAlignment.Center; }).At(i % cols, i / cols));
        inner.Children.Add(grid.At(0, 1));
        return Done(root, size);
    }

    private static Border Framed(Slide slide, double width) => new()
    {
        Width = width, BorderBrush = new SolidColorBrush(Color.FromRgb(200, 200, 200)), BorderThickness = new Thickness(1),
        Child = SlideRenderer.View(slide, width - 2),
    };

    private static FrameworkElement Done(FrameworkElement e, Size size)
    {
        e.Measure(size);
        e.Arrange(new Rect(size));
        e.UpdateLayout();
        return e;
    }

    // ----- PDF -----

    public static void SavePdf(Presentation p, string path, PageLayout layout = PageLayout.Slides, bool includeHidden = false, IEnumerable<Slide>? only = null)
    {
        var slides = Pick(p, includeHidden, only);
        if (slides.Count == 0) throw new InvalidOperationException("There are no slides to export.");
        int dpi = Math.Clamp(App.Settings.ExportDpi, 72, 300);
        var doc = new PdfDoc();
        doc.Info.Title = p.Title;
        doc.Info.Author = p.Author;
        doc.Info.Creator = $"SlideHawk {App.VersionText}";
        var keep = new List<MemoryStream>();
        try
        {
            var size = PageSize(p, layout);
            int pages = PageCount(layout, slides.Count);
            for (int i = 0; i < pages; i++)
            {
                var visual = Page(p, slides, layout, i, size);
                int px = (int)Math.Round(size.Width * dpi / 96.0);
                var bmp = SlideImages.Snapshot(visual, size.Width, size.Height, px);
                var bytes = layout == PageLayout.Slides && !HasPhotos(slides[i]) ? SlideImages.Png(bmp) : SlideImages.Jpeg(bmp, 92);
                var ms = new MemoryStream(bytes);
                keep.Add(ms);
                var img = XImage.FromStream(ms);
                var page = doc.AddPage();
                double w = size.Width * 0.75, h = size.Height * 0.75;
                page.Width = XUnit.FromPoint(w);
                page.Height = XUnit.FromPoint(h);
                using var gfx = XGraphics.FromPdfPage(page);
                gfx.DrawImage(img, 0, 0, w, h);
            }
            var tmp = path + ".tmp";
            doc.Save(tmp);
            File.Move(tmp, path, overwrite: true);
        }
        finally
        {
            foreach (var ms in keep) ms.Dispose();
        }
    }

    private static bool HasPhotos(Slide s) => s.Elements.Any(e => e is PictureElement { MediaId: not null }) || s.Background?.Kind == "Picture";

    // ----- Pictures -----

    /// <summary>Saves the slides as PNG or JPEG files named "Slide 1.png"… into <paramref name="folder"/>. Returns the files written.</summary>
    public static List<string> SavePictures(Presentation p, string folder, bool jpeg, bool includeHidden = false, IEnumerable<Slide>? only = null)
    {
        Directory.CreateDirectory(folder);
        int dpi = Math.Clamp(App.Settings.ExportDpi, 72, 300);
        var files = new List<string>();
        foreach (var slide in Pick(p, includeHidden, only))
        {
            var bmp = SlideImages.Render(slide, (int)Math.Round(p.Width * dpi / 96.0));
            var file = Path.Combine(folder, $"Slide {slide.Number}{(jpeg ? ".jpg" : ".png")}");
            File.WriteAllBytes(file, jpeg ? SlideImages.Jpeg(bmp) : SlideImages.Png(bmp));
            files.Add(file);
        }
        return files;
    }

    public static void SavePicture(Slide slide, string path)
    {
        int dpi = Math.Clamp(App.Settings.ExportDpi, 72, 300);
        var bmp = SlideImages.Render(slide, (int)Math.Round(slide.Presentation!.Width * dpi / 96.0));
        bool jpeg = Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg";
        File.WriteAllBytes(path, jpeg ? SlideImages.Jpeg(bmp) : SlideImages.Png(bmp));
    }

    // ----- Printing -----

    /// <summary>Shows the Windows print dialog and prints. Returns false if cancelled.</summary>
    public static bool Print(Presentation p, PageLayout layout, bool includeHidden, Slide? current)
    {
        var slides = Pick(p, includeHidden);
        if (slides.Count == 0) return false;
        int pages = PageCount(layout, slides.Count);
        var dialog = new PrintDialog { UserPageRangeEnabled = true, CurrentPageEnabled = current != null, MinPage = 1, MaxPage = (uint)pages, PageRange = new PageRange(1, pages) };
        if (layout == PageLayout.Slides && dialog.PrintTicket != null) dialog.PrintTicket.PageOrientation = System.Printing.PageOrientation.Landscape;
        if (dialog.ShowDialog() != true) return false;
        int from = 1, to = pages;
        if (dialog.PageRangeSelection == PageRangeSelection.UserPages) { from = Math.Max(1, dialog.PageRange.PageFrom); to = Math.Min(pages, dialog.PageRange.PageTo); }
        else if (dialog.PageRangeSelection == PageRangeSelection.CurrentPage && current != null)
        {
            int i = slides.IndexOf(current);
            from = to = Math.Max(0, i) / PerPage(layout) + 1;
        }
        var paper = new Size(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight);
        dialog.PrintDocument(new Paginator(p, slides, layout, from - 1, to - from + 1, paper), p.Title);
        return true;
    }

    /// <summary>The pages to print, laid out at the printer's paper size.</summary>
    public sealed class Paginator(Presentation p, IReadOnlyList<Slide> slides, PageLayout layout, int first, int count, Size paper) : DocumentPaginator
    {
        public override bool IsPageCountValid => true;
        public override int PageCount => count;
        public override Size PageSize { get => paper; set => paper = value; }
        public override IDocumentPaginatorSource? Source => null;

        public override DocumentPage GetPage(int pageNumber)
        {
            var visual = Page(p, slides, layout, first + pageNumber, paper);
            return new DocumentPage(visual, paper, new Rect(paper), new Rect(paper));
        }
    }
}
