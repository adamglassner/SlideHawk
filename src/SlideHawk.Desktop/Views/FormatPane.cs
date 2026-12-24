using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>
/// The pane on the right of the Slides view. With nothing selected it shows the slide (layout, background, hiding,
/// section). With items selected it shows their size and position, fill and outline, text options, and the picture,
/// table or chart settings. Every change is one undo step.
/// </summary>
public sealed partial class FormatPane : ScrollViewer
{
    private readonly EditorView _editor;
    private SlideCanvas Canvas => _editor.Canvas;
    private DocumentSession Doc => _editor.Doc;
    private DeckTheme Theme => Doc.Pres.Theme;
    private readonly StackPanel _root = new();

    public FormatPane(EditorView editor)
    {
        _editor = editor;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Focusable = false;
        Padding = new Thickness(8, 0, 0, 0);
        Content = _root;
    }

    public void Show()
    {
        _root.Children.Clear();
        if (AnimationMode) { AnimationPane(); return; }
        if (CommentMode) { CommentsPane(); return; }
        var sel = Canvas.Selection;
        if (Canvas.IsEditingText && Canvas.EditingElement is TextFrame editing) { TextCard(editing, true); ArrangeCard([editing]); return; }
        if (sel.Count == 0) { SlideCard(); return; }
        ArrangeCard(sel);
        if (sel.All(e => e is TextFrame or PictureElement)) FillCard(sel);
        if (sel.OfType<TextFrame>().Any(t => t is not ShapeElement { IsLine: true })) TextCard(sel.OfType<TextFrame>().First(t => t is not ShapeElement { IsLine: true }), false);
        if (sel.Count == 1)
        {
            switch (sel[0])
            {
                case PictureElement pic: PictureCard(pic); break;
                case TableElement tb: TableCard(tb); break;
                case ChartElement ch: ChartCard(ch); break;
                case MediaClip m: MediaCard(m); break;
            }
            AnimationCard(sel[0]);
            LinkCard(sel[0]);
            AltTextCard(sel[0]);
        }
    }

    // ----- Building blocks -----

