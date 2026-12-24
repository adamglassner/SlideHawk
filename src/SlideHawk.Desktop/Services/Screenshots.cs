using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SlideHawk.Models;
using SlideHawk.Views;

namespace SlideHawk.Services;

/// <summary>
/// <c>SlideHawk.exe --screenshots &lt;folder&gt;</c>: captures every page in light and dark mode as PNGs, then exits.
/// Used by CI to publish screenshots.
/// </summary>
public static class Screenshots
{
    public static string? OutputFolder { get; set; }
    public static bool IsRunning => OutputFolder != null;

    private const double Width = 1440, Height = 920, Scale = 1.25;
    private static int _failures;

    public static async Task<int> RunAsync(MainWindow window)
    {
        Directory.CreateDirectory(OutputFolder!);
        window.WindowState = WindowState.Normal;
        window.Left = 0; window.Top = 0;
        window.Width = Width; window.Height = Height;
        await SelfTest.Idle();

        HawkDialog.AutoAnswer = t => t.StartsWith("Save your changes") ? 1 : null;
        FileDialogs.AutoAnswer = _ => null;
        int n = 1;
        foreach (var mode in new[] { AppTheme.Light, AppTheme.Dark })
        {
            App.ApplyTheme(mode);
            string m = mode.ToLowerInvariant();
            window.OpenSample(0);
            foreach (var module in ModuleCatalog.All)
            {
                window.GoTo(module.Key, force: true);
                await Capture(window, $"{n++:00}-{module.Key}-{m}");
            }
            window.OpenSample(1);
            window.OpenSlide(window.Doc.Pres.Slides[2], "slides");
            await Capture(window, $"{n++:00}-slides-reunion-{m}");
            if (window.CurrentPage is EditorView ed)
            {
                var pic = ed.Current.Elements.FirstOrDefault(e => !e.Locked && e.Role != "deco");
                if (pic != null) ed.Canvas.Select(pic);
                await Capture(window, $"{n++:00}-slides-selected-{m}");
                ed.SetTab("Insert");
                await Capture(window, $"{n++:00}-slides-insert-tab-{m}");
                ed.SetTab("Design");
                await Capture(window, $"{n++:00}-slides-design-tab-{m}");
                ed.SetTab("Transitions");
                await Capture(window, $"{n++:00}-slides-transitions-tab-{m}");
            }
            window.OpenSample(3);
            var chart = window.Doc.Pres.Slides.FirstOrDefault(s => s.Elements.Any(e => e is ChartElement)) ?? window.Doc.Pres.Slides[0];
            window.OpenSlide(chart, "slides");
            if (window.CurrentPage is EditorView ce && ce.Current.Elements.OfType<ChartElement>().FirstOrDefault() is ChartElement c) ce.Canvas.Select(c);
            await Capture(window, $"{n++:00}-slides-chart-{m}");
            var table = window.Doc.Pres.Slides.FirstOrDefault(s => s.Elements.Any(e => e is TableElement));
            if (table != null)
            {
                window.OpenSlide(table, "slides");
                if (window.CurrentPage is EditorView te && te.Current.Elements.OfType<TableElement>().FirstOrDefault() is TableElement t) te.Canvas.Select(t);
                await Capture(window, $"{n++:00}-slides-table-{m}");
            }
            window.OpenSample(2);
            window.GoTo("sorter", force: true);
            await Capture(window, $"{n++:00}-sorter-astronomy-{m}");
            window.OpenSlide(window.Doc.Pres.Slides[2], "presenter");
            await Capture(window, $"{n++:00}-presenter-astronomy-{m}");
            window.GoTo("design", force: true);
            await Capture(window, $"{n++:00}-design-astronomy-{m}");
            window.GoTo("outline", force: true);
            await Capture(window, $"{n++:00}-outline-astronomy-{m}");
            window.GoTo("animations", force: true);
            await Capture(window, $"{n++:00}-animations-astronomy-{m}");
            var rocky = window.Doc.Pres.Slides.FirstOrDefault(s => s.Animations.Count > 0) ?? window.Doc.Pres.Slides[0];
            window.WithSlideEditor(rocky, e => { e.SetTab("Animations"); if (!e.AnimationPaneVisible) e.ToggleAnimationPane(); });
            await Capture(window, $"{n++:00}-slides-animation-pane-{m}");
            if (window.CurrentPage is EditorView ae && ae.Current.Elements.FirstOrDefault(e => e.Role == "body") is SlideElement body)
            {
                ae.Canvas.Select(body);
                await Capture(window, $"{n++:00}-slides-animations-tab-{m}");
            }
            window.GoTo("templates", force: true);
            await Capture(window, $"{n++:00}-templates-{m}");
            window.GoTo("rehearse", force: true);
            await Capture(window, $"{n++:00}-rehearse-{m}");
            window.OpenSample(0);
            var cs = window.Doc.Pres.Slides[2];
            CommentOps.Add(window.Doc, cs, cs.Elements.FirstOrDefault(e => e.Role == "title"), "Can we make this title shorter for the big screen?");
            CommentOps.Reply(window.Doc, window.Doc.Pres.Comments[0], "Good idea, I'll try a few options.");
            CommentOps.Add(window.Doc, window.Doc.Pres.Slides[4], null, "Double-check these numbers with finance.");
            window.Doc.Pres.Footer = new FooterSettings { SlideNumber = true, ShowFooter = true, Text = "Bytehawk Studio" };
            window.Doc.Commit();
            window.WithSlideEditor(cs, e => { e.SetTab("Review"); if (!e.CommentsPaneVisible) e.ToggleCommentsPane(); });
            await Capture(window, $"{n++:00}-slides-comments-{m}");
            window.GoTo("share", force: true);
            await Capture(window, $"{n++:00}-share-{m}");
            window.WithSlideEditor(window.Doc.Pres.Slides[1], e =>
            {
                var ns = SlideOps.NewSlide(window.Doc, e.Current, SlideLayout.TitleOnly);
                OutlineOps.SetTitle(ns, "How we ship");
                window.Doc.Commit(ns.Id);
                e.ShowSlide(ns);
                e.SetTab("Insert");
                e.InsertDiagram(DiagramKind.Process, ["Plan", "Design", "Build", "Launch"]);
            });
            await Capture(window, $"{n++:00}-slides-diagram-{m}");
        }
        App.ApplyTheme(AppTheme.Light);

        // Every slide of every sample, as the slide show draws it
        for (int d = 0; d < SampleDecks.Create().Length; d++)
        {
            window.OpenSample(d);
            var p = window.Doc.Pres;
            var show = window.Present(window.Doc);
            if (show == null) continue;
            for (int i = 0; i < p.Slides.Count; i++)
            {
                show.GoTo(i + 1);
                await Capture(show, $"slide-{d + 1}-{i + 1:00}");
            }
            show.Close();
        }

        // Ink, the laser and the show toolbar
        try
        {
            window.OpenSample(2);
            var show = window.Present(window.Doc, window.Doc.Pres.Slides[4]);
            if (show != null)
            {
                show.SetTool(ShowTool.Pen);
                show.AddStroke(new Point(420, 300), new Point(560, 250), new Point(760, 330), new Point(900, 290));
                show.SetPenColor(SlideShowWindow.PenColors[1]);
                show.AddStroke(new Point(300, 520), new Point(700, 540));
                show.ShowToolbarForScreenshot();
                await Capture(show, "show-ink-toolbar");
                show.Ink.Clear();
                show.EraseAllInk();
                show.Close();
            }
        }
        catch (Exception ex)
        {
            _failures++;
            File.WriteAllText(Path.Combine(OutputFolder!, "show-ink.error.txt"), ex.ToString());
        }

        // A PowerPoint round trip of the first sample, so the import can be checked by eye
        try
        {
            window.OpenSample(0);
            var pptx = Path.Combine(Path.GetTempPath(), "slidehawk-shot.pptx");
            PresentationFile.Save(window.Doc.Pres, pptx);
            window.OpenFile(pptx);
            for (int i = 0; i < Math.Min(4, window.Doc.Pres.Slides.Count); i++)
            {
                window.OpenSlide(window.Doc.Pres.Slides[i], "slides");
                await Capture(window, $"pptx-roundtrip-{i + 1:00}");
            }
        }
        catch (Exception ex)
        {
            _failures++;
            File.WriteAllText(Path.Combine(OutputFolder!, "pptx-roundtrip.error.txt"), ex.ToString());
        }
        return _failures;
    }

    private static async Task Capture(Window window, string name)
    {
        try
        {
            await SelfTest.Idle();
            await Task.Delay(150);
            await SelfTest.Idle();
            var root = (FrameworkElement)window.Content;
            var bmp = new RenderTargetBitmap((int)(root.ActualWidth * Scale), (int)(root.ActualHeight * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
            bmp.Render(root);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using var file = File.Create(Path.Combine(OutputFolder!, name + ".png"));
            png.Save(file);
        }
        catch (Exception ex)
        {
            _failures++;
            File.WriteAllText(Path.Combine(OutputFolder!, name + ".error.txt"), ex.ToString());
        }
    }
}
