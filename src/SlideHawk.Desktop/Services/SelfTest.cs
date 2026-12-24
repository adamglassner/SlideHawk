using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using SlideHawk.Models;
using SlideHawk.Views;

namespace SlideHawk.Services;

/// <summary>
/// <c>SlideHawk.exe --self-test &lt;file&gt;</c>: checks the document model, undo/redo, slide operations, the clipboard,
/// .slidehawk and .pptx round trips, PDF/picture export and printing layouts, then opens every page and every sample
/// in light and dark mode, edits slides on the canvas, and plays the slide shows. Writes PASS/FAIL lines to the file
/// and exits with the number of failures. Used by CI.
/// </summary>
public static class SelfTest
{
    public static string? OutputFile { get; set; }
    public static bool IsRunning => OutputFile != null;

    private static readonly List<string> Lines = [];
    private static int _failures;

    public static void RecordUnhandled(Exception ex) => Fail("unhandled", ex);

    private static void Pass(string what) => Lines.Add($"PASS  {what}");

    private static void Fail(string what, Exception ex)
    {
        _failures++;
        Lines.Add($"FAIL  {what}: {ex.GetType().Name}: {ex.Message}");
        Lines.Add("      " + (ex.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim());
    }

    private static async Task Check(string what, Func<Task> action)
    {
        try { await action(); Pass(what); }
        catch (Exception ex) { Fail(what, ex); }
    }

    private static Task Check(string what, Action action) => Check(what, () => { action(); return Task.CompletedTask; });

    private static void Expect(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    public static Task Idle() => Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;

    /// <summary>Dialogs answer with their default button, except "Save your changes?", which answers "Don't save".</summary>
    private static int? DontSave(string title) => title.StartsWith("Save your changes") ? 1 : null;

    private static string Temp => Path.Combine(Path.GetTempPath(), "SlideHawkSelfTest");

    public static async Task<int> RunAsync(MainWindow window)
    {
        Lines.Add($"SlideHawk {App.VersionText} self-test, {DateTime.Now:yyyy-MM-dd h:mm tt}");
        try { if (Directory.Exists(Temp)) Directory.Delete(Temp, true); } catch { }
        Directory.CreateDirectory(Temp);
        HawkDialog.AutoAnswer = DontSave;
        FileDialogs.AutoAnswer = _ => null;

        await ModelTests();
        await FileTests();
        await ExportTests();
        await PageTests(window);
        await EditorTests(window);
        await WindowFileTests(window);
        await ShowTests(window);
        await AnimationTests(window);
        await MediaTests(window);
        await OutlineAndTemplateTests(window);
        await InkAndZoomTests(window);
        await ReviewTests(window);

        Lines.Add(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        try { File.WriteAllLines(OutputFile!, Lines); } catch { /* nothing else we can do */ }
        return _failures;
    }

    // ===== Model =====

    private static async Task ModelTests()
    {
        await Check("sample decks are numbered and use every kind of element", () =>
        {
            var decks = SampleDecks.Create();
            Expect(decks.Length >= 4, "fewer than 4 samples");
            foreach (var d in decks)
            {
                Expect(d.Slides.Count > 0, $"{d.Title} has no slides");
                for (int i = 0; i < d.Slides.Count; i++)
                    Expect(d.Slides[i].Number == i + 1 && d.Slides[i].Presentation == d, $"{d.Title}: slide {i + 1} misnumbered");
                Expect(d.Slides.All(s => s.Title.Length > 0 || s.Elements.Count > 0), $"{d.Title} has an empty slide");
            }
            var all = decks.SelectMany(d => d.Slides).SelectMany(s => s.Elements).ToList();
            Expect(all.OfType<TableElement>().Any(), "no table in the samples");
            Expect(all.OfType<ChartElement>().Any(), "no chart in the samples");
            Expect(all.OfType<PictureElement>().Any(), "no picture in the samples");
            Expect(all.OfType<ShapeElement>().Any(), "no shape in the samples");
        });

        await Check("every layout builds and renders", () =>
        {
            var p = new Presentation { Theme = SampleDecks.Themes[0] };
            foreach (var l in Enum.GetValues<SlideLayout>()) p.Slides.Add(SlideFactory.Create(l, p));
            p.Renumber();
            foreach (var s in p.Slides) Expect(SlideImages.Render(s, 320).PixelWidth == 320, $"{s.Layout} didn't render");
        });

        await Check("JSON round trip keeps every slide and element", () =>
        {
            foreach (var d in SampleDecks.Create())
            {
                var back = DocJson.Deserialize(DocJson.Serialize(d), d.Media);
                Expect(back.Slides.Count == d.Slides.Count, "slide count changed");
                Expect(DocJson.Serialize(back) == DocJson.Serialize(d), $"{d.Title} changed on a round trip");
            }
        });

        await Check("undo and redo", () =>
        {
            var doc = new DocumentSession(SampleDecks.Create()[0]);
            int n = doc.Pres.Slides.Count;
            SlideOps.NewSlide(doc, doc.Pres.Slides[0]);
            Expect(doc.Pres.Slides.Count == n + 1 && doc.IsDirty && doc.CanUndo, "new slide not recorded");
            Expect(doc.Undo() && doc.Pres.Slides.Count == n, "undo didn't remove the slide");
            Expect(doc.Redo() && doc.Pres.Slides.Count == n + 1, "redo didn't bring it back");
            doc.Undo();
            Expect(!doc.CanRedo || doc.Pres.Slides.Count == n, "state confused");
        });

        await Check("slide operations: duplicate, move, hide, delete, layout, sections, theme, size", () =>
        {
            var doc = new DocumentSession(SampleDecks.Create()[2]);
            var p = doc.Pres;
            int n = p.Slides.Count;
            var first = p.Slides[0];
            var copies = SlideOps.Duplicate(doc, [first]);
            Expect(p.Slides.Count == n + 1 && copies[0].Number == 2, "duplicate");
            SlideOps.Move(doc, copies, p.Slides.Count);
            Expect(p.Slides[^1].Id == copies[0].Id, "move to end");
            SlideOps.SetHidden(doc, copies, true);
            Expect(p.Slides[^1].Hidden, "hide");
            SlideOps.Delete(doc, copies);
            Expect(p.Slides.Count == n, "delete");
            var target = p.Slides[1];
            SlideOps.ChangeLayout(doc, [target], SlideLayout.TwoColumn);
            Expect(p.Slides[1].Layout == SlideLayout.TwoColumn, "layout change");
            Expect(p.Slides[1].Title.Length > 0, "layout change lost the title");
            SlideOps.AddSection(doc, p.Slides[2], "Middle");
            Expect(p.HasSections && p.Slides[2].Section == "Middle", "add section");
            SlideOps.RenameSection(doc, "Middle", "Centre");
            Expect(p.Slides[2].Section == "Centre", "rename section");
            SlideOps.RemoveSection(doc, "Centre");
            Expect(p.Slides.All(s => s.Section != "Centre"), "remove section");
            SlideOps.ApplyTheme(doc, SampleDecks.Themes[3]);
            Expect(p.Theme.Name == SampleDecks.Themes[3].Name, "theme");
            SlideOps.SetSlideSize(doc, 960, 720);
            Expect(p.Width == 960 && p.Slides.SelectMany(s => s.Elements).All(e => e.X >= -1 && e.X + e.W <= 961), "4:3 size didn't fit everything");
            SlideOps.SetSlideSize(doc, 1280, 720);
            SlideOps.SetTransition(doc, p.Slides, TransitionKind.Push, 0.7, 4);
            Expect(p.Slides.All(s => s.Transition == TransitionKind.Push && s.AdvanceAfter == 4), "transitions");
            SlideOps.Reset(doc, [p.Slides[0]]);
        });

        await Check("clipboard: slides and elements", () =>
        {
            var doc = new DocumentSession(SampleDecks.Create()[1]);
            var p = doc.Pres;
            SlideClipboard.CopySlides([p.Slides[0], p.Slides[1]], p);
            Expect(SlideClipboard.HasSlides, "no slides on the clipboard");
            var pasted = SlideClipboard.PasteSlides(p);
            Expect(pasted.Count == 2 && pasted[0].Id != p.Slides[0].Id && pasted[0].Title == p.Slides[0].Title, "slides didn't paste as copies");
            var withPicture = p.Slides.First(s => s.Elements.Any(e => e is PictureElement));
            SlideClipboard.CopyElements(withPicture.Elements, p);
            var els = SlideClipboard.PasteElements(new Presentation());
            Expect(els.Count == withPicture.Elements.Count, "elements didn't paste");
        });
    }

    // ===== Files =====

    private static async Task FileTests()
    {
        foreach (var deck in SampleDecks.Create())
        {
            await Check($".slidehawk round trip: {deck.Title}", () =>
            {
                deck.Slides[^1].Notes = "Round-trip notes ✓";
                deck.Slides[0].Hidden = true;
                var pic = new PictureElement { MediaId = deck.AddMedia(SlideImages.Png(SlideImages.Render(deck.Slides[1], 200)), ".png"), X = 10, Y = 10, W = 200, H = 112 };
                deck.Slides[1].Elements.Add(pic);
                var path = Path.Combine(Temp, Safe(deck.Title) + PresentationFile.Extension);
                PresentationFile.Save(deck, path);
                var back = PresentationFile.Load(path);
                Expect(back.Slides.Count == deck.Slides.Count, "slide count");
                Expect(back.Slides[^1].Notes == "Round-trip notes ✓", "notes");
                Expect(back.Slides[0].Hidden, "hidden flag");
                Expect(back.MediaData(pic.MediaId)?.Length == deck.MediaData(pic.MediaId)!.Length, "picture bytes");
                Expect(PresentationFile.ReadThumbnail(path) != null, "thumbnail");
                Expect(DocJson.Serialize(back) == DocJson.Serialize(deck), "content changed");
            });
            await Check($".pptx round trip: {deck.Title}", () =>
            {
                deck.Slides[^1].Notes = "PowerPoint notes";
                var path = Path.Combine(Temp, Safe(deck.Title) + ".pptx");
                PresentationFile.Save(deck, path);
                using (var zip = System.IO.Compression.ZipFile.OpenRead(path))
                {
                    foreach (var part in new[] { "[Content_Types].xml", "ppt/presentation.xml", "ppt/slides/slide1.xml", "ppt/theme/theme1.xml" })
                        Expect(zip.GetEntry(part) != null, $"{part} missing");
                    foreach (var e in zip.Entries.Where(e => e.FullName.EndsWith(".xml") || e.FullName.EndsWith(".rels")))
                    {
                        using var s = e.Open();
                        System.Xml.Linq.XDocument.Load(s); // well-formed
                    }
                }
                var back = PresentationFile.Load(path);
                Expect(back.Slides.Count == deck.Slides.Count, $"{back.Slides.Count} slides came back, not {deck.Slides.Count}");
                for (int i = 0; i < deck.Slides.Count; i++)
                {
                    var a = deck.Slides[i];
                    var b = back.Slides[i];
                    if (a.Title.Length > 0) Expect(b.Title.Contains(a.Title.Split(' ')[0]), $"slide {i + 1} title \"{b.Title}\" vs \"{a.Title}\"");
                    Expect(b.Hidden == a.Hidden, $"slide {i + 1} hidden flag");
                    Expect(b.Transition == a.Transition || a.Transition == TransitionKind.Morph, $"slide {i + 1} transition");
                    var tableA = a.Elements.OfType<TableElement>().FirstOrDefault();
                    if (tableA != null)
                    {
                        var tableB = b.Elements.OfType<TableElement>().FirstOrDefault() ?? throw new InvalidOperationException($"slide {i + 1} lost its table");
                        Expect(tableB.Cells[0][0] == tableA.Cells[0][0], "table text");
                    }
                }
                Expect(back.Slides[^1].Notes.Contains("PowerPoint notes"), "notes");
                Expect(back.HasSections == deck.HasSections, "sections");
                Expect(Math.Abs(back.Width - deck.Width) < 1, "slide size");
                foreach (var s in back.Slides) SlideImages.Render(s, 320);
            });
        }
    }

    private static string Safe(string s) => string.Concat(s.Split(Path.GetInvalidFileNameChars()));

    // ===== Export =====

    private static async Task ExportTests()
    {
        var deck = SampleDecks.Create()[3];
        foreach (var (layout, name) in Exporter.Layouts)
        {
            await Check($"PDF export: {name}", () =>
            {
                var path = Path.Combine(Temp, $"export-{layout}.pdf");
                Exporter.SavePdf(deck, path, layout, includeHidden: true);
                var bytes = File.ReadAllBytes(path);
                Expect(bytes.Length > 1000 && bytes[0] == '%' && bytes[1] == 'P', "not a PDF");
                var pdf = PdfSharp.Pdf.IO.PdfReader.Open(path, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
                Expect(pdf.PageCount == Exporter.PageCount(layout, deck.Slides.Count), $"{pdf.PageCount} pages");
            });
            await Check($"print layout: {name}", () =>
            {
                var slides = Exporter.Pick(deck, true);
                var paper = new Size(816, 1056);
                var pag = new Exporter.Paginator(deck, slides, layout, 0, Exporter.PageCount(layout, slides.Count), paper);
                for (int i = 0; i < pag.PageCount; i++) Expect(pag.GetPage(i).Visual != null, $"page {i + 1}");
            });
        }
        await Check("picture export", () =>
        {
            var files = Exporter.SavePictures(deck, Path.Combine(Temp, "pictures"), jpeg: false);
            Expect(files.Count == deck.Slides.Count(s => !s.Hidden) && files.All(File.Exists), "missing pictures");
            files = Exporter.SavePictures(deck, Path.Combine(Temp, "jpegs"), jpeg: true, includeHidden: true);
            Expect(files.Count == deck.Slides.Count, "missing JPEGs");
        });
    }

    // ===== Pages =====

    private static async Task PageTests(MainWindow window)
    {
        foreach (var mode in new[] { AppTheme.Light, AppTheme.Dark })
        {
            App.ApplyTheme(mode);
            for (int d = 0; d < SampleDecks.Create().Length; d++)
            {
                int index = d;
                window.OpenSample(index);
                await Idle();
                string name = window.Doc.Pres.Title;
                foreach (var module in ModuleCatalog.All)
                {
                    if (index > 0 && module.Key is not ("home" or "design" or "transitions" or "media" or "outline" or "animations" or "rehearse" or "share")) continue;
                    await Check($"{mode}: {module.Title} ({name})", async () =>
                    {
                        window.GoTo(module.Key, force: true);
                        await Idle();
                        Expect(window.CurrentPage != null, "no page shown");
                        if (module.Key == "transitions") Expect(((TransitionsView)window.CurrentPage!).RowCount == window.Doc.Pres.Slides.Count, "a slide is missing from Transitions");
                    });
                }
                await Check($"{mode}: Slides view for {name}", async () =>
                {
                    window.GoTo("slides", force: true);
                    await Idle();
                    var view = window.CurrentPage as EditorView ?? throw new InvalidOperationException("Slides view not shown");
                    var slides = view.Doc.Pres.Slides;
                    Expect(view.ThumbCount == slides.Count, $"{view.ThumbCount} thumbnails for {slides.Count} slides");
                    foreach (var slide in slides)
                    {
                        view.Select(slide);
                        await Idle();
                        Expect(view.Current.Id == slide.Id, $"could not select slide {slide.Number}");
                        // The format pane for every element on the slide
                        foreach (var e in slide.Elements.Where(e => !e.Locked)) { view.Canvas.Select(e); }
                        view.Canvas.ClearSelection();
                    }
                    view.Select(slides[0]);
                    for (int i = 1; i < slides.Count + 2; i++) view.Next();
                    Expect(view.Current.Id == slides[^1].Id, "Next didn't stop at the last slide");
                    foreach (var tab in EditorView.Tabs) { view.SetTab(tab); Expect(view.CurrentTab == tab, $"tab {tab} not shown"); await Idle(); }
                    bool notes = view.NotesVisible;
                    view.ToggleNotes();
                    Expect(view.NotesVisible != notes, "notes didn't toggle");
                    view.ToggleNotes();
                    view.SetZoom(1.5); view.FitZoom();
                });
                await Check($"{mode}: Slide Sorter for {name}", async () =>
                {
                    window.GoTo("sorter", force: true);
                    await Idle();
                    var view = window.CurrentPage as SorterView ?? throw new InvalidOperationException("Slide Sorter not shown");
                    var slides = view.Doc.Pres.Slides;
                    Expect(view.ThumbCount == slides.Count, $"{view.ThumbCount} thumbnails for {slides.Count} slides");
                    view.Select(slides[^1]);
                    view.Zoom(1); view.Zoom(-1); view.Zoom(-1);
                    Expect(view.Selected.Id == slides[^1].Id, "zooming lost the selection");
                });
                await Check($"{mode}: Presenter view for {name}", async () =>
                {
                    window.OpenSlide(window.Doc.Pres.Slides[0], "presenter");
                    await Idle();
                    var view = window.CurrentPage as PresenterView ?? throw new InvalidOperationException("Presenter view not shown");
                    var visible = view.Doc.Pres.Slides.Where(s => !s.Hidden).ToList();
                    for (int i = 0; i < visible.Count + 2; i++) view.Next();
                    Expect(view.Current.Id == visible[^1].Id, "Next didn't stop at the last slide");
                    view.ToggleTimer();
                    Expect(view.TimerRunning, "timer didn't start");
                    view.ToggleTimer();
                    view.ResetTimer();
                });
            }
            await Check($"{mode}: views keep your place", async () =>
            {
                window.OpenSample(2);
                var slide = window.Doc.Pres.Slides[4];
                window.OpenSlide(slide, "slides");
                await Idle();
                window.GoTo("sorter");
                await Idle();
                Expect((window.CurrentPage as SorterView)?.Selected.Id == slide.Id, "Slide Sorter didn't follow the Slides view");
                window.GoTo("presenter");
                await Idle();
                Expect((window.CurrentPage as PresenterView)?.Current.Id == slide.Id, "Presenter view didn't follow");
            });
        }
        App.ApplyTheme(AppTheme.Light);
    }

    // ===== Editing on the canvas =====

    private static async Task EditorTests(MainWindow window)
    {
        await Check("editor: new presentation, add slides and shapes, undo", async () =>
        {
            window.NewPresentation(SampleDecks.Themes[4]);
            window.GoTo("slides", force: true);
            await Idle();
            var view = (EditorView)window.CurrentPage!;
            Expect(view.Doc.Pres.Slides.Count == 1, "new presentation should have one slide");
            window.AddSlide();
            await Idle();
            view = (EditorView)window.CurrentPage!;
            Expect(view.Doc.Pres.Slides.Count == 2 && view.Current.Number == 2, "Ctrl+M didn't add slide 2");
            var canvas = view.Canvas;
            int before = view.Current.Elements.Count;
            var shape = new ShapeElement { Shape = ShapeKind.Star5, X = 100, Y = 100, W = 200, H = 200, Fill = "accent" };
            canvas.Add(shape);
            Expect(view.Current.Elements.Count == before + 1 && canvas.Single == shape, "shape not added and selected");
            canvas.Nudge(10, 0);
            Expect(Math.Abs(view.Current.Elements[^1].X - 110) < 0.01, "nudge");
            canvas.Duplicate();
            Expect(view.Current.Elements.Count == before + 2, "duplicate");
            canvas.SelectAll();
            canvas.Align("left");
            canvas.Arrange(-2);
            canvas.Toggle("bold");
            canvas.SetFontSize(30);
            canvas.DeleteSelection();
            Expect(view.Current.Elements.Count == 0, "delete all");
            view.Undo();
            await Idle();
            view = (EditorView)window.CurrentPage!;
            Expect(view.Current.Elements.Count == before + 2, $"undo didn't restore ({view.Current.Elements.Count})");
            view.Redo();
            await Idle();
            Expect(((EditorView)window.CurrentPage!).Current.Elements.Count == 0, "redo");
        });

        await Check("editor: table, chart and text editing", async () =>
        {
            var view = (EditorView)window.CurrentPage!;
            var t = TableElement.Create(3, 4);
            t.Cells[0][0] = "Head";
            view.Canvas.Add(t);
            var ch = ChartElement.Sample(ChartKind.Doughnut);
            view.Canvas.Add(ch);
            var text = SlideFactory.Text("", 80, 500, 600, 80, 28);
            view.Canvas.Add(text);
            view.Canvas.BeginEdit(text, null, "Hello");
            await Idle();
            Expect(view.Canvas.IsEditingText, "text editor didn't open");
            view.Canvas.EndEdit();
            await Idle();
            Expect(text.PlainText.Contains("Hello"), $"typed text not saved: \"{text.PlainText}\"");
            view.Canvas.Select(text);
            view.Canvas.SetBullets(BulletKind.Bullet);
            view.Canvas.Indent(1);
            view.Copy();
            view.Paste();
            Expect(view.Current.Elements.Count(e => e is TextFrame { Role: "" } f && f.PlainText.Contains("Hello")) == 2, "copy and paste");
            Expect(SlideImages.Render(view.Current, 640).PixelWidth == 640, "render");
        });

        await Check("editor: insert gallery and design pages act on the slide", async () =>
        {
            window.GoTo("media", force: true);
            await Idle();
            window.WithEditor(e => e.Canvas.Add(new ShapeElement { Shape = ShapeKind.Heart, X = 600, Y = 300, W = 120, H = 120 }));
            await Idle();
            await Idle();
            var view = window.CurrentPage as EditorView ?? throw new InvalidOperationException("Insert didn't open the Slides view");
            Expect(view.Current.Elements.OfType<ShapeElement>().Any(s => s.Shape == ShapeKind.Heart), "insert didn't reach the slide");
            window.GoTo("design", force: true);
            await Idle();
            SlideOps.ApplyTheme(window.Doc, SampleDecks.Themes[1]);
            await Idle();
            Expect(window.Doc.Pres.Theme.Name == SampleDecks.Themes[1].Name, "theme");
        });
    }

    // ===== Saving and opening through the window =====

    private static async Task WindowFileTests(MainWindow window)
    {
        await Check("window: save, save as PowerPoint, open both, recent list", async () =>
        {
            var path = Path.Combine(Temp, "window-save" + PresentationFile.Extension);
            FileDialogs.AutoAnswer = _ => path;
            Expect(window.Save(), "save failed");
            Expect(!window.Doc.IsDirty && window.Doc.FilePath == path && File.Exists(path), "not saved");
            var pptx = Path.Combine(Temp, "window-save.pptx");
            FileDialogs.AutoAnswer = _ => pptx;
            Expect(window.SaveAs() && File.Exists(pptx) && window.Doc.IsPowerPoint, "save as .pptx failed");
            SlideOps.NewSlide(window.Doc, window.Doc.Pres.Slides[0]);
            Expect(window.OpenFile(path), "open .slidehawk");
            await Idle();
            Expect(window.Doc.FilePath == path && window.CurrentPage is EditorView, "didn't open into the Slides view");
            Expect(window.OpenFile(pptx), "open .pptx");
            await Idle();
            Expect(App.Settings.RecentFiles.Any(r => r.Path == path), "recent list");
            window.GoTo("home", force: true);
            await Idle();
            Expect(((HomeView)window.CurrentPage!).RecentCount >= 1, "Home doesn't show recent files");
            FileDialogs.AutoAnswer = _ => Path.Combine(Temp, "window-export.pdf");
            window.Export();
            Expect(File.Exists(Path.Combine(Temp, "window-export.pdf")), "export from the window");
        });
        HawkDialog.AutoAnswer = DontSave;
        FileDialogs.AutoAnswer = _ => null;
        await Check("window: find a slide", async () =>
        {
            window.OpenSample(0);
            await Idle();
            // Input returns its initial text ("") so nothing happens
            window.FindSlide();
            var s = window.Doc.Pres.Slides[^1];
            Expect(MainWindow.SlideText(s).Length > 0, "no searchable text");
        });
    }

    // ===== 0.3: animations, Morph, media, outline, templates, ink =====

    private static async Task AnimationTests(MainWindow window)
    {
        await Check("animations: steps, starts and click numbers", () =>
        {
            var p = new Presentation { Theme = SampleDecks.Themes[0] };
            var s = SlideFactory.Create(SlideLayout.Blank, p);
            p.Slides.Add(s);
            p.Renumber();
            var a = new ShapeElement { X = 100, Y = 100, W = 100, H = 100 };
            var b = new ShapeElement { X = 300, Y = 100, W = 100, H = 100 };
            var c = new ShapeElement { X = 500, Y = 100, W = 100, H = 100 };
            s.Elements.AddRange([a, b, c]);
            s.Animations.Add(new SlideAnimation { ElementId = a.Id, Effect = AnimEffect.Fade, Start = AnimStart.WithPrevious }); // plays when the slide arrives
            s.Animations.Add(new SlideAnimation { ElementId = b.Id, Effect = AnimEffect.FlyIn, Start = AnimStart.OnClick });
            s.Animations.Add(new SlideAnimation { ElementId = c.Id, Effect = AnimEffect.Zoom, Start = AnimStart.AfterPrevious, Duration = 1 });
            s.Animations.Add(new SlideAnimation { ElementId = a.Id, Effect = AnimEffect.FadeOut, Start = AnimStart.OnClick });
            var steps = Animations.Steps(s);
            Expect(steps.Count == 3 && !steps[0].OnClick && steps[1].OnClick && steps[2].OnClick, $"{steps.Count} steps");
            Expect(Math.Abs(steps[1].Items[1].Begin - 0.5) < 0.001, "after previous should start when the one before ends");
            Expect(Animations.Clicks(s) == 2, "clicks");
            var hidden = Animations.HiddenAtStart(s);
            Expect(hidden.SetEquals([a.Id, b.Id, c.Id]), "entrances start hidden");
            var numbers = Animations.ClickNumbers(s);
            Expect(numbers[s.Animations[0].Id] == 0 && numbers[s.Animations[1].Id] == 1 && numbers[s.Animations[2].Id] == 1 && numbers[s.Animations[3].Id] == 2, "click numbers");
            s.Elements.Remove(c);
            Animations.Prune(s);
            Expect(s.Animations.Count == 3, "prune");
        });

        await Check("animations: every effect plays to its end state", async () =>
        {
            var p = new Presentation { Theme = SampleDecks.Themes[2] };
            var s = SlideFactory.Create(SlideLayout.Blank, p);
            p.Slides.Add(s);
            p.Renumber();
            var effects = Enum.GetValues<AnimEffect>();
            for (int i = 0; i < effects.Length; i++)
            {
                var e = new ShapeElement { X = 40 + i % 8 * 150, Y = 60 + i / 8 * 200, W = 120, H = 120, Fill = "accent" };
                s.Elements.Add(e);
                s.Animations.Add(new SlideAnimation { ElementId = e.Id, Effect = effects[i], Start = AnimStart.OnClick, Direction = (AnimDirection)(i % 4) });
            }
            var player = new SlidePlayer(s);
            var host = new Window { Width = 400, Height = 260, Content = new System.Windows.Controls.Viewbox { Child = player.View }, ShowInTaskbar = false, Left = -2000 };
            host.Show();
            player.Start();
            Expect(player.ClickCount == effects.Length, "clicks");
            int clicks = 0;
            while (player.Advance()) clicks++;
            Expect(clicks == effects.Length, $"{clicks} clicks played");
            await Idle();
            for (int i = 0; i < effects.Length; i++)
            {
                var fe = player.VisualOf(s.Elements[i].Id)!;
                var cat = Animations.Category(effects[i]);
                if (cat == AnimCategory.Entrance) Expect(fe.Opacity > 0.99, $"{effects[i]} didn't end visible ({fe.Opacity})");
                if (cat == AnimCategory.Exit && effects[i] is not (AnimEffect.WipeOut)) Expect(fe.Opacity < 0.01, $"{effects[i]} didn't end hidden ({fe.Opacity})");
            }
            host.Close();
        });

        await Check("Morph: duplicated slides pair up", () =>
        {
            var deck = SampleDecks.Create()[2];
            var sun = deck.Slides[2];
            var morph = deck.Slides[3];
            Expect(morph.Transition == TransitionKind.Morph, "the sample's Morph slide is missing");
            var match = Morph.Match(sun, morph);
            Expect(match.Count == morph.Elements.Count, $"{match.Count} of {morph.Elements.Count} matched");
            var copy = SlideFactory.CloneSlide(morph);
            Expect(Morph.Match(morph, copy).Count == copy.Elements.Count, "a copy of a copy");
            var other = deck.Slides[^1];
            Expect(Morph.Match(sun, other).Count < other.Elements.Count, "unrelated slides shouldn't fully match");
        });

        await Check("slide show: animations take clicks, Morph plays", async () =>
        {
            window.OpenSample(2);
            await Idle();
            var p = window.Doc.Pres;
            var rocky = p.Slides.First(s => s.Title == "Four small worlds");
            int clicks = Animations.Clicks(rocky);
            Expect(clicks == 1, "the sample should take one click");
            var show = window.Present(window.Doc, rocky)!;
            await Idle();
            Expect(show.Current == rocky && show.Player!.HasMoreClicks, "should wait for a click");
            var body = rocky.Elements.First(e => e.Role == "body");
            Expect(show.Player.VisualOf(body.Id)!.Opacity < 0.01, "bullets should start hidden");
            show.Next();
            await Idle();
            Expect(show.Current == rocky, "the first click should play the animation, not change slides");
            Expect(show.Player.VisualOf(body.Id)!.Opacity > 0.99, "bullets didn't appear");
            show.Next();
            Expect(show.Current == rocky.Next, "the second click should go to the next slide");
            show.Previous();
            await Idle();
            Expect(show.Current == rocky && show.Player!.VisualOf(body.Id)!.Opacity > 0.99, "going back shows the slide finished");
            show.GoTo(4);
            Expect(show.Current!.Transition == TransitionKind.Morph, "Morph slide");
            show.Close();
            await Idle();
        });

        await Check("editor: Animations tab, pane, painter and preview", async () =>
        {
            window.OpenSample(0);
            await Idle();
            var slide = window.Doc.Pres.Slides[2];
            window.OpenSlide(slide, "slides");
            await Idle();
            var view = (EditorView)window.CurrentPage!;
            view.SetTab("Animations");
            var target = view.Current.Elements.First(e => e.Role == "title");
            view.Canvas.Select(target);
            view.ApplyEffect(AnimEffect.FlyIn);
            Expect(view.Current.Animations.Count(a => a.ElementId == target.Id) == 1, "effect not added");
            view.ApplyEffect(AnimEffect.Zoom);
            Expect(view.Current.Animations.Single(a => a.ElementId == target.Id).Effect == AnimEffect.Zoom, "picking another effect should change it");
            AnimationOps.Add(view.Doc, view.Current, [target], AnimEffect.Pulse);
            Expect(view.Current.Animations.Count(a => a.ElementId == target.Id) == 2, "add animation");
            if (!view.AnimationPaneVisible) view.ToggleAnimationPane();
            await Idle();
            Expect(view.AnimationPaneVisible, "pane");
            var other = view.Current.Elements.FirstOrDefault(e => e != target && !e.Locked);
            if (other != null)
            {
                AnimationOps.Paint(view.Doc, view.Current, view.Current.Animations.First(a => a.ElementId == target.Id).Clone(), [other]);
                Expect(view.Current.Animations.Any(a => a.ElementId == other.Id), "painter");
            }
            AnimationOps.Move(view.Doc, view.Current, view.Current.Animations[^1], -1);
            view.PreviewAnimations();
            Expect(view.IsPreviewing, "preview");
            view.StopPreview();
            int built = AnimationOps.BuildSlide(view.Doc, view.Current);
            Expect(built > 0 && view.Current.Animations.Count == built, "build slide");
            view.ToggleAnimationPane();
            view.Undo();
            await Idle();
            window.GoTo("animations", force: true);
            await Idle();
            Expect(((AnimationsView)window.CurrentPage!).RowCount == window.Doc.Pres.Slides.Count, "Animations page rows");
        });

        await Check("animations survive .slidehawk round trips and are dropped cleanly from .pptx", () =>
        {
            var deck = SampleDecks.Create()[2];
            var path = Path.Combine(Temp, "anim" + PresentationFile.Extension);
            PresentationFile.Save(deck, path);
            var back = PresentationFile.Load(path);
            Expect(back.Slides.Sum(s => s.Animations.Count) == deck.Slides.Sum(s => s.Animations.Count) && back.Slides.Sum(s => s.Animations.Count) > 0, "animations lost");
            Expect(back.Slides[3].Elements.All(e => e.MorphKey != null), "Morph keys lost");
            var pptx = Path.Combine(Temp, "anim.pptx");
            PresentationFile.Save(deck, pptx);
            Expect(PresentationFile.Load(pptx).Slides.Count == deck.Slides.Count, "pptx");
        });
    }

    private static async Task MediaTests(MainWindow window)
    {
        await Check("video and audio: insert, draw, save, play in the show", async () =>
        {
            window.NewPresentation();
            window.GoTo("slides", force: true);
            await Idle();
            var view = (EditorView)window.CurrentPage!;
            var fake = Path.Combine(Temp, "clip.mp4");
            File.WriteAllBytes(fake, Enumerable.Range(0, 4096).Select(i => (byte)(i % 251)).ToArray());
            var song = Path.Combine(Temp, "song.mp3");
            File.WriteAllBytes(song, Enumerable.Range(0, 2048).Select(i => (byte)(i % 199)).ToArray());
            var video = view.InsertMediaFile(fake) ?? throw new InvalidOperationException("video not inserted");
            var audio = view.InsertMediaFile(song) ?? throw new InvalidOperationException("audio not inserted");
            Expect(video.Kind == MediaKind.Video && audio.Kind == MediaKind.Audio, "kinds");
            view.Canvas.Select(video);
            view.Canvas.Change(x => ((MediaClip)x).Loop = true, x => x == video);
            view.Canvas.Select(audio);
            view.Canvas.Change(x => { ((MediaClip)x).PlayAcrossSlides = true; ((MediaClip)x).HideDuringShow = true; }, x => x == audio);
            Expect(SlideImages.Render(view.Current, 640).PixelWidth == 640, "render");
            var p = window.Doc.Pres;
            var path = Path.Combine(Temp, "media" + PresentationFile.Extension);
            PresentationFile.Save(p, path);
            var back = PresentationFile.Load(path);
            var v2 = back.Slides[0].Elements.OfType<MediaClip>().First(m => m.Kind == MediaKind.Video);
            Expect(v2.Loop && back.MediaData(v2.MediaId)!.Length == 4096, "video didn't survive saving");
            var pptx = Path.Combine(Temp, "media.pptx");
            PresentationFile.Save(p, pptx);
            Expect(PresentationFile.Load(pptx).Slides[0].Elements.OfType<PictureElement>().Any(), "video should become a picture in .pptx");
            Expect(MediaCache.PathFor(p, video.MediaId!) is string cached && File.Exists(cached), "media cache");
            var show = window.Present(window.Doc)!;
            await Idle();
            Expect(show.Player!.AcrossSlides.Count == 1, "background sound");
            Expect(show.Player.VisualOf(audio.Id)!.Visibility == Visibility.Hidden, "hidden sound icon");
            Expect(show.Player.HasMediaAt(new Point(video.X + 10, video.Y + 10)), "video hit test");
            show.Close();
            await Idle();
            SlideClipboard.CopyElements([video], p);
            var pasted = SlideClipboard.PasteElements(new Presentation());
            Expect(pasted.Count == 1 && pasted[0] is MediaClip, "copy and paste a video");
        });
    }

    private static async Task OutlineAndTemplateTests(MainWindow window)
    {
        await Check("outline: export, import, levels", () =>
        {
            var deck = SampleDecks.Create()[0];
            var text = OutlineOps.Export(deck);
            Expect(text.Split('\n').Count(l => l.Length > 0 && !l.StartsWith('\t')) == deck.Slides.Count, "one top-level line per slide");
            var p = new Presentation { Theme = SampleDecks.Themes[1] };
            var slides = OutlineOps.Import("My talk\n\tBy me\nFirst point\n\tOne\n\t\tDeeper\n\tTwo\n# Markdown heading\n- a bullet\n  - nested", p, titleFirst: true);
            Expect(slides.Count == 3, $"{slides.Count} slides");
            Expect(slides[0].Layout == SlideLayout.Title, "first slide is a title slide");
            var body = OutlineOps.Body(slides[1])!;
            Expect(body.Paragraphs.Count == 3 && body.Paragraphs[1].Level == 1, "levels");
            Expect(OutlineOps.Body(slides[2])!.Paragraphs.Count == 2, "markdown bullets");
            var s = SlideFactory.Create(SlideLayout.TitleOnly, p);
            p.Slides.Add(s);
            p.Renumber();
            OutlineOps.SetBody(s, "Added\n\tlater");
            Expect(OutlineOps.Body(s) != null && OutlineOps.BodyText(s) == "Added\n\tlater", "bullets on a title-only slide");
        });

        await Check("outline page edits slides", async () =>
        {
            window.OpenSample(1);
            window.GoTo("outline", force: true);
            await Idle();
            var view = (OutlineView)window.CurrentPage!;
            Expect(view.CardCount == window.Doc.Pres.Slides.Count, "a card per slide");
            int before = window.Doc.Pres.Slides.Count;
            Expect(view.AddOutline("Extra slide\n\tWith a bullet") == 1, "add outline");
            Expect(window.Doc.Pres.Slides.Count == before + 1 && window.Doc.Pres.Slides[^1].Title == "Extra slide", "slide added");
        });

        await Check("templates: built in, save, use, delete", async () =>
        {
            var builtIn = Templates.BuiltIn();
            Expect(builtIn.Count >= 9, "built-in templates");
            foreach (var t in builtIn)
            {
                var p = Templates.NewFrom(t);
                Expect(p.Slides.Count > 0, $"{t.Name} is empty");
                SlideImages.Render(p.Slides[0], 320);
            }
            window.OpenSample(3);
            var path = Templates.Save(window.Doc.Pres, "SlideHawk self-test template");
            try
            {
                var mine = Templates.Mine().FirstOrDefault(m => m.Path == path) ?? throw new InvalidOperationException("saved template not listed");
                window.GoTo("templates", force: true);
                await Idle();
                Expect(((TemplatesView)window.CurrentPage!).MineCount >= 1, "My templates");
                window.NewFromTemplate(mine);
                await Idle();
                Expect(window.Doc.FilePath == null && window.Doc.Pres.Slides.Count == SampleDecks.Create()[3].Slides.Count, "new from template");
                Templates.Delete(mine);
                Expect(!File.Exists(path), "delete");
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        });
    }

    private static async Task InkAndZoomTests(MainWindow window)
    {
        await Check("slide show: pen, highlighter, eraser, laser, zoom, keep ink", async () =>
        {
            window.OpenSample(0);
            await Idle();
            var doc = window.Doc;
            var first = doc.Pres.Slides[0];
            int before = first.Elements.Count;
            var show = window.Present(doc)!;
            await Idle();
            foreach (var tool in Enum.GetValues<ShowTool>()) { show.SetTool(tool); Expect(show.Tool == tool, $"tool {tool}"); }
            show.SetTool(ShowTool.Arrow);
            show.SetPenColor(SlideShowWindow.PenColors[3]);
            show.AddStroke(new Point(100, 100), new Point(300, 160), new Point(500, 120));
            show.ZoomAt(new Point(640, 360), 2);
            Expect(show.IsZoomed, "zoom");
            show.ResetZoom();
            Expect(!show.IsZoomed, "unzoom");
            show.Next();
            Expect(show.Ink.ContainsKey(first.Id), "ink should stay with its slide");
            show.Previous();
            Expect(show.Ink.ContainsKey(first.Id), "ink comes back with the slide");
            int kept = show.KeepInk();
            Expect(kept == 1 && first.Elements.Count == before + 1 && first.Elements[^1] is PictureElement { Name: "Ink" }, "ink kept as a picture");
            show.Close();
            await Idle();
            doc.Undo();
        });
    }

    // ===== 0.4: comments, links, footer, diagrams, accessibility, history, compare, rehearse =====

    private static async Task ReviewTests(MainWindow window)
    {
        await Check("comments: add, reply, resolve, next, delete with the slide", async () =>
        {
            window.OpenSample(0);
            await Idle();
            var doc = window.Doc;
            var p = doc.Pres;
            var s2 = p.Slides[2];
            var c = CommentOps.Add(doc, s2, s2.Elements.First(e => e.Role == "title"), "Can we shorten this?");
            CommentOps.Reply(doc, c, "Done");
            var c2 = CommentOps.Add(doc, p.Slides[4], null, "Check the numbers");
            Expect(p.Comments.Count == 2 && c.Replies.Count == 1, "add and reply");
            Expect(CommentOps.NextWithComments(p, p.Slides[0], 1) == s2 && CommentOps.NextWithComments(p, s2, 1) == p.Slides[4] && CommentOps.NextWithComments(p, p.Slides[4], 1) == s2, "next comment");
            CommentOps.SetResolved(doc, c, true);
            Expect(CommentOps.NextWithComments(p, p.Slides[4], 1) == p.Slides[4], "resolved comments are skipped");
            var back = DocJson.Deserialize(DocJson.Serialize(p), p.Media);
            Expect(back.Comments.Count == 2 && back.Comments[0].Replies.Count == 1 && back.Comments[0].Resolved, "comments don't survive saving");
            window.OpenSlide(s2, "slides");
            await Idle();
            var view = (EditorView)window.CurrentPage!;
            view.NewComment();
            await Idle();
            Expect(view.CommentsPaneVisible, "comments pane");
            view.FormatPanel.ShowResolved = true;
            view.FormatPanel.Show();
            Expect(view.FormatPanel.CommentCards == 1, "the slide's comment isn't in the pane");
            view.SetTab("Review");
            view.ToggleCommentsPane();
            SlideOps.Delete(doc, [p.Slides[4]]);
            Expect(!p.Comments.Contains(c2) && p.Comments.Count == 1, "deleting a slide should delete its comments");
            CommentOps.DeleteAll(doc);
            Expect(p.Comments.Count == 0, "delete all");
        });

        await Check("links: slide links and actions work in the show", async () =>
        {
            window.OpenSample(2);
            await Idle();
            var doc = window.Doc;
            var p = doc.Pres;
            var title = p.Slides[0].Elements.First(e => e.Role == "title");
            title.Link = "slide:" + p.Slides[5].Id;
            var sub = p.Slides[0].Elements.FirstOrDefault(e => e.Role == "subtitle");
            if (sub != null) sub.Link = Links.Last;
            doc.Commit();
            Expect(Links.Describe(title.Link, p).StartsWith("Slide 6"), "describe");
            var show = window.Present(doc)!;
            await Idle();
            show.FollowLink(title.Link);
            Expect(show.Current == p.Slides[5], "slide link");
            show.FollowLink(Links.First);
            Expect(show.Current == p.Slides[0], "first slide action");
            show.FollowLink("https://example.com"); // opens nothing in the self-test
            show.Close();
            await Idle();
            var back = PresentationFile.Load(Path.Combine(Temp, "links" + PresentationFile.Extension).Also(path => PresentationFile.Save(p, path)));
            Expect(back.Slides[0].Elements.First(e => e.Role == "title").Link == title.Link, "links don't survive saving");
        });

        await Check("header & footer: numbers, date and text on slides", () =>
        {
            var deck = SampleDecks.Create()[3];
            deck.Footer = new FooterSettings { SlideNumber = true, Date = true, ShowFooter = true, Text = "Confidential" };
            var view = SlideRenderer.Render(deck.Slides[2]);
            var footer = view.Children.OfType<Grid>().FirstOrDefault(g => g.Tag as string == "footer") ?? throw new InvalidOperationException("no footer");
            var texts = footer.Children.OfType<TextBlock>().Select(t => t.Text).ToList();
            Expect(texts.Contains("3") && texts.Contains("Confidential") && texts.Count == 3, $"footer shows: {string.Join(", ", texts)}");
            Expect(SlideRenderer.Render(deck.Slides[0]).Children.OfType<Grid>().All(g => g.Tag as string != "footer"), "title slides skip the footer");
            Expect(new SlidePlayer(deck.Slides[2], playMedia: false).VisualOf(deck.Slides[2].Elements[0].Id) != null, "the player still finds the elements with a footer");
        });

        await Check("insert: diagrams, text art, symbols and date", async () =>
        {
            window.NewPresentation();
            window.GoTo("slides", force: true);
            await Idle();
            var view = (EditorView)window.CurrentPage!;
            window.AddSlide();
            await Idle();
            view = (EditorView)window.CurrentPage!;
            foreach (var kind in Enum.GetValues<DiagramKind>())
            {
                var shapes = view.InsertDiagram(kind, ["One", "Two", "Three", "Four", "Five"]);
                Expect(shapes.Count >= 5, $"{kind}: {shapes.Count} shapes");
                Expect(shapes.All(e => e.X >= -2 && e.Y >= -2 && e.X + e.W <= window.Doc.Pres.Width + 2 && e.Y + e.H <= window.Doc.Pres.Height + 2), $"{kind} goes off the slide");
                view.Canvas.DeleteSelection();
            }
            for (int i = 0; i < EditorView.TextArtNames.Length; i++) view.InsertTextArt(i);
            view.InsertTextHere("★");
            view.InsertTextHere(EditorView.DateChoices(DateTime.Now).First(), 32);
            Expect(view.Current.Elements.OfType<TextFrame>().Count(t => t.Name == "Text art") == EditorView.TextArtNames.Length, "text art");
            Expect(view.Current.Elements.OfType<TextFrame>().Any(t => t.PlainText == "★"), "symbol");
            Expect(SlideImages.Render(view.Current, 640).PixelWidth == 640, "render");
            var shot = ScreenCapture.Capture();
            Lines.Add($"      (screenshot {(shot == null ? "not available" : $"{shot.PixelWidth}x{shot.PixelHeight}")})");
        });

        await Check("accessibility checker finds and fixes problems", () =>
        {
            Expect(Math.Abs(Accessibility.ContrastRatio(Colors.Black, Colors.White) - 21) < 0.01, "contrast math");
            var p = SampleDecks.Create()[3];
            var chart = p.Slides.SelectMany(s => s.Elements).OfType<ChartElement>().First();
            chart.AltText = "";
            var s0 = p.Slides[1];
            var faint = SlideFactory.Text("", 100, 100, 400, 60, 20, color: "bg", text: "Hard to see");
            s0.Elements.Add(faint);
            var untitled = SlideFactory.Create(SlideLayout.Blank, p);
            p.Slides.Add(untitled);
            p.Renumber();
            var issues = Accessibility.Check(p);
            Expect(issues.Any(i => i.Kind == A11yKind.AltText && i.Element == chart), "chart alt text");
            Expect(issues.Any(i => i.Kind == A11yKind.Contrast && i.Element == faint), "contrast");
            Expect(issues.Any(i => i.Kind == A11yKind.Title && i.Slide == untitled), "missing title");
            chart.AltText = "Revenue by region";
            Expect(!Accessibility.Check(p).Any(i => i.Element == chart), "fixing alt text");
        });

        await Check("version history: saves, lists, restores", async () =>
        {
            window.OpenSample(1);
            await Idle();
            var doc = window.Doc;
            var path = Path.Combine(Temp, "history" + PresentationFile.Extension);
            var folder = VersionHistory.FolderFor(path);
            try
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
                FileDialogs.AutoAnswer = _ => path;
                Expect(window.SaveAs(), "save");
                int slides = doc.Pres.Slides.Count;
                SlideOps.NewSlide(doc, doc.Pres.Slides[0]);
                Expect(window.Save(), "second save");
                Expect(VersionHistory.List(path).Count == 2, $"{VersionHistory.List(path).Count} versions");
                Expect(VersionHistory.Snapshot(doc.Pres, path) == null, "an unchanged save shouldn't add a version");
                var named = VersionHistory.Snapshot(doc.Pres, path, "Named");
                Expect(named != null && VersionHistory.List(path).First().Label == "Named", "named version");
                var oldest = VersionHistory.List(path).Last();
                doc.ReplaceWith(PresentationFile.Load(oldest.Path));
                Expect(doc.Pres.Slides.Count == slides, "restore");
                doc.Undo();
                Expect(doc.Pres.Slides.Count == slides + 1, "undo the restore");
                window.GoTo("share", force: true);
                await Idle();
                Expect(((ShareView)window.CurrentPage!).VersionCount == 3, "Share page versions");
            }
            finally
            {
                FileDialogs.AutoAnswer = _ => null;
                try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch { }
            }
        });

        await Check("compare: finds changes and takes them", async () =>
        {
            window.OpenSample(0);
            await Idle();
            var doc = window.Doc;
            var mine = doc.Pres;
            var theirs = DocJson.Deserialize(DocJson.Serialize(mine), mine.Media).Renumber();
            OutlineOps.SetTitle(theirs.Slides[1], "A new agenda title");
            theirs.Slides[3].Notes = "Their notes";
            var extra = SlideFactory.Create(SlideLayout.Content, theirs);
            OutlineOps.SetTitle(extra, "Their new slide");
            theirs.Slides.Insert(2, extra);
            theirs.Slides.RemoveAt(theirs.Slides.Count - 1);
            theirs.Renumber();
            var path = Path.Combine(Temp, "theirs" + PresentationFile.Extension);
            PresentationFile.Save(theirs, path);
            window.CompareWithFile(path);
            await Idle();
            var share = (ShareView)window.CurrentPage!;
            var diffs = share.LastCompare ?? throw new InvalidOperationException("no comparison");
            Expect(diffs.Count(d => d.Kind == DiffKind.Changed) == 2, $"{diffs.Count(d => d.Kind == DiffKind.Changed)} changed");
            Expect(diffs.Count(d => d.Kind == DiffKind.Added) == 1 && diffs.Count(d => d.Kind == DiffKind.Removed) == 1, "added and removed");
            int before = mine.Slides.Count;
            var loaded = PresentationFile.Load(path);
            foreach (var d in Compare.Run(mine, loaded).Where(d => d.Kind != DiffKind.Same).ToList()) Compare.Apply(doc, loaded, d);
            Expect(doc.Pres.Slides.Count == before, "apply all");
            Expect(Compare.Run(doc.Pres, loaded).All(d => d.Kind == DiffKind.Same), "after taking everything they should match");
        });

        await Check("rehearse and record keep timings and narration", async () =>
        {
            Expect(Math.Abs(NarrationRecorder.WavSeconds(NarrationRecorder.SilentWav(2)) - 2) < 0.01, "wav length");
            window.OpenSample(3);
            await Idle();
            var doc = window.Doc;
            var p = doc.Pres;
            var show = window.Present(doc, null, ShowMode.Rehearse)!;
            show.AskToKeep = false;
            await Idle();
            show.AddTime(p.Slides[0], 12.4);
            show.AddTime(p.Slides[1], 30);
            Expect(show.Apply() >= 2, "apply rehearsal");
            Expect(p.Slides[0].AdvanceAfter == 12 && p.Slides[1].AdvanceAfter == 30, "timings");
            show.Close();
            await Idle();
            var rec = window.Present(doc, p.Slides[1], ShowMode.Record)!;
            rec.AskToKeep = false;
            await Idle();
            rec.AddTime(p.Slides[1], 5);
            rec.Takes[p.Slides[1].Id] = NarrationRecorder.SilentWav(1.5);
            rec.Apply();
            rec.Close();
            await Idle();
            var narration = Narration.Of(p.Slides[1]) ?? throw new InvalidOperationException("no narration");
            Expect(Math.Abs(narration.Length - 1.5) < 0.05 && narration.AutoPlay && narration.HideDuringShow, "narration clip");
            window.GoTo("rehearse", force: true);
            await Idle();
            Expect(((RehearseView)window.CurrentPage!).RowCount == p.Slides.Count, "Rehearse page");
            var back = DocJson.Deserialize(DocJson.Serialize(p), p.Media);
            Expect(Narration.Of(back.Slides[1]) != null, "narration survives saving");
        });
    }

    // ===== Slide show =====

    private static async Task ShowTests(MainWindow window)
    {
        for (int d = 0; d < SampleDecks.Create().Length; d++)
        {
            int index = d;
            await Check($"slide show {index + 1}", async () =>
            {
                window.OpenSample(index);
                await Idle();
                var p = window.Doc.Pres;
                p.Slides[1].Hidden = true;
                window.Doc.Commit();
                var visible = p.Slides.Where(s => !s.Hidden).ToList();
                var show = window.Present(window.Doc) ?? throw new InvalidOperationException("show didn't start");
                await Idle();
                Expect(show.Current == visible[0], "didn't start on the first slide");
                while (show.Current == visible[0] && show.Player?.HasMoreClicks == true) show.Next();
                show.Next();
                Expect(show.Current == visible[1], "didn't skip the hidden slide");
                // Animated slides take extra clicks
                int guard = 0;
                while (!(show.Current == visible[^1] && show.Player?.HasMoreClicks != true) && guard++ < 200) { show.Next(); await Idle(); }
                Expect(show.Current == visible[^1], "didn't reach the last slide");
                show.Next();
                Expect(show.AtEnd, "no end screen");
                show.Previous();
                Expect(show.Current == visible[^1], "couldn't go back from the end");
                show.GoTo(2);
                Expect(show.Current == p.Slides[1], "GoTo a hidden slide");
                show.Close();
                await Idle();
                p.Loop = true;
                show = window.Present(window.Doc, visible[^1])!;
                show.Next();
                Expect(show.Current == visible[0], "loop didn't start over");
                show.Close();
                await Idle();
            });
        }
    }
}