    private StackPanel Card(string glyph, string title)
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.CardHeader(glyph, title));
        _root.Children.Add(Ui.Card(sp, new Thickness(16, 14, 16, 14)).Also(c => c.Margin = new Thickness(0, 0, 0, 12)));
        return sp;
    }

    private static DockPanel Row(string label, UIElement control)
    {
        var d = new DockPanel { Margin = new Thickness(0, 3, 0, 5) };
        d.Children.Add(Ui.Text(label, muted: true, size: 12.5).Also(t => { t.Width = 82; DockPanel.SetDock(t, Dock.Left); }));
        d.Children.Add(control);
        return d;
    }

    /// <summary>A number box that applies when you press Enter or leave it.</summary>
    private static TextBox Number(double value, Action<double> apply, string format = "0.#")
    {
        var box = new TextBox { Text = value.ToString(format, CultureInfo.CurrentCulture), MinWidth = 0, Padding = new Thickness(6, 4, 6, 4) };
        void Apply()
        {
            if (double.TryParse(box.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var v) && Math.Abs(v - value) > 0.0001) apply(v);
        }
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Apply(); e.Handled = true; } };
        box.LostKeyboardFocus += (_, _) => Apply();
        return box;
    }

    private Button ColorButton(string label, string? current, Action<string?> pick, bool allowNone, string noneLabel = "No fill")
    {
        var swatch = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 8, 0) };
        swatch.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        if (current != null) swatch.Background = SlideRenderer.Paint(current, Theme);
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(swatch);
        content.Children.Add(new TextBlock { Text = current == null ? noneLabel : current.StartsWith('#') ? current.ToUpperInvariant() : ColorTokens.Label(TokenBase(current)), VerticalAlignment = VerticalAlignment.Center });
        content.Children.Add(Ui.Icon(Ic.ChevronDown, 10).Also(i => i.Margin = new Thickness(8, 0, 0, 0)));
        var b = new Button { Style = Ui.S("GhostButton"), Content = content, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 5, 8, 5) };
        System.Windows.Automation.AutomationProperties.SetName(b, label);
        b.Click += (_, _) => Pickers.PickColor(b, Theme, pick, allowNone, noneLabel);
        return b;
    }

    private static string TokenBase(string token) { int i = token.IndexOfAny(['+', '-']); return i > 0 ? token[..i] : token; }

    private static Segmented Chips(IEnumerable<string> items, int selected, Action<int> changed)
    {
        var s = HawkDialog.Choices(items, selected);
        s.Changed += () => changed(s.SelectedIndex);
        return s;
    }

    private static Button IconAction(string glyph, string tooltip, Action act)
    {
        var b = new Button { Style = Ui.S("BaseButton"), Padding = new Thickness(7), MinWidth = 32, MinHeight = 32, ToolTip = tooltip, Content = Ui.Icon(glyph, 15) };
        b.SetResourceReference(Control.ForegroundProperty, "Brush.Text");
        System.Windows.Automation.AutomationProperties.SetName(b, tooltip);
        b.Click += (_, _) => act();
        return b;
    }

    private static Button ActionButton(string label, string glyph, Action act)
    {
        var b = new Button { Style = Ui.S("GhostButton"), HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 6, 0, 0) };
        b.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Ui.Icon(glyph, 14).Also(i => i.Margin = new Thickness(0, 0, 7, 0)), new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center } } };
        System.Windows.Automation.AutomationProperties.SetName(b, label);
        b.Click += (_, _) => act();
        return b;
    }

    // ----- Slide -----

    private void SlideCard()
    {
        var slide = Canvas.Slide;
        var sp = Card(Ic.Layout, $"Slide {slide.Number}");
        var layout = new Button { Style = Ui.S("GhostButton"), HorizontalAlignment = HorizontalAlignment.Left, Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { new TextBlock { Text = slide.LayoutName }, Ui.Icon(Ic.ChevronDown, 10).Also(i => i.Margin = new Thickness(8, 0, 0, 0)) } } };
        layout.Click += (_, _) => Pickers.PickLayout(layout, Doc.Pres, l => SlideOps.ChangeLayout(Doc, [slide], l), "Change the layout");
        sp.Children.Add(Row("Layout", layout));
        sp.Children.Add(ActionButton("Reset slide", Ic.History, () => SlideOps.Reset(Doc, [slide])));
        var hidden = new CheckBox { Content = "Hide in the slide show", IsChecked = slide.Hidden, Margin = new Thickness(0, 10, 0, 0) };
        hidden.Click += (_, _) => SlideOps.SetHidden(Doc, [slide], hidden.IsChecked == true);
        sp.Children.Add(hidden);

        var bg = Card(Ic.PaintBucket, "Background");
        var b = slide.Background;
        int kind = b == null ? 0 : b.Kind switch { "Solid" => 1, "Gradient" => 2, "Picture" => 3, _ => 0 };
        bg.Children.Add(Chips(["Theme", "Solid", "Gradient", "Picture"], kind, i => SetBackground(i)));
        if (b != null && b.Kind is "Solid" or "Gradient")
        {
            bg.Children.Add(Row(b.Kind == "Gradient" ? "From" : "Color", ColorButton("Background color", b.Color, c => ChangeBackground(x => x.Color = c ?? "bg"), false)));
            if (b.Kind == "Gradient")
            {
                bg.Children.Add(Row("To", ColorButton("Second color", b.Color2, c => ChangeBackground(x => x.Color2 = c ?? "bg2"), false)));
                bg.Children.Add(Row("Angle", Number(b.Angle, v => ChangeBackground(x => x.Angle = v), "0")));
            }
        }
        if (b?.Kind == "Picture") bg.Children.Add(ActionButton("Change picture…", Ic.ImageEdit, () => SetBackground(3)));
        var decor = new CheckBox { Content = "Hide the theme's decoration", IsChecked = b?.HideDecor == true, Margin = new Thickness(0, 10, 0, 0) };
        decor.Click += (_, _) => ChangeBackground(x => x.HideDecor = decor.IsChecked == true, create: true);
        bg.Children.Add(decor);
        bg.Children.Add(ActionButton("Apply to all slides", Ic.Slides, () =>
        {
            foreach (var s in Doc.Pres.Slides) s.Background = slide.Background?.Clone();
            Doc.Commit();
        }));

        var section = Card(Ic.Section, "Section");
        if (slide.SectionName != null)
        {
            section.Children.Add(Ui.Text($"\"{slide.SectionName}\" starts here", size: 12.5));
            section.Children.Add(ActionButton("Rename section…", Ic.Rename, () =>
            {
                var name = HawkDialog.Input("Rename section", null, slide.SectionName, "Rename", glyph: Ic.Section);
                if (!string.IsNullOrWhiteSpace(name)) SlideOps.RenameSection(Doc, slide.SectionName, name.Trim());
            }));
            section.Children.Add(ActionButton("Remove section", Ic.Dismiss, () => SlideOps.RemoveSection(Doc, slide.SectionName)));
        }
        else
        {
            section.Children.Add(Ui.Wrap(Doc.Pres.HasSections ? $"In \"{slide.Section}\"." : "Sections group slides, like chapters.", muted: true, size: 12.5));
            section.Children.Add(ActionButton("Start a section here…", Ic.Add, () =>
            {
                var name = HawkDialog.Input("Add section", "Name the section that starts at this slide.", "Untitled section", "Add", glyph: Ic.Section);
                if (!string.IsNullOrWhiteSpace(name)) SlideOps.AddSection(Doc, slide, name.Trim());
            }));
        }

        var tr = Card(Ic.Transition, "Transition");
        tr.Children.Add(Ui.Text(slide.Transition == TransitionKind.None ? "None" : $"{slide.Transition}, {slide.TransitionDuration:0.##} s", size: 12.5));
        tr.Children.Add(Ui.Text(slide.AdvanceAfter is double a ? $"Moves on after {a:0.#} s{(slide.AdvanceOnClick ? " or on click" : "")}" : "Moves on when you click", muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 3, 0, 0)));
        tr.Children.Add(ActionButton("Transition options", Ic.Transition, () => MainWindow.Instance?.GoTo("transitions")));
    }

    private void ChangeBackground(Action<SlideBackground> change, bool create = false)
    {
        var slide = Canvas.Slide;
        if (slide.Background == null)
        {
            if (!create) return;
            slide.Background = new SlideBackground { Kind = "Theme" };
        }
        change(slide.Background);
        if (slide.Background.Kind == "Theme" && !slide.Background.HideDecor) slide.Background = null;
        Doc.Commit(slide.Id);
    }

    private void SetBackground(int kind)
    {
        var slide = Canvas.Slide;
        switch (kind)
        {
            case 0:
                slide.Background = slide.Background?.HideDecor == true ? new SlideBackground { Kind = "Theme", HideDecor = true } : null;
                break;
            case 1:
                slide.Background = new SlideBackground { Kind = "Solid", Color = slide.Background?.Color ?? "bg", HideDecor = slide.Background?.HideDecor ?? false };
                break;
            case 2:
                slide.Background = new SlideBackground { Kind = "Gradient", Color = slide.Background?.Color ?? "bg", Color2 = "accent+60", Angle = 45, HideDecor = slide.Background?.HideDecor ?? false };
                break;
            case 3:
                var path = FileDialogs.Open("Choose a background picture", Pictures.Filter);
                if (path == null) { Show(); return; }
                slide.Background = new SlideBackground { Kind = "Picture", MediaId = Doc.Pres.AddMedia(System.IO.File.ReadAllBytes(path), System.IO.Path.GetExtension(path)), HideDecor = true };
                break;
        }
        Doc.Commit(slide.Id);
    }

    // ----- Size and position -----

    private void ArrangeCard(IReadOnlyList<SlideElement> sel)
    {
        var sp = Card(Ic.Resize, sel.Count == 1 ? sel[0].DisplayName : $"{sel.Count} items");
        if (sel.Count == 1)
        {
            var e = sel[0];
            var name = new TextBox { Text = e.Name, Padding = new Thickness(6, 4, 6, 4) };
            name.LostKeyboardFocus += (_, _) => { if (name.Text != e.Name) Canvas.Change(x => x.Name = name.Text.Trim(), x => x == e); };
            sp.Children.Add(Row("Name", name));
            var grid = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            for (int i = 0; i < 4; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
            void Cell(int col, int row, string label, double value, Action<double> apply)
            {
                var st = new StackPanel { Margin = new Thickness(0, 0, col < 3 ? 6 : 0, 6) };
                st.Children.Add(Ui.Text(label, muted: true, size: 11.5));
                st.Children.Add(Number(value, apply).Also(b => b.Margin = new Thickness(0, 3, 0, 0)));
                Grid.SetColumn(st, col);
                Grid.SetRow(st, row);
                grid.Children.Add(st);
            }
            grid.RowDefinitions.Add(new RowDefinition());
            Cell(0, 0, "Left", e.X, v => Canvas.Change(x => x.X = v, x => x == e));
            Cell(1, 0, "Top", e.Y, v => Canvas.Change(x => x.Y = v, x => x == e));
            Cell(2, 0, "Width", e.W, v => Canvas.Change(x => x.W = Math.Max(1, v), x => x == e));
            Cell(3, 0, "Height", e.H, v => Canvas.Change(x => x.H = Math.Max(0, v), x => x == e));
            sp.Children.Add(grid);
            sp.Children.Add(Row("Rotation", Number(e.Rotation, v => Canvas.Change(x => x.Rotation = ((v % 360) + 360) % 360, x => x == e), "0.#")));
        }
        var tools = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        tools.Children.Add(IconAction(Ic.ToFront, "Bring to front", () => Canvas.Arrange(2)));
        tools.Children.Add(IconAction(Ic.Forward, "Bring forward", () => Canvas.Arrange(1)));
        tools.Children.Add(IconAction(Ic.Backward, "Send backward", () => Canvas.Arrange(-1)));
        tools.Children.Add(IconAction(Ic.ToBack, "Send to back", () => Canvas.Arrange(-2)));
        tools.Children.Add(IconAction(Ic.FlipH, "Flip horizontally", () => Canvas.Change(x => x.FlipH = !x.FlipH)));
        tools.Children.Add(IconAction(Ic.FlipV, "Flip vertically", () => Canvas.Change(x => x.FlipV = !x.FlipV)));
        tools.Children.Add(IconAction(Ic.Rotate, "Rotate 90°", () => Canvas.Change(x => x.Rotation = (x.Rotation + 90) % 360)));
        bool locked = sel.All(x => x.Locked);
        tools.Children.Add(IconAction(locked ? Ic.Unlock : Ic.Lock, locked ? "Unlock" : "Lock in place", () => Canvas.Change(x => x.Locked = !locked)));
        sp.Children.Add(tools);
        var align = new WrapPanel();
        string to = sel.Count == 1 ? " to the slide" : "";
        align.Children.Add(IconAction(Ic.ObjLeft, "Align left" + to, () => Canvas.Align("left")));
        align.Children.Add(IconAction(Ic.ObjCenter, "Align center" + to, () => Canvas.Align("center")));
        align.Children.Add(IconAction(Ic.ObjRight, "Align right" + to, () => Canvas.Align("right")));
        align.Children.Add(IconAction(Ic.ObjTop, "Align top" + to, () => Canvas.Align("top")));
        align.Children.Add(IconAction(Ic.ObjMiddle, "Align middle" + to, () => Canvas.Align("middle")));
        align.Children.Add(IconAction(Ic.ObjBottom, "Align bottom" + to, () => Canvas.Align("bottom")));
        if (sel.Count >= 3)
        {
            align.Children.Add(IconAction(Ic.SpaceH, "Distribute horizontally", () => Canvas.Align("hspace")));
            align.Children.Add(IconAction(Ic.SpaceV, "Distribute vertically", () => Canvas.Align("vspace")));
        }
        sp.Children.Add(align);
    }

    // ----- Fill and line -----

    private void FillCard(IReadOnlyList<SlideElement> sel)
    {
        var first = sel[0];
        bool isLine = first is ShapeElement { IsLine: true };
        var sp = Card(Ic.FillColor, isLine ? "Line" : "Fill and outline");
        if (first is ShapeElement shape && !isLine)
        {
            var change = new Button { Style = Ui.S("GhostButton"), HorizontalAlignment = HorizontalAlignment.Left, Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { new TextBlock { Text = shape.KindName }, Ui.Icon(Ic.ChevronDown, 10).Also(i => i.Margin = new Thickness(8, 0, 0, 0)) } } };
            change.Click += (_, _) => Pickers.PickShape(change, k => { if (k != "text" && Enum.TryParse<ShapeKind>(k, out var kind)) Canvas.Change(x => { if (x is ShapeElement s && !s.IsLine) s.Shape = kind; }); });
            sp.Children.Add(Row("Shape", change));
        }
        string? fill = first switch { TextFrame t => t.Fill, _ => null };
        string? line = first switch { TextFrame t => t.Line, PictureElement p => p.Line, _ => null };
        double width = first switch { TextFrame t => t.LineWidth, PictureElement p => p.LineWidth, _ => 0 };
        if (!isLine && first is TextFrame)
            sp.Children.Add(Row("Fill", ColorButton("Fill color", fill, c => Canvas.Change(x => { if (x is TextFrame t) t.Fill = c; }), true)));
        sp.Children.Add(Row(isLine ? "Color" : "Outline", ColorButton("Outline color", line ?? (isLine ? "accent" : null), c => Canvas.Change(x =>
        {
            if (x is TextFrame t) { t.Line = c; if (c != null && t.LineWidth <= 0) t.LineWidth = 2; }
            else if (x is PictureElement p) { p.Line = c; if (c != null && p.LineWidth <= 0) p.LineWidth = 3; }
        }), !isLine, "No outline")));
        var widths = new[] { 1.0, 2, 3, 4, 6, 8, 12 };
        int wi = Array.FindIndex(widths, v => Math.Abs(v - width) < 0.3);
        sp.Children.Add(Row("Weight", Chips(widths.Select(v => $"{v * 0.75:0.##} pt"), wi < 0 ? -1 : wi, i => Canvas.Change(x =>
        {
            if (x is TextFrame t) { t.LineWidth = widths[i]; if (t.Line == null && !(x is ShapeElement { IsLine: true })) t.Line = "text"; }
            else if (x is PictureElement p) { p.LineWidth = widths[i]; p.Line ??= "text"; }
        }))));
        var opacity = new Slider { Minimum = 10, Maximum = 100, Value = Math.Round(first.Opacity * 100), Margin = new Thickness(0, 4, 0, 0), IsSnapToTickEnabled = true, TickFrequency = 5 };
        opacity.PreviewMouseLeftButtonUp += (_, _) => Canvas.Change(x => x.Opacity = opacity.Value / 100);
        opacity.KeyUp += (_, _) => Canvas.Change(x => x.Opacity = opacity.Value / 100);
        sp.Children.Add(Row("Opacity", opacity));
        bool shadow = first switch { TextFrame t => t.Shadow, PictureElement p => p.Shadow, _ => false };
        var sh = new CheckBox { Content = "Shadow", IsChecked = shadow, Margin = new Thickness(0, 6, 0, 0) };
        sh.Click += (_, _) => Canvas.Change(x => { if (x is TextFrame t) t.Shadow = sh.IsChecked == true; else if (x is PictureElement p) p.Shadow = sh.IsChecked == true; });
        sp.Children.Add(sh);
        if (first is ShapeElement { Shape: ShapeKind.RoundRect } rr)
        {
            var round = new Slider { Minimum = 0, Maximum = 50, Value = rr.Adjust * 100, Margin = new Thickness(0, 4, 0, 0) };
            round.PreviewMouseLeftButtonUp += (_, _) => Canvas.Change(x => { if (x is ShapeElement s) s.Adjust = round.Value / 100; });
            sp.Children.Add(Row("Corners", round));
        }
    }

    // ----- Text -----

    private void TextCard(TextFrame t, bool editing)
    {
        var sp = Card(Ic.TextBox, "Text");
        sp.Children.Add(Row("Color", ColorButton("Text color", t.Color, c => { if (c != null) Canvas.SetTextColor(c); }, false)));
        sp.Children.Add(Row("Vertical", Chips(["Top", "Middle", "Bottom"], (int)t.Anchor, i => Canvas.Change(x => { if (x is TextFrame f) f.Anchor = (TextAnchor)i; }, x => x is TextFrame))));
        var spacing = new[] { 1.0, 1.2, 1.5, 2.0 };
        double current = t.Paragraphs.FirstOrDefault()?.LineSpacing ?? 1.2;
        int si = Array.FindIndex(spacing, v => Math.Abs(v - current) < 0.05);
        sp.Children.Add(Row("Lines", Chips(["Tight", "Normal", "Airy", "Double"], si, i => Canvas.Change(x => { if (x is TextFrame f) foreach (var p in f.Paragraphs) p.LineSpacing = spacing[i]; }, x => x is TextFrame))));
        sp.Children.Add(Row("Margin", Number(t.Padding, v => Canvas.Change(x => { if (x is TextFrame f) f.Padding = Math.Clamp(v, 0, 200); }, x => x is TextFrame), "0")));
        var fit = new CheckBox { Content = "Shrink text when it doesn't fit", IsChecked = t.AutoFit, Margin = new Thickness(0, 6, 0, 0) };
        fit.Click += (_, _) => Canvas.Change(x => { if (x is TextFrame f) f.AutoFit = fit.IsChecked == true; }, x => x is TextFrame);
        sp.Children.Add(fit);
        if (!editing && t is not ShapeElement)
            sp.Children.Add(ActionButton("Edit text", Ic.TextEdit, () => Canvas.BeginEdit(t, null)));
    }

    // ----- Picture, table, chart -----

    private void PictureCard(PictureElement pic)
    {
        var sp = Card(Ic.Image, "Picture");
        sp.Children.Add(ActionButton(pic.MediaId == null && pic.Illustration == PictureKind.None ? "Add picture…" : "Change picture…", Ic.ImageEdit, () => _editor.ChangePicture(pic)));
        sp.Children.Add(Row("Fit", Chips(["Crop to fill", "Fit inside", "Stretch"], (int)pic.Fit, i => Canvas.Change(x => ((PictureElement)x).Fit = (PictureFit)i, x => x is PictureElement))).Also(r => r.Margin = new Thickness(0, 10, 0, 4)));
        var round = new Slider { Minimum = 0, Maximum = Math.Max(1, Math.Min(pic.W, pic.H) / 2), Value = pic.CornerRadius, Margin = new Thickness(0, 4, 0, 0) };
        round.PreviewMouseLeftButtonUp += (_, _) => Canvas.Change(x => ((PictureElement)x).CornerRadius = Math.Round(round.Value), x => x is PictureElement);
        sp.Children.Add(Row("Corners", round));
        if (pic.MediaId != null && SlideRenderer.Picture(Doc.Pres, pic.MediaId) is System.Windows.Media.Imaging.BitmapSource bmp)
            sp.Children.Add(ActionButton("Reset size", Ic.Resize, () => Canvas.Change(x =>
            {
                double ratio = bmp.PixelHeight / (double)Math.Max(1, bmp.PixelWidth);
                x.H = Math.Round(x.W * ratio, 1);
            }, x => x == pic)));
    }

    private void TableCard(TableElement tb)
    {
        var sp = Card(Ic.Table, "Table");
        sp.Children.Add(Ui.Text($"{tb.Rows} rows × {tb.Cols} columns", muted: true, size: 12.5));
        sp.Children.Add(ActionButton("Edit cells…", Ic.TableEdit, () => _editor.EditTable(tb)));
        var header = new CheckBox { Content = "Header row", IsChecked = tb.HeaderRow, Margin = new Thickness(0, 10, 0, 4) };
        header.Click += (_, _) => Canvas.Change(x => ((TableElement)x).HeaderRow = header.IsChecked == true, x => x == tb);
        var banded = new CheckBox { Content = "Banded rows", IsChecked = tb.Banded, Margin = new Thickness(0, 0, 0, 4) };
        banded.Click += (_, _) => Canvas.Change(x => ((TableElement)x).Banded = banded.IsChecked == true, x => x == tb);
        var firstCol = new CheckBox { Content = "First column in bold", IsChecked = tb.FirstColumn, Margin = new Thickness(0, 0, 0, 4) };
        firstCol.Click += (_, _) => Canvas.Change(x => ((TableElement)x).FirstColumn = firstCol.IsChecked == true, x => x == tb);
        sp.Children.Add(header);
        sp.Children.Add(banded);
        sp.Children.Add(firstCol);
        sp.Children.Add(Row("Header", ColorButton("Header color", tb.Accent, c => Canvas.Change(x => ((TableElement)x).Accent = c ?? "accent", x => x == tb), false)));
    }

    private void ChartCard(ChartElement ch)
    {
        var sp = Card(Ic.Chart, "Chart");
        var kinds = Enum.GetValues<ChartKind>().ToList();
        sp.Children.Add(Chips(kinds.Select(k => k.ToString()), kinds.IndexOf(ch.Chart), i => Canvas.Change(x => ((ChartElement)x).Chart = kinds[i], x => x == ch)));
        sp.Children.Add(ActionButton("Edit data…", Ic.TableEdit, () => _editor.EditChart(ch)));
        var values = new CheckBox { Content = "Show values", IsChecked = ch.ShowValues, Margin = new Thickness(0, 10, 0, 4) };
        values.Click += (_, _) => Canvas.Change(x => ((ChartElement)x).ShowValues = values.IsChecked == true, x => x == ch);
        var legend = new CheckBox { Content = "Show legend", IsChecked = ch.ShowLegend, Margin = new Thickness(0, 0, 0, 4) };
        legend.Click += (_, _) => Canvas.Change(x => ((ChartElement)x).ShowLegend = legend.IsChecked == true, x => x == ch);
        var grid = new CheckBox { Content = "Show gridlines", IsChecked = ch.ShowGridlines, Margin = new Thickness(0, 0, 0, 4) };
        grid.Click += (_, _) => Canvas.Change(x => ((ChartElement)x).ShowGridlines = grid.IsChecked == true, x => x == ch);
        sp.Children.Add(values);
        sp.Children.Add(legend);
        sp.Children.Add(grid);
    }

    private void AltTextCard(SlideElement e)
    {
        if (e.Role == "deco" && e is ShapeElement) return;
        var sp = Card(Ic.Accessibility, "Alt text");
        sp.Children.Add(Ui.Wrap("Describe this for people who use a screen reader.", muted: true, size: 12));
        var box = new TextBox { Text = e.AltText, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 60, Margin = new Thickness(0, 8, 0, 0), VerticalContentAlignment = VerticalAlignment.Top };
        box.LostKeyboardFocus += (_, _) => { if (box.Text != e.AltText) Canvas.Change(x => x.AltText = box.Text.Trim(), x => x == e); };
        sp.Children.Add(box);
    }
}

