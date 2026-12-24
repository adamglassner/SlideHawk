using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>
/// Insert: everything you can put on a slide, as one gallery. Each choice opens the slide you're on in the Slides
/// view and adds it there. Below: every picture already in the presentation, to reuse on the current slide.
/// </summary>
public sealed class InsertView : UserControl
{
    private readonly DocumentSession _doc;
    public int PictureCount { get; private set; }

    public InsertView(DocumentSession doc)
    {
        _doc = doc;
        var root = new StackPanel();
        var slide = MainWindow.Instance?.CurrentSlideIn(doc) ?? doc.Pres.Slides[0];
        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
        head.Children.Add(new TextBlock { Text = "Insert", Style = Ui.S("PageTitle") });
        head.Children.Add(new TextBlock { Text = $"Adds to slide {slide.Number}, \"{slide.Label}\", of {doc.DisplayName}", Style = Ui.S("Muted"), FontSize = 14, Margin = new Thickness(0, 4, 0, 0) });
        root.Children.Add(head);

        root.Children.Add(Group("Basics", [
            (Ic.TextBox, "Text box", "Click or drag on the slide", e => e.StartDrawing("text")),
            (Ic.ImageAdd, "Picture", "From your PC (PNG, JPEG, GIF, BMP, TIFF)", e => e.InsertPicture()),
            (Ic.Table, "Table", "Pick rows and columns, then type", e => e.InsertTable()),
            (Ic.Emoji, "Icon", "Hundreds of line icons in your accent color", e => e.InsertIcon()),
            (Ic.Video, "Video", "MP4, WMV, AVI or MOV from your PC", e => e.InsertVideo()),
            (Ic.Audio, "Audio", "Music or a sound: MP3, WAV, WMA, M4A", e => e.InsertAudio()),
        ]));
        root.Children.Add(Group("Shapes", [
            (Ic.Square, "Rectangle", "Drag to draw", e => e.StartDrawing(nameof(ShapeKind.Rectangle))),
            (Ic.Square, "Rounded rectangle", "Drag to draw", e => e.StartDrawing(nameof(ShapeKind.RoundRect))),
            (Ic.Circle, "Oval", "Shift for a circle", e => e.StartDrawing(nameof(ShapeKind.Ellipse))),
            (Ic.Triangle, "Triangle", "Drag to draw", e => e.StartDrawing(nameof(ShapeKind.Triangle))),
            (Ic.ArrowRight, "Arrow", "Block arrow", e => e.StartDrawing(nameof(ShapeKind.ArrowRight))),
            (Ic.LineH, "Line", "Drag from end to end", e => e.StartDrawing(nameof(ShapeKind.Line))),
            (Ic.Star, "Star", "Five points", e => e.StartDrawing(nameof(ShapeKind.Star5))),
            (Ic.Shapes, "More shapes…", "Callouts, hearts, chevrons and more", e => e.ShowShapePicker()),
        ]));
        root.Children.Add(Group("Diagrams", [
            (Ic.ArrowRight, "Process", "Steps in a row", e => e.InsertDiagram(DiagramKind.Process)),
            (Ic.Repeat, "Cycle", "Steps that go round", e => e.InsertDiagram(DiagramKind.Cycle)),
            (Ic.Timeline, "Timeline", "Milestones along a line", e => e.InsertDiagram(DiagramKind.Timeline)),
            (Ic.Diagram, "Hierarchy", "One on top, the rest below", e => e.InsertDiagram(DiagramKind.Hierarchy)),
            (Ic.Triangle, "Pyramid", "Layers from top to bottom", e => e.InsertDiagram(DiagramKind.Pyramid)),
            (Ic.Grid, "Cards", "Items in a grid of cards", e => e.InsertDiagram(DiagramKind.List)),
        ]));
        root.Children.Add(Group("Text and more", [
            (Ic.TextEffects, "Text art", "Big bold styled text", e => e.InsertTextArt(0)),
            (Ic.Screenshot, "Screenshot", "A picture of your screen", e => e.InsertScreenshot()),
            (Ic.Link, "Link", "On what's selected: web, email, file or slide", e => e.EditLink()),
            (Ic.Footer, "Header & footer", "Slide numbers, date and footer", e => e.EditHeaderFooter()),
            (Ic.CalendarDate, "Today's date", DateTime.Today.ToString("MMMM d, yyyy"), e => e.InsertTextHere(DateTime.Today.ToString("MMMM d, yyyy"), 32)),
            (Ic.Comment, "Comment", "A note on this slide", e => e.NewComment()),
            (Ic.MicRecord, "Narration", "Record your voice slide by slide", e => MainWindow.Instance?.Present(e.Doc, e.Current, ShowMode.Record)),
        ]));
        root.Children.Add(Group("Charts", [
            (Ic.Chart, "Column", "Compare values side by side", e => e.InsertChart(ChartKind.Column)),
            (Ic.HBarChart, "Bar", "Long labels read better", e => e.InsertChart(ChartKind.Bar)),
            (Ic.LineChart, "Line", "Show a trend", e => e.InsertChart(ChartKind.Line)),
            (Ic.AreaChart, "Area", "Trend with volume", e => e.InsertChart(ChartKind.Area)),
            (Ic.Pie, "Pie", "Parts of a whole", e => e.InsertChart(ChartKind.Pie)),
            (Ic.Pie, "Doughnut", "Parts of a whole, with room in the middle", e => e.InsertChart(ChartKind.Doughnut)),
        ]));

        // Pictures already in this presentation
        var media = doc.Pres.Media.Where(m => m.Value.Data.Length > 0 && Pictures.IsPicture("x" + m.Value.Extension)).ToList();
        PictureCount = media.Count;
        var pics = new StackPanel();
        pics.Children.Add(Ui.CardHeader(Ic.Images, "Pictures in this presentation"));
        if (media.Count == 0) pics.Children.Add(Ui.Wrap("No pictures yet. Pictures you add or paste show up here so you can reuse them on other slides.", muted: true, size: 13));
        else
        {
            var wrap = new WrapPanel();
            foreach (var m in media.Take(40))
            {
                BitmapImage? bmp = null;
                try
                {
                    bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.StreamSource = new System.IO.MemoryStream(m.Value.Data);
                    bmp.DecodePixelWidth = 220;
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.EndInit();
                    bmp.Freeze();
                }
                catch { continue; }
                var b = new Button { Style = Ui.S("CardButton"), Margin = new Thickness(0, 0, 12, 12), ToolTip = "Add to the current slide" };
                b.Content = new Border { Width = 150, Height = 100, CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = new Image { Source = bmp, Stretch = Stretch.UniformToFill } }
                    .Also(x => x.SetResourceReference(Border.BackgroundProperty, "Brush.SurfaceAlt"));
                var id = m.Key;
                b.Click += (_, _) => MainWindow.Instance?.WithEditor(e => e.InsertMedia(id));
                wrap.Children.Add(b);
            }
            pics.Children.Add(wrap);
        }
        root.Children.Add(Ui.Card(pics).Also(c => c.Margin = new Thickness(0, 0, 0, 18)));

        // Later
        var soon = new StackPanel();
        soon.Children.Add(Ui.CardHeader(Ic.Clock, "Coming later"));
        var soonWrap = new WrapPanel();
        foreach (var (glyph, name) in new[] { (Ic.Record, "Screen recording"), (Ic.Symbols, "Equations"), (Ic.BarChart, "Charts linked to GridHawk"), (Ic.Images, "Pictures from ShutterHawk") })
            soonWrap.Children.Add(Ui.Chip(name, glyph).Also(c => c.Margin = new Thickness(0, 0, 8, 8)));
        soon.Children.Add(soonWrap);
        root.Children.Add(Ui.Card(soon));
        Content = root;
    }

