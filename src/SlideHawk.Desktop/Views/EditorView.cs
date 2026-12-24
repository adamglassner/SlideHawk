using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>
/// The Slides page (PowerPoint's Normal view): a ribbon with tabs, slide thumbnails on the left, the slide being
/// edited in the middle with its speaker notes under it, and the format pane on the right.
/// </summary>
public sealed partial class EditorView : UserControl
{
    public DocumentSession Doc { get; }
    public SlideCanvas Canvas { get; }
    public SlideThumbnails Thumbnails { get; }
    public Slide Current => Canvas.Slide;
    public int ThumbCount => Thumbnails.Count;
    public bool NotesVisible => _notesPane.Visibility == Visibility.Visible;
    public bool FormatPaneVisible => _formatPane.Visibility == Visibility.Visible;
    public double Zoom { get; private set; } = 1;
    public bool ZoomToFit { get; private set; } = true;

    private readonly FormatPane _formatPane;
    private readonly Grid _workGrid = new();
    private readonly Border _notesPane;
    private readonly TextBox _notes = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0), FontSize = 14 };
    private readonly DispatcherTimer _notesTimer = new() { Interval = TimeSpan.FromMilliseconds(700) };
    private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    private readonly ScaleTransform _scale = new(1, 1);
    private readonly TextBlock _status = Ui.Text("", muted: true, size: 12.5);
    private readonly TextBlock _hint = Ui.Text("", size: 12.5, brushKey: "Brush.Accent");
    private readonly TextBlock _zoomLabel = Ui.Text("Fit", size: 12.5).Also(t => { t.Width = 44; t.TextAlignment = TextAlignment.Center; });
    private readonly TextBlock _title = new() { Style = Ui.S("PageTitle"), FontSize = 22, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _subtitle = Ui.Text("", muted: true, size: 12.5);
    private readonly Button _undo, _redo;
    private readonly ColumnDefinition _formatColumn = new() { Width = new GridLength(268) };
    private string? _notesSlideId;

    public EditorView(DocumentSession doc, Slide? slide = null)
    {
        Doc = doc;
        Focusable = true;
        FocusVisualStyle = null;
        var start = slide != null && doc.Pres.Slides.Contains(slide) ? slide : doc.Pres.Slides[0];
        Canvas = new SlideCanvas(doc, start);
        Thumbnails = new SlideThumbnails(doc);
        _formatPane = new FormatPane(this);

        var root = new Grid { Margin = new Thickness(22, 16, 22, 10) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _undo = SmallButton(Ic.Undo, "Undo (Ctrl+Z)", () => Undo());
        _redo = SmallButton(Ic.Redo, "Redo (Ctrl+Y)", () => Redo());
        root.Children.Add(Header());
        root.Children.Add(RibbonCard().At(0, 1));

        var main = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(206) });
        main.ColumnDefinitions.Add(new ColumnDefinition());
        main.ColumnDefinitions.Add(_formatColumn);
        main.Children.Add(Thumbnails);

        var work = new Grid();
        work.RowDefinitions.Add(new RowDefinition());
        work.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var workspace = new Border { CornerRadius = new CornerRadius(14), Margin = new Thickness(6, 0, 6, 0), ClipToBounds = true };
        workspace.SetResourceReference(Border.BackgroundProperty, "Brush.Workspace");
        var shadow = new Border { Child = Canvas, Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Direction = 270, Opacity = 0.22 }, LayoutTransform = _scale };
        var stageHost = new Grid { Margin = new Thickness(28, 24, 28, 24), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        stageHost.Children.Add(shadow);
        _scroll.Content = stageHost;
        _scroll.SizeChanged += (_, _) => { if (ZoomToFit) ApplyZoom(); };
        _workGrid.Children.Add(_scroll);
        workspace.Child = _workGrid;
        workspace.AllowDrop = true;
        workspace.Drop += OnDropFiles;
        workspace.PreviewMouseWheel += (_, e) =>
        {
            if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
            SetZoom(Zoom * (e.Delta > 0 ? 1.1 : 1 / 1.1));
            e.Handled = true;
        };
        work.Children.Add(workspace);

        _notesPane = new Border { Style = Ui.S("Card"), Padding = new Thickness(16, 10, 16, 10), Margin = new Thickness(6, 10, 6, 0), Height = 118 };
        var notes = new DockPanel();
        notes.Children.Add(new TextBlock { Text = "SPEAKER NOTES", Style = Ui.S("SectionLabel"), Margin = new Thickness(0, 0, 0, 4) }.Also(t => DockPanel.SetDock(t, Dock.Top)));
        notes.Children.Add(_notes);
        _notesPane.Child = notes;
        work.Children.Add(_notesPane.At(0, 1));
        main.Children.Add(work.At(1));
        main.Children.Add(_formatPane.At(2));
        root.Children.Add(main.At(0, 2));
        root.Children.Add(StatusBar().At(0, 3));
        Content = root;

        // Wiring
        Thumbnails.CurrentChanged += s => ShowSlide(s, fromThumbnails: true);
        Thumbnails.MenuOpening += FillSlideMenu;
        Canvas.SelectionChanged += OnSelectionChanged;
        Canvas.TextEditingChanged += OnSelectionChanged;
        Canvas.EditRequested += OnEditRequested;
        Canvas.MenuOpening += FillCanvasMenu;
        Canvas.DrawToolDone += () => _hint.Text = "";
        Canvas.ShowGrid = App.Settings.ShowGridlines;
        Canvas.SnapToGrid = App.Settings.SnapToGrid;
        Canvas.SmartGuides = App.Settings.SmartGuides;
        _notes.TextChanged += (_, _) => { if (_notes.IsKeyboardFocusWithin) { _notesTimer.Stop(); _notesTimer.Start(); } };
        _notes.LostKeyboardFocus += (_, _) => SaveNotes();
        _notesTimer.Tick += (_, _) => SaveNotes();
        _notesPane.Visibility = App.Settings.ShowNotes ? Visibility.Visible : Visibility.Collapsed;

        SizeChanged += (_, e) =>
        {
            bool show = e.NewSize.Width >= 960 && App.Settings.ShowFormatPane;
            _formatPane.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _formatColumn.Width = new GridLength(show ? 268 : 0);
        };
        Loaded += (_, _) =>
        {
            Doc.Changed += OnDocChanged;
            Doc.Reloaded += OnDocReloaded;
            Doc.StatusChanged += UpdateHeader;
            Canvas.Focus();
        };
        Unloaded += (_, _) =>
        {
            SaveNotes();
            Canvas.EndEdit();
            Doc.Changed -= OnDocChanged;
            Doc.Reloaded -= OnDocReloaded;
            Doc.StatusChanged -= UpdateHeader;
            _notesTimer.Stop();
        };

        SetTab("Home");
        Thumbnails.Rebuild();
        ShowSlide(start);
        UpdateHeader();
    }

    // ----- Header -----

    private FrameworkElement Header()
    {
        var dock = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(_undo);
        actions.Children.Add(_redo.Also(b => b.Margin = new Thickness(2, 0, 10, 0)));
        actions.Children.Add(Ui.SoonButton("Comments", Ic.Comment, null, "GhostButton", "Comments (coming in 0.4)").Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
        actions.Children.Add(LabeledButton("Save", Ic.Save, "GhostButton", "Save (Ctrl+S)", () => MainWindow.Instance?.Save()).Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
        actions.Children.Add(LabeledButton("From beginning", Ic.Play, "GhostButton", "Play from the first slide (F5)", () => MainWindow.Instance?.Present(Doc)).Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
        actions.Children.Add(LabeledButton("Present", Ic.PlayCircle, "PrimaryButton", "Play from this slide (Shift+F5)", () => MainWindow.Instance?.Present(Doc, Current)));
        DockPanel.SetDock(actions, Dock.Right);
        dock.Children.Add(actions);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        titles.Children.Add(_title);
        titles.Children.Add(_subtitle.Also(t => t.Margin = new Thickness(0, 3, 0, 0)));
        dock.Children.Add(titles);
        return dock;
    }

    private void UpdateHeader()
    {
        _title.Text = Doc.DisplayName + (Doc.IsDirty ? "  •" : "");
        _title.ToolTip = Doc.FilePath ?? "Not saved yet";
        _subtitle.Text = $"{Doc.Pres.Theme.Name} theme  ·  {Doc.Pres.Slides.Count} slide{(Doc.Pres.Slides.Count == 1 ? "" : "s")}  ·  {Doc.Pres.SizeName}  ·  {(Doc.FilePath == null ? "Not saved yet" : Doc.IsDirty ? "Unsaved changes" : "Saved")}";
        _undo.IsEnabled = Doc.CanUndo;
        _redo.IsEnabled = Doc.CanRedo;
    }

    public static Button LabeledButton(string label, string glyph, string style, string tooltip, Action click)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Ui.Icon(glyph, 15).Also(i => i.Margin = new Thickness(0, 0, 7, 0)));
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        var b = new Button { Style = Ui.S(style), Content = row, ToolTip = tooltip };
        System.Windows.Automation.AutomationProperties.SetName(b, label);
        b.Click += (_, _) => click();
        return b;
    }

    public static Button SmallButton(string glyph, string tooltip, Action click)
    {
        var b = new Button { Style = Ui.S("BaseButton"), Padding = new Thickness(7), MinWidth = 32, MinHeight = 32, ToolTip = tooltip, Content = Ui.Icon(glyph, 15) };
        b.SetResourceReference(Control.ForegroundProperty, "Brush.Text");
        System.Windows.Automation.AutomationProperties.SetName(b, tooltip);
        b.Click += (_, _) => click();
        return b;
    }

    // ----- Showing slides -----

    public void ShowSlide(Slide slide, bool fromThumbnails = false)
    {
        if (!Doc.Pres.Slides.Contains(slide)) slide = Doc.Pres.Slides[0];
        StopPreview();
        SaveNotes();
        Canvas.EndEdit();
        if (Canvas.Slide != slide || Canvas.Selection.Count > 0) Canvas.ClearSelection();
        Canvas.Rebuild(slide);
        if (!fromThumbnails) Thumbnails.SetCurrent(slide, raise: false);
        _notesSlideId = slide.Id;
        _notes.Text = slide.Notes;
        UpdateStatus();
        _formatPane.Show();
        MainWindow.Instance?.SetCurrentSlide(slide);
        if (ZoomToFit) ApplyZoom();
    }

    public void Next() { if (Current.Next is Slide n) ShowSlide(n); }
    public void Previous() { if (Current.Previous is Slide p) ShowSlide(p); }

    /// <summary>Self-test and Slide Sorter helper.</summary>
    public void Select(Slide slide) => ShowSlide(slide);

    private void UpdateStatus()
    {
        var s = Current;
        string section = Doc.Pres.HasSections ? $"   ·   {s.Section}" : "";
        _status.Text = $"Slide {s.Number} of {Doc.Pres.Slides.Count}{section}   ·   {s.LayoutName}{(s.Hidden ? "   ·   Hidden" : "")}";
    }

    /// <summary>Saves typed notes and text being edited into the presentation (before saving, exporting or leaving).</summary>
    public void CommitEdits()
    {
        SaveNotes();
        Canvas.EndEdit();
    }

    private void SaveNotes()
    {
        _notesTimer.Stop();
        if (_notesSlideId == null) return;
        var slide = Doc.Pres.Slides.FirstOrDefault(x => x.Id == _notesSlideId);
        if (slide == null || slide.Notes == _notes.Text) return;
        slide.Notes = _notes.Text;
        Doc.Commit(slide.Id);
    }

    // ----- Document events -----

    private void OnDocChanged(string? slideId)
    {
        UpdateHeader();
        if (slideId == null) Thumbnails.Rebuild();
        else if (Doc.Pres.Slides.FirstOrDefault(s => s.Id == slideId) is Slide changed) Thumbnails.RefreshSlide(changed);
        if (!Doc.Pres.Slides.Contains(Canvas.Slide))
        {
            var next = Doc.Pres.Slides.FirstOrDefault(s => s.Id == Thumbnails.CurrentId) ?? Doc.Pres.Slides[0];
            ShowSlide(next);
            return;
        }
        if (!Canvas.IsEditingText && (slideId == null || slideId == Canvas.Slide.Id)) Canvas.Rebuild();
        UpdateStatus();
        if (!_formatPane.IsKeyboardFocusWithin) _formatPane.Show();
        if (ZoomToFit) ApplyZoom();
    }

    private void OnDocReloaded()
    {
        var id = Canvas.Slide.Id;
        var index = Math.Max(0, Canvas.Slide.Index);
        var slide = Doc.Pres.Slides.FirstOrDefault(s => s.Id == id) ?? Doc.Pres.Slides[Math.Min(index, Doc.Pres.Slides.Count - 1)];
        _notesSlideId = null;
        Thumbnails.Rebuild();
        ShowSlide(slide);
        UpdateHeader();
    }

    private void OnSelectionChanged()
    {
        PaintIfArmed();
        _formatPane.Show();
        if (CurrentTab == "Animations" && !Canvas.IsEditingText) SetTab("Animations");
        UpdateRibbonState();
    }

    public void Undo()
    {
        SaveNotes();
        Canvas.EndEdit();
        Doc.Undo();
    }

    public void Redo()
    {
        Canvas.EndEdit();
        Doc.Redo();
    }

    // ----- Zoom -----

    public void SetZoom(double z)
    {
        ZoomToFit = false;
        Zoom = Math.Clamp(z, 0.1, 4);
        ApplyZoom();
    }

    public void FitZoom()
    {
        ZoomToFit = true;
        ApplyZoom();
    }

    private void ApplyZoom()
    {
        if (ZoomToFit)
        {
            // The scroll viewer's own size, not its viewport: the viewport lags behind while it re-lays out and
            // still counts scroll bars that go away once the slide fits.
            double w = _scroll.ActualWidth;
            double h = _scroll.ActualHeight;
            if (w <= 0 || h <= 0) return;
            Zoom = Math.Max(0.1, Math.Min((w - 60) / Doc.Pres.Width, (h - 52) / Doc.Pres.Height));
        }
        _scale.ScaleX = _scale.ScaleY = Zoom;
        _zoomLabel.Text = ZoomToFit ? "Fit" : $"{Zoom * 100:0}%";
        if (Math.Abs(Canvas.ScreenScale - Zoom) > 0.001)
        {
            Canvas.ScreenScale = Zoom;
            Canvas.DrawAdorners();
            Canvas.ShowGrid = Canvas.ShowGrid;
        }
    }

    // ----- Status bar -----

    private FrameworkElement StatusBar()
    {
        var dock = new DockPanel { Margin = new Thickness(4, 8, 0, 0) };
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(LabeledButton("Notes", Ic.Note, "BaseButton", "Show or hide speaker notes", ToggleNotes).Also(b => { b.Padding = new Thickness(8, 4, 8, 4); b.MinHeight = 28; b.SetResourceReference(Control.ForegroundProperty, "Brush.Text"); }));
        right.Children.Add(Ui.Separator());
        right.Children.Add(SmallButton(Ic.Slide, "Normal", () => { }));
        right.Children.Add(SmallButton(Ic.Sorter, "Slide Sorter", () => MainWindow.Instance?.OpenSlide(Current, "sorter")));
        right.Children.Add(SmallButton(Ic.Presenter, "Presenter view", () => MainWindow.Instance?.OpenSlide(Current, "presenter")));
        right.Children.Add(SmallButton(Ic.Play, "Slide show from here", () => MainWindow.Instance?.Present(Doc, Current)));
        right.Children.Add(Ui.Separator());
        right.Children.Add(SmallButton(Ic.ZoomOut, "Zoom out (Ctrl+wheel)", () => SetZoom(Zoom / 1.15)));
        right.Children.Add(_zoomLabel);
        right.Children.Add(SmallButton(Ic.ZoomIn, "Zoom in (Ctrl+wheel)", () => SetZoom(Zoom * 1.15)));
        right.Children.Add(SmallButton(Ic.ZoomFit, "Fit slide to window", FitZoom));
        DockPanel.SetDock(right, Dock.Right);
        dock.Children.Add(right);
        DockPanel.SetDock(_hint, Dock.Right);
        _hint.Margin = new Thickness(0, 0, 14, 0);
        dock.Children.Add(_hint);
        dock.Children.Add(_status);
        return dock;
    }

    public void ToggleNotes()
    {
        _notesPane.Visibility = NotesVisible ? Visibility.Collapsed : Visibility.Visible;
        App.Settings.ShowNotes = NotesVisible;
        App.Settings.Save();
    }

    public void ToggleFormatPane()
    {
        App.Settings.ShowFormatPane = !App.Settings.ShowFormatPane;
        App.Settings.Save();
        bool show = ActualWidth >= 960 && App.Settings.ShowFormatPane;
        _formatPane.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        _formatColumn.Width = new GridLength(show ? 268 : 0);
    }

    // ----- Keyboard -----

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled || Keyboard.FocusedElement is TextBox or System.Windows.Controls.Primitives.TextBoxBase) return;
        if (Keyboard.Modifiers == ModifierKeys.None)
        {
            switch (e.Key)
            {
                case Key.PageDown: Next(); e.Handled = true; break;
                case Key.PageUp: Previous(); e.Handled = true; break;
                case Key.Down or Key.Right when Canvas.Selection.Count == 0 && Canvas.IsKeyboardFocusWithin: Next(); e.Handled = true; break;
                case Key.Up or Key.Left when Canvas.Selection.Count == 0 && Canvas.IsKeyboardFocusWithin: Previous(); e.Handled = true; break;
            }
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.B: Canvas.Toggle("bold"); e.Handled = true; break;
                case Key.K: EditLink(); e.Handled = true; break;
                case Key.I: Canvas.Toggle("italic"); e.Handled = true; break;
                case Key.U: Canvas.Toggle("underline"); e.Handled = true; break;
                case Key.E: Canvas.SetAlign(TextAlign.Center); e.Handled = true; break;
                case Key.L: Canvas.SetAlign(TextAlign.Left); e.Handled = true; break;
                case Key.R: Canvas.SetAlign(TextAlign.Right); e.Handled = true; break;
                case Key.J: Canvas.SetAlign(TextAlign.Justify); e.Handled = true; break;
                case Key.OemCloseBrackets: Canvas.StepFontSize(1); e.Handled = true; break;
                case Key.OemOpenBrackets: Canvas.StepFontSize(-1); e.Handled = true; break;
            }
        }
    }

    // ----- Clipboard -----

    public void Copy()
    {
        if (Thumbnails.IsKeyboardFocusWithin || Canvas.Selection.Count == 0) SlideClipboard.CopySlides(Thumbnails.SelectedSlides.Count > 0 ? Thumbnails.SelectedSlides : new List<Slide> { Current }, Doc.Pres);
        else SlideClipboard.CopyElements(Canvas.Selection, Doc.Pres);
        Toaster.Show(Thumbnails.IsKeyboardFocusWithin || Canvas.Selection.Count == 0 ? "Slide copied." : "Copied.");
    }

    public void Cut()
    {
        if (Thumbnails.IsKeyboardFocusWithin)
        {
            var slides = Thumbnails.SelectedSlides;
            SlideClipboard.CopySlides(slides, Doc.Pres);
            ShowSlide(SlideOps.Delete(Doc, slides));
            return;
        }
        if (Canvas.Selection.Count == 0) return;
        SlideClipboard.CopyElements(Canvas.Selection, Doc.Pres);
        Canvas.DeleteSelection();
    }

    public void Paste()
    {
        bool slidesFirst = Thumbnails.IsKeyboardFocusWithin || !SlideClipboard.HasElements;
        if (slidesFirst && SlideClipboard.HasSlides)
        {
            var slides = SlideClipboard.PasteSlides(Doc.Pres);
            if (slides.Count == 0) return;
            int at = Current.Index + 1;
            Doc.Pres.Slides.InsertRange(at, slides);
            Doc.Commit();
            ShowSlide(slides[0]);
            return;
        }
        var items = SlideClipboard.PasteElements(Doc.Pres);
        if (items.Count == 0) { Toaster.Show("There's nothing to paste."); return; }
        // Pasting onto the same spot again offsets the copies so they don't hide each other.
        foreach (var e in items)
        {
            e.Role = "";
            while (Current.Elements.Any(x => Math.Abs(x.X - e.X) < 1 && Math.Abs(x.Y - e.Y) < 1)) { e.X += 24; e.Y += 24; }
        }
        Canvas.AddMany(items);
    }

    // ----- Inserting -----

    /// <summary>An empty content placeholder on the slide that a new table, chart or picture can take the place of.</summary>
    private SlideElement? FreePlaceholder(params string[] roles)
        => Current.Elements.FirstOrDefault(e => roles.Contains(e.Role) && (e is TextFrame { HasText: false } || e is ChartElement && e.Role == "chart" && roles.Contains("chart") || e is PictureElement { MediaId: null, Illustration: PictureKind.None }));

    private void PlaceInto(SlideElement e, SlideElement? placeholder, double w, double h)
    {
        if (placeholder != null)
        {
            e.X = placeholder.X; e.Y = placeholder.Y; e.W = placeholder.W; e.H = placeholder.H;
            e.Role = placeholder is ChartElement || placeholder is PictureElement ? placeholder.Role : "";
            Current.Elements.Remove(placeholder);
            Canvas.Rebuild();
        }
        else
        {
            e.W = Math.Min(w, Doc.Pres.Width - 120);
            e.H = Math.Min(h, Doc.Pres.Height - 120);
            e.X = Math.Round((Doc.Pres.Width - e.W) / 2, 1);
            e.Y = Math.Round((Doc.Pres.Height - e.H) / 2 + 30, 1);
        }
    }

    public void InsertPicture()
    {
        if (Canvas.Single is PictureElement { MediaId: null, Illustration: PictureKind.None } empty) { ChangePicture(empty); return; }
        var files = FileDialogs.OpenMany("Insert pictures", Pictures.Filter);
        if (files.Length == 0) return;
        InsertPictureFiles(files);
    }

    public void InsertPictureFiles(IEnumerable<string> files)
    {
        var list = new List<SlideElement>();
        int n = 0;
        foreach (var f in files)
        {
            try
            {
                if (n == 0 && FreePlaceholder("picture") is PictureElement holder)
                {
                    Pictures.FillPlaceholder(holder, Doc.Pres, f);
                    Doc.Commit(Current.Id);
                    Canvas.Select(holder);
                    n++;
                    continue;
                }
                var pic = Pictures.FromFile(Doc.Pres, f);
                pic.X += n * 30; pic.Y += n * 30;
                list.Add(pic);
                n++;
            }
            catch (Exception ex) { HawkDialog.Error("Couldn't add that picture", $"{Path.GetFileName(f)}: {ex.Message}"); }
        }
        if (list.Count > 0) Canvas.AddMany(list);
    }

    public void ChangePicture(PictureElement pic)
    {
        var path = FileDialogs.Open(pic.MediaId == null ? "Add a picture" : "Change picture", Pictures.Filter);
        if (path == null) return;
        try
        {
            Pictures.FillPlaceholder(pic, Doc.Pres, path);
            Canvas.Refresh(pic);
            Doc.Commit(Current.Id);
        }
        catch (Exception ex) { HawkDialog.Error("Couldn't add that picture", ex.Message); }
    }

    public void InsertMedia(string mediaId)
    {
        if (FreePlaceholder("picture") is PictureElement holder)
        {
            holder.MediaId = mediaId;
            holder.Illustration = PictureKind.None;
            holder.Fit = PictureFit.Crop;
            Canvas.Refresh(holder);
            Doc.Commit(Current.Id);
            Canvas.Select(holder);
            return;
        }
        Canvas.Add(Pictures.FromMedia(Doc.Pres, mediaId));
    }

    public void ShowShapePicker() => Pickers.PickShape(Canvas, StartDrawing);

    public void InsertTable()
    {
        if (DataDialogs.AskTableSize() is not (int rows, int cols)) return;
        var t = TableElement.Create(rows, cols);
        t.FontSize = rows > 8 ? 16 : 22;
        PlaceInto(t, FreePlaceholder("body", "body2"), Math.Min(1000, cols * 220), Math.Min(Doc.Pres.Height - 260, rows * 58));
        Canvas.Add(t);
    }

    public void InsertChart(ChartKind kind)
    {
        var ch = ChartElement.Sample(kind);
        PlaceInto(ch, FreePlaceholder("chart", "body"), 960, 470);
        Canvas.Add(ch);
        EditChart(ch);
    }

    public void InsertIcon()
    {
        if (Pickers.PickIcon() is not (string name, string glyph)) return;
        var pic = Pictures.FromIcon(Doc.Pres, glyph, name, ColorTokens.Resolve("accent", Doc.Pres.Theme));
        Canvas.Add(pic);
    }

    public void StartDrawing(string tool)
    {
        Canvas.EndEdit();
        Canvas.DrawTool = tool;
        Canvas.Cursor = Cursors.Cross;
        Canvas.Focus();
        _hint.Text = tool == "text" ? "Click or drag on the slide to add a text box" : $"Drag on the slide to draw a {ShapeNames.Name(Enum.TryParse<ShapeKind>(tool, out var k) ? k : ShapeKind.Rectangle).ToLowerInvariant()} (Shift keeps it even)";
    }

    public void EditTable(TableElement t)
    {
        if (!DataDialogs.EditTable(t)) return;
        Canvas.Refresh(t);
        Doc.Commit(Current.Id);
    }

    public void EditChart(ChartElement c)
    {
        if (!DataDialogs.EditChart(c)) return;
        Canvas.Refresh(c);
        Doc.Commit(Current.Id);
    }

    private void OnEditRequested(SlideElement e)
    {
        switch (e)
        {
            case PictureElement pic: ChangePicture(pic); break;
            case TableElement t: EditTable(t); break;
            case ChartElement c: EditChart(c); break;
        }
    }

    private void OnDropFiles(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        var pics = files.Where(Pictures.IsPicture).ToList();
        var media = files.Where(f => IsVideo(f) || IsAudio(f)).ToList();
        if (pics.Count == 0 && media.Count == 0) return;
        if (pics.Count > 0) InsertPictureFiles(pics);
        foreach (var m in media) InsertMediaFile(m);
        e.Handled = true;
    }

    // ----- Right-click menus -----

    private static MenuItem Item(ContextMenu menu, string header, Action act, bool enabled = true, string? gesture = null)
    {
        var mi = new MenuItem { Header = gesture == null ? header : $"{header}    ({gesture})", IsEnabled = enabled };
        mi.Click += (_, _) => act();
        menu.Items.Add(mi);
        return mi;
    }

    private static void Sep(ContextMenu menu) => menu.Items.Add(new Separator { Margin = new Thickness(6, 3, 6, 3) });

    private void FillCanvasMenu(ContextMenu menu, SlideElement? hit)
    {
        if (hit != null)
        {
            Item(menu, "Cut", Cut, gesture: "Ctrl+X");
            Item(menu, "Copy", Copy, gesture: "Ctrl+C");
            Item(menu, "Paste", Paste, gesture: "Ctrl+V");
            Item(menu, "Duplicate", Canvas.Duplicate, gesture: "Ctrl+D");
            Item(menu, "Delete", Canvas.DeleteSelection, !hit.Locked, "Del");
            Sep(menu);
            if (hit is TextFrame t && hit is not ShapeElement { IsLine: true }) Item(menu, "Edit text", () => Canvas.BeginEdit(t, null), !hit.Locked, "F2");
            if (hit is PictureElement p) Item(menu, "Change picture…", () => ChangePicture(p));
            if (hit is TableElement tb) Item(menu, "Edit cells…", () => EditTable(tb));
            if (hit is ChartElement ch) Item(menu, "Edit data…", () => EditChart(ch));
            Item(menu, "Bring to front", () => Canvas.Arrange(2));
            Item(menu, "Send to back", () => Canvas.Arrange(-2));
            Item(menu, hit.Locked ? "Unlock" : "Lock in place", () => Canvas.Change(x => x.Locked = !hit.Locked));
        }
        else
        {
            Item(menu, "Paste", Paste, gesture: "Ctrl+V");
            Sep(menu);
            Item(menu, "New slide", () => ShowSlide(SlideOps.NewSlide(Doc, Current)), gesture: "Ctrl+M");
            Item(menu, "Change layout…", () => Pickers.PickLayout(Canvas, Doc.Pres, l => SlideOps.ChangeLayout(Doc, [Current], l), "Change the layout"));
            Item(menu, "Reset slide", () => SlideOps.Reset(Doc, [Current]));
            Item(menu, Current.Hidden ? "Show slide" : "Hide slide", () => SlideOps.SetHidden(Doc, [Current]));
            Sep(menu);
            Item(menu, "Select all", Canvas.SelectAll, gesture: "Ctrl+A");
            Item(menu, Canvas.ShowGrid ? "Hide gridlines" : "Show gridlines", () => SetGrid(!Canvas.ShowGrid));
        }
    }

    private void FillSlideMenu(ContextMenu menu)
    {
        IReadOnlyList<Slide> slides = Thumbnails.SelectedSlides.Count > 0 ? Thumbnails.SelectedSlides : new List<Slide> { Current };
        string s = slides.Count == 1 ? "slide" : $"{slides.Count} slides";
        Item(menu, "New slide", () => ShowSlide(SlideOps.NewSlide(Doc, Current)), gesture: "Ctrl+M");
        Item(menu, $"Duplicate {s}", () => ShowSlide(SlideOps.Duplicate(Doc, slides)[0]));
        Item(menu, $"Delete {s}", () => ShowSlide(SlideOps.Delete(Doc, slides)), gesture: "Del");
        Item(menu, slides.All(x => x.Hidden) ? $"Show {s}" : $"Hide {s}", () => SlideOps.SetHidden(Doc, slides));
        Sep(menu);
        Item(menu, "Cut", () => { Thumbnails.Focus(); Cut(); });
        Item(menu, "Copy", () => { Thumbnails.Focus(); Copy(); });
        Item(menu, "Paste", () => { Thumbnails.Focus(); Paste(); }, SlideClipboard.HasSlides);
        Sep(menu);
        Item(menu, "Change layout…", () => Pickers.PickLayout(Thumbnails, Doc.Pres, l => SlideOps.ChangeLayout(Doc, slides, l), "Change the layout"));
        Item(menu, "Reset slide", () => SlideOps.Reset(Doc, slides));
        Item(menu, "Add section…", () =>
        {
            var name = HawkDialog.Input("Add section", "Name the section that starts at this slide.", "Untitled section", "Add", glyph: Ic.Section);
            if (!string.IsNullOrWhiteSpace(name)) SlideOps.AddSection(Doc, slides.OrderBy(x => x.Index).First(), name.Trim());
        });
        Item(menu, "Move up", () => SlideOps.Move(Doc, slides, Math.Max(0, slides.Min(x => x.Index) - 1)), slides.Min(x => x.Index) > 0, "Ctrl+Up");
        Item(menu, "Move down", () => SlideOps.Move(Doc, slides, Math.Min(Doc.Pres.Slides.Count, slides.Max(x => x.Index) + 2)), slides.Max(x => x.Index) < Doc.Pres.Slides.Count - 1, "Ctrl+Down");
    }

    public void SetGrid(bool on)
    {
        Canvas.ShowGrid = on;
        App.Settings.ShowGridlines = on;
        App.Settings.Save();
    }
}
