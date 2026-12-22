using System.IO;
using System.Windows;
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
                    if (index > 0 && module.Key is not ("home" or "design" or "transitions" or "media")) continue;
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
                show.Next();
                Expect(show.Current == visible[1], "didn't skip the hidden slide");
                for (int i = 2; i < visible.Count; i++) { show.Next(); await Idle(); }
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