    private static FrameworkElement Group(string title, (string Glyph, string Name, string Hint, Action<EditorView> Run)[] items)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = title, Style = Ui.S("CardTitle"), Margin = new Thickness(0, 0, 0, 12) });
        var grid = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, -12, 0) };
        foreach (var (glyph, name, hint, run) in items)
        {
            var b = new Button { Style = Ui.S("CardButton"), Margin = new Thickness(0, 0, 12, 12), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            var card = new Border { Style = Ui.S("Card"), Padding = new Thickness(14, 12, 14, 12) };
            var row = new DockPanel();
            var tile = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top };
            tile.SetResourceReference(Border.BackgroundProperty, "Brush.AccentSoft");
            tile.Child = Ui.Icon(glyph, 18, "Brush.Accent").Also(i => { i.HorizontalAlignment = HorizontalAlignment.Center; i.VerticalAlignment = VerticalAlignment.Center; });
            DockPanel.SetDock(tile, Dock.Left);
            row.Children.Add(tile);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(Ui.Text(name, size: 14, weight: FontWeights.SemiBold));
            text.Children.Add(Ui.Wrap(hint, muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 2, 0, 0)));
            row.Children.Add(text);
            card.Child = row;
            b.Content = card;
            var action = run;
            b.Click += (_, _) => MainWindow.Instance?.WithEditor(action);
            System.Windows.Automation.AutomationProperties.SetName(b, $"Insert {name}");
            grid.Children.Add(b);
        }
        sp.Children.Add(grid);
        return Ui.Card(sp).Also(c => c.Margin = new Thickness(0, 0, 0, 18));
    }
}
