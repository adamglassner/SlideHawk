using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using SlideHawk.Models;
using SlideHawk.Services;
using SlideHawk.Views;

namespace SlideHawk;

public partial class MainWindow : Window
{
    public static MainWindow? Instance { get; private set; }

    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(2.6) };
    private readonly DispatcherTimer _recoverTimer = new();
    private Slide? _pendingSlide;
    private Action<EditorView>? _pendingEditorAction;

    /// <summary>The open presentation, its file and its undo history.</summary>
    public DocumentSession Doc { get; private set; }

    /// <summary>The id of the slide last selected on any page, so switching views keeps your place.</summary>
    public string? CurrentSlideId { get; private set; }

    public Slide? CurrentSlide => CurrentSlideIn(Doc);

    public Slide? CurrentSlideIn(DocumentSession doc) => doc.Pres.Slides.FirstOrDefault(s => s.Id == CurrentSlideId) ?? doc.Pres.Slides.FirstOrDefault();

    public static string RecoveryFolder => Path.Combine(AppSettings.Root, "Recovery");
    private static string RecoveryFile => Path.Combine(RecoveryFolder, "recovered" + PresentationFile.Extension);
    private static string RecoveryInfo => Path.Combine(RecoveryFolder, "recovered.txt");

    public MainWindow()
    {
        InitializeComponent();
        Instance = this;
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); HideToast(); };

        Doc = new DocumentSession(SampleDecks.Create()[0]);
        AttachDoc();

        NavList.ItemsSource = ModuleCatalog.Sidebar;
        App.ThemeChanged += OnThemeChanged;
        SourceInitialized += (_, _) => SystemTheme.ApplyTitleBar(this, App.IsDark);
        UpdateThemeButton();
        RestorePlacement();
        AllowDrop = true;
        Drop += OnFileDrop;

        _recoverTimer.Interval = TimeSpan.FromMinutes(Math.Clamp(App.Settings.AutoRecoverMinutes, 1, 60));
        _recoverTimer.Tick += (_, _) => SaveRecovery();
        if (!SelfTest.IsRunning && !Screenshots.IsRunning) _recoverTimer.Start();

        Loaded += async (_, _) =>
        {
            if (SelfTest.IsRunning) { Application.Current.Shutdown(await SelfTest.RunAsync(this)); return; }
            if (Screenshots.IsRunning) { Application.Current.Shutdown(await Screenshots.RunAsync(this)); return; }
            if (App.StartFile != null) OpenFile(App.StartFile);
            else OfferRecovery();
        };

        GoTo(App.StartPage ?? "home");
    }

    // ----- The open presentation -----

    private void AttachDoc()
    {
        Doc.StatusChanged += UpdateStatus;
        Doc.Changed += _ => BuildDeckList();
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        Title = $"{(Doc.IsDirty ? "• " : "")}{Doc.DisplayName} - SlideHawk";
        FileTitle.Text = Doc.DisplayName;
        FileGlyph.Text = Doc.IsDirty ? Ic.Save : Ic.CheckCircle;
        SyncDetail.Text = Doc.FilePath == null
            ? (Doc.IsDirty ? "Not saved yet. Ctrl+S to save." : "Not saved yet.")
            : (Doc.IsDirty ? "Unsaved changes. Ctrl+S to save." : $"Saved{(Doc.IsPowerPoint ? " as PowerPoint" : "")} in {Path.GetFileName(Path.GetDirectoryName(Doc.FilePath))}.");
        SyncDetail.ToolTip = Doc.FilePath;
    }

    /// <summary>Swaps in another presentation (after asking about unsaved changes). Returns false if the user cancelled.</summary>
    public bool Replace(DocumentSession doc, string page = "slides")
    {
        if (!ConfirmDiscard()) return false;
        Doc = doc;
        AttachDoc();
        CurrentSlideId = doc.Pres.Slides.FirstOrDefault()?.Id;
        DeleteRecovery();
        GoTo(page, force: true);
        return true;
    }

    /// <summary>Asks to save unsaved changes. True means go ahead (saved or discarded).</summary>
    public bool ConfirmDiscard()
    {
        if (!Doc.IsDirty) return true;
        int choice = HawkDialog.Choose("Save your changes?", $"\"{Doc.DisplayName}\" has changes that aren't saved.", ["Save", "Don't save", "Cancel"], 0, 2, Ic.Save);
        if (choice == 2 || choice < 0) return false;
        if (choice == 0) return Save();
        return true;
    }

    public void NewPresentation(DeckTheme? theme = null)
    {
        theme ??= SampleDecks.FindTheme(App.Settings.DefaultTheme) ?? SampleDecks.Themes[0];
        var p = new Presentation { Title = "Presentation", Author = App.Settings.Author, Theme = theme.Clone() };
        if (!App.Settings.DefaultWidescreen) { p.Width = 960; p.Height = 720; }
        p.Slides.Add(SlideFactory.Create(SlideLayout.Title, p));
        Replace(new DocumentSession(p.Renumber()));
    }

    public void OpenSample(int index)
    {
        var decks = SampleDecks.Create();
        if (index < 0 || index >= decks.Length) return;
        Replace(new DocumentSession(decks[index]));
    }

    public void OpenWithDialog()
    {
        var path = FileDialogs.Open("Open a presentation", PresentationFile.OpenFilter);
        if (path != null) OpenFile(path);
    }

    public bool OpenFile(string path)
    {
        if (Doc.FilePath != null && string.Equals(Path.GetFullPath(Doc.FilePath), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
        {
            GoTo("slides");
            return true;
        }
        if (!File.Exists(path)) { HawkDialog.Error("Couldn't find that file", path); return false; }
        if (!PresentationFile.IsSupported(path)) { HawkDialog.Error("SlideHawk can't open this file", "SlideHawk opens .slidehawk and PowerPoint .pptx presentations."); return false; }
        if (!ConfirmDiscard()) return false;
        Presentation p;
        try { p = PresentationFile.Load(path); }
        catch (Exception ex) { HawkDialog.Error("Couldn't open that presentation", $"{Path.GetFileName(path)}: {ex.Message}"); return false; }
        if (p.Slides.Count == 0) p.Slides.Add(SlideFactory.Create(SlideLayout.Title, p));
        Doc = new DocumentSession(p.Renumber(), path);
        AttachDoc();
        CurrentSlideId = p.Slides[0].Id;
        App.Settings.AddRecent(path);
        DeleteRecovery();
        GoTo("slides", force: true);
        if (Path.GetExtension(path).Equals(".pptx", StringComparison.OrdinalIgnoreCase)) Toaster.Show($"Opened {Path.GetFileName(path)}. Animations, video and SmartArt in PowerPoint files aren't kept yet.");
        return true;
    }

    /// <summary>Saves to the current file, or asks where. Returns false if cancelled or failed.</summary>
    public bool Save()
    {
        CommitPendingEdits();
        if (Doc.FilePath == null) return SaveAs();
        return SaveTo(Doc.FilePath);
    }

    public bool SaveAs()
    {
        CommitPendingEdits();
        bool pptx = Doc.FilePath != null ? Doc.IsPowerPoint : App.Settings.SavePptxByDefault;
        var name = Doc.FilePath != null ? Path.GetFileNameWithoutExtension(Doc.FilePath) : SafeName(Doc.Pres.Title);
        var path = FileDialogs.Save("Save presentation", PresentationFile.SaveFilter, name + (pptx ? ".pptx" : PresentationFile.Extension), pptx ? 2 : 1);
        return path != null && SaveTo(path);
    }

    private bool SaveTo(string path)
    {
        try
        {
            Doc.Pres.Edited = DateTime.Now;
            if (string.IsNullOrWhiteSpace(Doc.Pres.Author)) Doc.Pres.Author = App.Settings.Author;
            PresentationFile.Save(Doc.Pres, path);
            try { VersionHistory.Snapshot(Doc.Pres, path); } catch { /* history is a convenience */ }
            Doc.MarkSaved(path);
            App.Settings.AddRecent(path);
            DeleteRecovery();
            BuildDeckList();
            Toaster.Show($"Saved {Path.GetFileName(path)}.");
            return true;
        }
        catch (Exception ex)
        {
            HawkDialog.Error("Couldn't save", $"{Path.GetFileName(path)}: {ex.Message}");
            return false;
        }
    }

    private static string SafeName(string title)
    {
        var name = string.Concat((string.IsNullOrWhiteSpace(title) ? "Presentation" : title).Split(Path.GetInvalidFileNameChars()));
        return name.Length > 80 ? name[..80] : name;
    }

    /// <summary>Notes and text being typed are saved into the presentation before saving or switching pages.</summary>
    private void CommitPendingEdits()
    {
        if (CurrentPage is EditorView ed) ed.CommitEdits();
        else if (CurrentPage is OutlineView ov) ov.CommitEdits();
    }

    /// <summary>Export: PDF (slides, notes pages or handouts), pictures of every slide, or a copy as .pptx / .slidehawk.</summary>
    public void Export()
    {
        CommitPendingEdits();
        var p = Doc.Pres;
        var kind = HawkDialog.Choices(["PDF", "PNG pictures", "JPEG pictures", "PowerPoint copy", "SlideHawk copy"]);
        var layouts = HawkDialog.Choices(Exporter.Layouts.Select(l => l.Name));
        var hidden = HawkDialog.Check("Include hidden slides");
        var body = new StackPanel { Width = 460 };
        body.Children.Add(HawkDialog.Field("Export as", kind));
        var layoutField = HawkDialog.Field("PDF pages", layouts, "Handouts and notes pages are letter-sized.");
        body.Children.Add(layoutField);
        body.Children.Add(hidden);
        kind.Changed += () => layoutField.Visibility = kind.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (!HawkDialog.Form("Export", $"{Doc.DisplayName} · {p.Slides.Count} slides", body, "Export…", Ic.Export)) return;
        bool includeHidden = hidden.IsChecked == true;
        string name = Doc.FilePath != null ? Path.GetFileNameWithoutExtension(Doc.FilePath) : SafeName(p.Title);
        try
        {
            switch (kind.SelectedIndex)
            {
                case 0:
                {
                    var layout = Exporter.Layouts[layouts.SelectedIndex].Layout;
                    var path = FileDialogs.Save("Export PDF", "PDF (*.pdf)|*.pdf", name + (layout == PageLayout.Slides ? "" : layout == PageLayout.Notes ? " notes" : " handout") + ".pdf");
                    if (path == null) return;
                    Mouse.OverrideCursor = Cursors.Wait;
                    Exporter.SavePdf(p, path, layout, includeHidden);
                    Toaster.Show($"Exported {Path.GetFileName(path)}.");
                    break;
                }
                case 1 or 2:
                {
                    var folder = FileDialogs.Folder("Choose a folder for the pictures");
                    if (folder == null) return;
                    folder = Path.Combine(folder, name);
                    Mouse.OverrideCursor = Cursors.Wait;
                    var files = Exporter.SavePictures(p, folder, kind.SelectedIndex == 2, includeHidden);
                    Toaster.Show($"Saved {files.Count} pictures to {folder}.");
                    break;
                }
                default:
                {
                    bool pptx = kind.SelectedIndex == 3;
                    var path = FileDialogs.Save("Save a copy", pptx ? "PowerPoint presentation (*.pptx)|*.pptx" : "SlideHawk presentation (*.slidehawk)|*.slidehawk", name + (pptx ? ".pptx" : PresentationFile.Extension));
                    if (path == null) return;
                    Mouse.OverrideCursor = Cursors.Wait;
                    var copy = DocJson.Deserialize(DocJson.Serialize(p), p.Media);
                    if (!includeHidden) copy.Slides.RemoveAll(s => s.Hidden);
                    PresentationFile.Save(copy.Renumber(), path);
                    Toaster.Show($"Saved a copy as {Path.GetFileName(path)}.");
                    break;
                }
            }
        }
        catch (Exception ex) { Mouse.OverrideCursor = null; HawkDialog.Error("Couldn't export", ex.Message); }
        finally { Mouse.OverrideCursor = null; }
    }

    public void Print()
    {
        CommitPendingEdits();
        var layouts = HawkDialog.Choices(Exporter.Layouts.Select(l => l.Name));
        var hidden = HawkDialog.Check("Print hidden slides");
        var body = new StackPanel { Width = 460 };
        body.Children.Add(HawkDialog.Field("Print", layouts));
        body.Children.Add(hidden);
        if (!HawkDialog.Form("Print", Doc.DisplayName, body, "Next…", Ic.Print)) return;
        try { Exporter.Print(Doc.Pres, Exporter.Layouts[layouts.SelectedIndex].Layout, hidden.IsChecked == true, CurrentSlide); }
        catch (Exception ex) { HawkDialog.Error("Couldn't print", ex.Message); }
    }

    // ----- Recovery -----

    private void SaveRecovery()
    {
        if (!App.Settings.AutoRecover || !Doc.IsDirty || SelfTest.IsRunning || Screenshots.IsRunning) return;
        try
        {
            Directory.CreateDirectory(RecoveryFolder);
            CommitPendingEdits();
            PresentationFile.Save(Doc.Pres, RecoveryFile);
            File.WriteAllText(RecoveryInfo, Doc.FilePath ?? "");
        }
        catch { /* recovery is best effort */ }
    }

    private static void DeleteRecovery()
    {
        if (SelfTest.IsRunning || Screenshots.IsRunning) return;
        try { if (File.Exists(RecoveryFile)) File.Delete(RecoveryFile); if (File.Exists(RecoveryInfo)) File.Delete(RecoveryInfo); } catch { }
    }

    private void OfferRecovery()
    {
        if (!File.Exists(RecoveryFile)) return;
        string original = File.Exists(RecoveryInfo) ? File.ReadAllText(RecoveryInfo).Trim() : "";
        var when = File.GetLastWriteTime(RecoveryFile);
        string what = original.Length > 0 ? $"\"{Path.GetFileName(original)}\"" : "an unsaved presentation";
        if (!HawkDialog.Confirm("Recover your work?", $"SlideHawk closed before you saved {what}. A copy from {when:MMM d 'at' h:mm tt} was kept.", "Recover", "Discard", Ic.History))
        {
            DeleteRecovery();
            return;
        }
        try
        {
            var p = PresentationFile.Load(RecoveryFile);
            var doc = new DocumentSession(p, original.Length > 0 ? original : null);
            doc.Commit();
            Doc = doc;
            AttachDoc();
            // Not yet saved back to the original: mark as changed so it gets saved
            CurrentSlideId = p.Slides.FirstOrDefault()?.Id;
            GoTo("slides", force: true);
            Toaster.Show("Recovered. Save to keep it.");
        }
        catch (Exception ex) { HawkDialog.Error("Couldn't recover", ex.Message); }
    }

    // ----- Navigation -----

    private string? _currentKey;
    private bool _selecting;

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (_selecting) return; // GoTo is choosing the page itself
        if (sender is FrameworkElement { DataContext: ModuleInfo module } && module.Key != _currentKey)
            Show(module);
    }

    /// <summary>Selects a sidebar section (or Settings) by key. <paramref name="force"/> rebuilds the page even if it's showing.</summary>
    public void GoTo(string key, bool force = false)
    {
        var module = ModuleCatalog.Find(key) ?? ModuleCatalog.Home;
        _selecting = true;
        try
        {
            if (module == ModuleCatalog.Settings)
                foreach (var m in ModuleCatalog.Sidebar) m.IsSelected = false;
            else
                module.IsSelected = true;
        }
        finally { _selecting = false; }
        if (force || _currentKey != module.Key) Show(module);
    }

    private void Show(ModuleInfo module)
    {
        CommitPendingEdits();
        _currentKey = module.Key;
        if (_pendingSlide != null) CurrentSlideId = _pendingSlide.Id;
        _pendingSlide = null;
        var slide = CurrentSlide;
        FrameworkElement page = module.Key switch
        {
            "home" => new HomeView(),
            "slides" => new EditorView(Doc, slide),
            "sorter" => new SorterView(Doc, slide),
            "presenter" => new PresenterView(Doc, slide),
            "design" => new DesignView(Doc),
            "transitions" => new TransitionsView(Doc),
            "media" => new InsertView(Doc),
            "outline" => new OutlineView(Doc, slide),
            "animations" => new AnimationsView(Doc),
            "templates" => new TemplatesView(),
            "rehearse" => new RehearseView(Doc),
            "share" => new ShareView(Doc),
            "settings" => new SettingsView(),
            _ => new ComingSoonView(module),
        };
        SetPage(page);
        BuildDeckList();
        if (page is EditorView editor && _pendingEditorAction != null)
        {
            var action = _pendingEditorAction;
            _pendingEditorAction = null;
            editor.Dispatcher.BeginInvoke(() => action(editor), DispatcherPriority.Loaded);
        }
    }

    /// <summary>Opens the Slides view (if needed) and runs <paramref name="action"/> on it, e.g. to insert something.</summary>
    public void WithEditor(Action<EditorView> action)
    {
        if (CurrentPage is EditorView ed && ed.Doc == Doc) { action(ed); return; }
        _pendingEditorAction = action;
        GoTo("slides", force: true);
    }

    /// <summary>Opens a slide in the Slides view and runs <paramref name="action"/> on it.</summary>
    public void WithSlideEditor(Slide slide, Action<EditorView> action)
    {
        _pendingSlide = slide;
        _pendingEditorAction = action;
        GoTo("slides", force: true);
    }

    /// <summary>Opens Share &amp; review and compares the open presentation with another file.</summary>
    public void CompareWithFile(string? path = null)
    {
        GoTo("share", force: true);
        (CurrentPage as ShareView)?.CompareWith(path);
    }

    /// <summary>Starts a new, unsaved presentation from a template.</summary>
    public void NewFromTemplate(TemplateInfo t)
    {
        Presentation p;
        try { p = Templates.NewFrom(t); }
        catch (Exception ex) { HawkDialog.Error("Couldn't open that template", ex.Message); return; }
        if (Replace(new DocumentSession(p))) Toaster.Show($"New presentation from \"{t.Name}\". Save it to keep it.");
    }

    /// <summary>Saves the open presentation as one of the user's templates.</summary>
    public void SaveAsTemplate()
    {
        CommitPendingEdits();
        var name = HawkDialog.Input("Save as template", "Your templates show up on the Templates page, ready to start new presentations from.",
            Doc.FilePath != null ? Path.GetFileNameWithoutExtension(Doc.FilePath) : Doc.Pres.Title, "Save", glyph: Ic.Template);
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            var path = Templates.Save(Doc.Pres, name.Trim());
            Toaster.Show($"Saved \"{Path.GetFileNameWithoutExtension(path)}\" to your templates.");
            if (_currentKey == "templates") GoTo("templates", force: true);
        }
        catch (Exception ex) { HawkDialog.Error("Couldn't save the template", ex.Message); }
    }

    /// <summary>Opens the presentation at one slide in a view.</summary>
    public void OpenSlide(Slide slide, string page = "slides")
    {
        _pendingSlide = slide;
        GoTo(page, force: true);
    }

    /// <summary>Pages call this when the selected slide changes, so the other views follow.</summary>
    public void SetCurrentSlide(Slide? slide) => CurrentSlideId = slide?.Id;

    /// <summary>Plays the slide show full screen, from <paramref name="from"/> or from the first slide.</summary>
    public SlideShowWindow? Present(DocumentSession doc, Slide? from = null, ShowMode mode = ShowMode.Normal)
    {
        CommitPendingEdits();
        if (doc.Pres.Slides.Count == 0 || doc.Pres.Slides.All(s => s.Hidden) && from == null)
        {
            Toaster.Show("There are no slides to show. Unhide a slide first.");
            return null;
        }
        var start = from ?? doc.Pres.Slides.FirstOrDefault(s => !s.Hidden) ?? doc.Pres.Slides[0];
        var show = new SlideShowWindow(doc.Pres, start, mode) { Owner = this, Doc = doc };
        show.Closed += (_, _) =>
        {
            if (show.LastSlide != null && doc == Doc)
            {
                CurrentSlideId = show.LastSlide.Id;
                if (CurrentPage is EditorView or SorterView or PresenterView or RehearseView) GoTo(_currentKey!, force: true);
            }
            Activate();
        };
        show.Show();
        return show;
    }

    public object? CurrentPage => PageHost.Content is ScrollViewer { Content: ContentControl { Content: var inner } } ? inner : PageHost.Content;

    private void SetPage(FrameworkElement page)
    {
        // The Slides and Presenter views fill the window; every other page scrolls with the usual Hawkline margins.
        FrameworkElement host = page is EditorView or PresenterView
            ? page
            : new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(40, 32, 40, 36),
                Focusable = false,
                Content = new ContentControl { MaxWidth = 1240, Content = page, Focusable = false },
            };
        PageHost.Content = host;
        if (SelfTest.IsRunning || Screenshots.IsRunning) return;

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        host.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        PageShift.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
            new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
    }

    /// <summary>The sidebar list: the open presentation first, then recent files.</summary>
    private void BuildDeckList()
    {
        DeckList.Children.Clear();
        DeckList.Children.Add(DeckRow(Doc.DisplayName + (Doc.IsDirty ? " •" : ""), $"{Doc.Pres.Slides.Count}", Doc.Pres.Theme, true,
            $"{Doc.Pres.Slides.Count} slides · {Doc.Pres.Theme.Name} theme · {(Doc.FilePath ?? "not saved yet")}", () => GoTo("slides")));
        foreach (var r in App.Settings.RecentFiles.Where(r => Doc.FilePath == null || !string.Equals(r.Path, Doc.FilePath, StringComparison.OrdinalIgnoreCase)).Take(6))
        {
            var path = r.Path;
            DeckList.Children.Add(DeckRow(Path.GetFileNameWithoutExtension(path), Path.GetExtension(path).TrimStart('.').ToUpperInvariant() is "PPTX" ? "pptx" : "", null, false, path, () => OpenFile(path)));
        }
    }

    private Button DeckRow(string name, string right, DeckTheme? theme, bool current, string tooltip, Action click)
    {
        var row = new DockPanel();
        var count = new TextBlock { Text = right, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        count.SetResourceReference(TextBlock.ForegroundProperty, "Brush.SidebarMuted");
        DockPanel.SetDock(count, Dock.Right);
        row.Children.Add(count);
        FrameworkElement swatch = theme != null
            ? new Border
            {
                Width = 18, Height = 12, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center,
                Background = SlideRenderer.B(theme.Background), BorderThickness = new Thickness(0, 0, 0, 3), BorderBrush = SlideRenderer.B(theme.Accent),
            }
            : Ui.Icon(Ic.Slides, 14, "Brush.SidebarMuted").Also(i => { i.Width = 18; i.Margin = new Thickness(0, 0, 12, 0); });
        row.Children.Add(swatch);
        row.Children.Add(new TextBlock { Text = name, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = current ? FontWeights.SemiBold : FontWeights.Normal });
        var b = new Button
        {
            Style = (Style)FindResource("SidebarButton"), Content = row, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(14, 8, 14, 8), ToolTip = tooltip,
        };
        if (current && _currentKey is "slides" or "sorter" or "presenter" or "design" or "transitions" or "media" or "outline" or "animations" or "rehearse" or "share") b.SetResourceReference(BackgroundProperty, "Brush.SidebarSelected");
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        b.Click += (_, _) => click();
        return b;
    }

    // ----- Sidebar buttons -----

    private void NewSlide_Click(object sender, RoutedEventArgs e) => AddSlide();
    private void NewDeck_Click(object sender, RoutedEventArgs e) => NewPresentation();
    private void Search_Click(object sender, MouseButtonEventArgs e) => FindSlide();
    private void FileCard_Click(object sender, MouseButtonEventArgs e) => Save();
    private void Settings_Click(object sender, RoutedEventArgs e) => GoTo("settings");
    private void Theme_Click(object sender, RoutedEventArgs e) => App.SetThemePreference(App.IsDark ? AppTheme.Light : AppTheme.Dark);

    public void AddSlide()
    {
        if (CurrentPage is EditorView ed && ed.Doc == Doc) { ed.ShowSlide(SlideOps.NewSlide(Doc, ed.Current)); return; }
        var s = SlideOps.NewSlide(Doc, CurrentSlide);
        OpenSlide(s, "slides");
    }

    /// <summary>Finds the next slide containing some text (titles, text boxes, tables and notes).</summary>
    public void FindSlide()
    {
        var text = HawkDialog.Input("Find a slide", "Searches titles, text, tables and speaker notes.", "", "Find", glyph: Ic.Search);
        if (string.IsNullOrWhiteSpace(text)) return;
        var slides = Doc.Pres.Slides;
        int start = CurrentSlide is Slide cur ? slides.IndexOf(cur) : -1;
        for (int k = 1; k <= slides.Count; k++)
        {
            var s = slides[(start + k + slides.Count) % slides.Count];
            if (SlideText(s).Contains(text.Trim(), StringComparison.CurrentCultureIgnoreCase))
            {
                OpenSlide(s, _currentKey is "sorter" or "presenter" ? _currentKey : "slides");
                Toaster.Show($"Found on slide {s.Number}.");
                return;
            }
        }
        Toaster.Show($"No slide contains \"{text.Trim()}\".");
    }

    public static string SlideText(Slide s)
    {
        var parts = new List<string> { s.Notes ?? "" };
        foreach (var e in s.Elements)
        {
            if (e is TextFrame t) parts.Add(t.PlainText);
            else if (e is TableElement tb) parts.AddRange(tb.Cells.SelectMany(r => r));
            else if (e is ChartElement c) parts.AddRange(c.Categories);
        }
        return string.Join("\n", parts);
    }

    private void OnFileDrop(object sender, DragEventArgs e)
    {
        if (e.Handled || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var files = (string[])e.Data.GetData(DataFormats.FileDrop);
        var deck = files.FirstOrDefault(PresentationFile.IsSupported);
        if (deck != null) { e.Handled = true; OpenFile(deck); }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        bool inText = Keyboard.FocusedElement is TextBoxBase || Keyboard.FocusedElement is PasswordBox;
        var mods = Keyboard.Modifiers;
        if (mods == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.M: AddSlide(); e.Handled = true; break;
                case Key.N: NewPresentation(); e.Handled = true; break;
                case Key.O: OpenWithDialog(); e.Handled = true; break;
                case Key.S: Save(); e.Handled = true; break;
                case Key.P: Print(); e.Handled = true; break;
                case Key.F: FindSlide(); e.Handled = true; break;
                case Key.OemComma: GoTo("settings"); e.Handled = true; break;
                case Key.Z when !inText: Undo(); e.Handled = true; break;
                case Key.Y when !inText: Redo(); e.Handled = true; break;
            }
        }
        else if (mods == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            switch (e.Key)
            {
                case Key.S: SaveAs(); e.Handled = true; break;
                case Key.E: Export(); e.Handled = true; break;
                case Key.Z when !inText: Redo(); e.Handled = true; break;
            }
        }
        else if (e.Key == Key.F12 && mods == ModifierKeys.None) { SaveAs(); e.Handled = true; }
        else if (e.Key == Key.F5 && mods == ModifierKeys.None) { Present(Doc); e.Handled = true; }
        else if (e.Key == Key.F5 && mods == ModifierKeys.Shift) { Present(Doc, CurrentSlide); e.Handled = true; }
        base.OnPreviewKeyDown(e);
    }

    /// <summary>Copy, cut and paste reach the page after text boxes have had their turn.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Keyboard.Modifiers != ModifierKeys.Control || Keyboard.FocusedElement is TextBoxBase) return;
        switch (CurrentPage)
        {
            case EditorView ed:
                if (ed.Canvas.IsEditingText) return;
                if (e.Key == Key.C) { ed.Copy(); e.Handled = true; }
                else if (e.Key == Key.X) { ed.Cut(); e.Handled = true; }
                else if (e.Key == Key.V) { ed.Paste(); e.Handled = true; }
                break;
            case IClipboardPage page:
                if (e.Key == Key.C) { page.Copy(); e.Handled = true; }
                else if (e.Key == Key.X) { page.Cut(); e.Handled = true; }
                else if (e.Key == Key.V) { page.Paste(); e.Handled = true; }
                break;
        }
    }

    public void Undo()
    {
        if (CurrentPage is EditorView ed) ed.Undo();
        else if (!Doc.Undo()) return;
        if (CurrentPage is not (EditorView or SorterView or DesignView or TransitionsView or OutlineView or AnimationsView or RehearseView or ShareView)) GoTo(_currentKey ?? "home", force: true);
    }

    public void Redo()
    {
        if (CurrentPage is EditorView ed) ed.Redo();
        else if (!Doc.Redo()) return;
        if (CurrentPage is not (EditorView or SorterView or DesignView or TransitionsView or OutlineView or AnimationsView or RehearseView or ShareView)) GoTo(_currentKey ?? "home", force: true);
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        UpdateThemeButton();
        SystemTheme.ApplyTitleBar(this, App.IsDark);
    }

    private void UpdateThemeButton()
    {
        ThemeGlyph.Text = App.IsDark ? Ic.Sun : Ic.Moon;
        ThemeLabel.Text = App.IsDark ? "Light mode" : "Dark mode";
        ThemeButton.ToolTip = App.IsDark ? "Switch to light mode" : "Switch to dark mode";
    }

    // ----- Toast -----

    public void ShowToast(string message)
    {
        ToastText.Text = message;
        Toast.Visibility = Visibility.Visible;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Toast.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
        ToastShift.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void HideToast()
    {
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220));
        fade.Completed += (_, _) => { if (Toast.Opacity == 0) Toast.Visibility = Visibility.Collapsed; };
        Toast.BeginAnimation(OpacityProperty, fade);
    }

    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        Activate();
    }

    // ----- Window placement -----

    private void RestorePlacement()
    {
        var s = App.Settings;
        if (s.WindowWidth is double w && s.WindowHeight is double h && s.WindowLeft is double l && s.WindowTop is double t)
        {
            if (l + 100 < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth && t >= SystemParameters.VirtualScreenTop - 10 &&
                l + w > SystemParameters.VirtualScreenLeft + 100 && t < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = l; Top = t; Width = Math.Max(w, MinWidth); Height = Math.Max(h, MinHeight);
            }
        }
        if (s.WindowMaximized) WindowState = WindowState.Maximized;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!SelfTest.IsRunning && !Screenshots.IsRunning)
        {
            CommitPendingEdits();
            if (!ConfirmDiscard()) { e.Cancel = true; return; }
        }
        _recoverTimer.Stop();
        DeleteRecovery();
        var s = App.Settings;
        var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        s.WindowLeft = r.Left; s.WindowTop = r.Top; s.WindowWidth = r.Width; s.WindowHeight = r.Height;
        s.WindowMaximized = WindowState == WindowState.Maximized;
        s.Save();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        App.ThemeChanged -= OnThemeChanged;
        base.OnClosed(e);
        Application.Current.Shutdown();
    }
}