/// <summary>Open and save dialogs (self-tests answer them without showing anything).</summary>
public static class FileDialogs
{
    /// <summary>Self-test hook: the path the next dialog "chooses" (null cancels).</summary>
    public static Func<string, string?>? AutoAnswer { get; set; }

    public static string? Open(string title, string filter)
    {
        if (AutoAnswer != null) return AutoAnswer(title);
        var d = new OpenFileDialog { Title = title, Filter = filter };
        return d.ShowDialog() == true ? d.FileName : null;
    }

    public static string[] OpenMany(string title, string filter)
    {
        if (AutoAnswer != null) return AutoAnswer(title) is string one ? [one] : [];
        var d = new OpenFileDialog { Title = title, Filter = filter, Multiselect = true };
        return d.ShowDialog() == true ? d.FileNames : [];
    }

    public static string? Save(string title, string filter, string name, int filterIndex = 1)
    {
        if (AutoAnswer != null) return AutoAnswer(title);
        var d = new SaveFileDialog { Title = title, Filter = filter, FileName = name, AddExtension = true, OverwritePrompt = true, FilterIndex = filterIndex };
        return d.ShowDialog() == true ? d.FileName : null;
    }

    public static string? Folder(string title)
    {
        if (AutoAnswer != null) return AutoAnswer(title);
        var d = new OpenFolderDialog { Title = title };
        return d.ShowDialog() == true ? d.FolderName : null;
    }
}
