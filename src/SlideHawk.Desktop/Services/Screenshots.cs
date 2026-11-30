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

        int n = 1;
        foreach (var mode in new[] { AppTheme.Light, AppTheme.Dark })
        {
            App.ApplyTheme(mode);
            string m = mode.ToLowerInvariant();
            foreach (var module in ModuleCatalog.All)
            {
                window.GoTo(module.Key, force: true);
                await Capture(window, $"{n++:00}-{module.Key}-{m}");
            }
            window.OpenSlide(SampleDecks.All[1].Slides[2], "slides");
            await Capture(window, $"{n++:00}-slides-reunion-{m}");
            window.OpenSlide(SampleDecks.All[3].Slides[2], "slides");
            await Capture(window, $"{n++:00}-slides-sales-chart-{m}");
            window.OpenDeck(SampleDecks.All[2], "sorter");
            await Capture(window, $"{n++:00}-sorter-astronomy-{m}");
            window.OpenSlide(SampleDecks.All[2].Slides[2], "presenter");
            await Capture(window, $"{n++:00}-presenter-astronomy-{m}");
        }

        // Every slide of every deck, as the slide show draws it
        foreach (var deck in SampleDecks.All)
        {
            var show = window.Present(deck);
            for (int i = 0; i < deck.Slides.Count; i++)
            {
                show.GoTo(i + 1);
                await Capture(show, $"slide-{deck.Name.ToLowerInvariant().Replace(' ', '-')}-{i + 1:00}");
            }
            show.Close();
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
