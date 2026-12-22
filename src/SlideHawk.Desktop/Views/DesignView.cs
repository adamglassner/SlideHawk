using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>
/// Design: pick a theme (each previewed on your own first slide), a color variant and a font pair, change the theme's
/// colors one by one, its background decoration, and the slide size. Changes apply to the whole presentation.
/// </summary>
public sealed class DesignView : UserControl
{
    private readonly DocumentSession _doc;
    private readonly StackPanel _root = new();

    public DesignView(DocumentSession doc)
    {
        _doc = doc;
        Content = _root;
        Build();
        Loaded += (_, _) => { _doc.Changed += OnChanged; _doc.Reloaded += Build; };
        Unloaded += (_, _) => { _doc.Changed -= OnChanged; _doc.Reloaded -= Build; };
    }

    private void OnChanged(string? id) { if (id == null) Build(); }

    private Presentation P => _doc.Pres;

    private void Build()
    {
        _root.Children.Clear();
        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
        head.Children.Add(new TextBlock { Text = "Design", Style = Ui.S("PageTitle") });
        head.Children.Add(new TextBlock { Text = $"{_doc.DisplayName}  ·  {P.Theme.Name} theme  ·  {P.SizeName}", Style = Ui.S("Muted"), FontSize = 14, Margin = new Thickness(0, 4, 0, 0) });
        _root.Children.Add(head);

        var sample = P.Slides.FirstOrDefault() ?? SlideFactory.Create(SlideLayout.Title, P);
        // Themes
        var themes = Section(Ic.Brush, "Themes", "Each theme shown on your first slide. Click one to use it for every slide.");
        var grid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -14, 0) };
        foreach (var theme in SampleDecks.Themes) grid.Children.Add(ThemeCard(theme, sample, theme.Name == P.Theme.Name.Split(" (")[0]));
        themes.Children.Add(grid);

        // Variants
        var variants = Section(Ic.Color, "Variants", $"Other takes on {P.Theme.Name.Split(" (")[0]}'s colors.");
        var vgrid = new UniformGrid { Columns = 5, Margin = new Thickness(0, 0, -14, 0) };
        foreach (var v in EditorView.Variants(P.Theme)) vgrid.Children.Add(ThemeCard(v, sample, v.Name == P.Theme.Name, small: true));
        variants.Children.Add(vgrid);

        // Colors and fonts side by side
        var row = new Grid { Margin = new Thickness(0, 0, 0, 18) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(ColorsCard().At(0));
        row.Children.Add(FontsCard().At(2));
        _root.Children.Add(row);

        // Decoration and size
        var row2 = new Grid { Margin = new Thickness(0, 0, 0, 18) };
        row2.ColumnDefinitions.Add(new ColumnDefinition());
        row2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        row2.ColumnDefinitions.Add(new ColumnDefinition());
        var decor = new StackPanel();
        decor.Children.Add(Ui.CardHeader(Ic.Sparkle, "Background decoration"));
        var kinds = Enum.GetValues<ThemeDecor>().ToList();
        var chips = HawkDialog.Choices(kinds.Select(k => k.ToString()), kinds.IndexOf(P.Theme.Decor));
        chips.Changed += () => { var t = P.Theme.Clone(); t.Decor = kinds[chips.SelectedIndex]; SlideOps.ApplyTheme(_doc, t); };
        decor.Children.Add(chips);
        var plainBg = EditorView.LabeledButton("Use the theme background on every slide", Ic.PaintBucket, "GhostButton", "Remove the slides' own backgrounds", () =>
        {
            foreach (var s in P.Slides) s.Background = null;
            _doc.Commit();
            Toaster.Show("Every slide uses the theme background.");
        });
        decor.Children.Add(plainBg.Also(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 8, 0, 0); }));
        row2.Children.Add(Ui.Card(decor).At(0));
        var size = new StackPanel();
        size.Children.Add(Ui.CardHeader(Ic.SlideSize, "Slide size"));
        var sizes = HawkDialog.Choices(["Widescreen (16:9)", "Standard (4:3)"], P.IsWide ? 0 : 1);
        sizes.Changed += () => { if (sizes.SelectedIndex == 0) SlideOps.SetSlideSize(_doc, 1280, 720); else SlideOps.SetSlideSize(_doc, 960, 720); };
        size.Children.Add(sizes);
        size.Children.Add(Ui.Wrap("Everything on the slides is scaled to fit the new size.", muted: true, size: 12.5).Also(t => t.Margin = new Thickness(0, 6, 0, 0)));
        row2.Children.Add(Ui.Card(size).At(2));
        _root.Children.Add(row2);
    }

    private StackPanel Section(string glyph, string title, string description)
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.CardHeader(glyph, title));
        sp.Children.Add(Ui.Wrap(description, muted: true, size: 12.5).Also(t => t.Margin = new Thickness(0, -6, 0, 12)));
        _root.Children.Add(Ui.Card(sp).Also(c => c.Margin = new Thickness(0, 0, 0, 18)));
        return sp;
    }

    private FrameworkElement ThemeCard(DeckTheme theme, Slide sample, bool current, bool small = false)
    {
        var item = new StackPanel { Margin = new Thickness(0, 0, 14, 14) };
        // Draw the user's own first slide in this theme
        var copy = SlideFactory.CloneSlide(sample);
        new Presentation { Theme = theme, Width = P.Width, Height = P.Height, Slides = [copy], Media = P.Media }.Renumber();
        var b = new Button { Style = Ui.S("CardButton"), ToolTip = $"Use {theme.Name}" };
        var frame = new Border { CornerRadius = new CornerRadius(8), ClipToBounds = true, BorderThickness = new Thickness(current ? 3 : 0), Child = SlideRenderer.View(copy, double.NaN, theme) };
        frame.SetResourceReference(Border.BorderBrushProperty, "Brush.Accent");
        b.Content = frame;
        System.Windows.Automation.AutomationProperties.SetName(b, theme.Name);
        b.Click += (_, _) => SlideOps.ApplyTheme(_doc, theme);
        item.Children.Add(b);
        item.Children.Add(Ui.Text(theme.Name + (current ? "  (in use)" : ""), size: small ? 12 : 13, weight: current ? FontWeights.SemiBold : FontWeights.Normal).Also(t => t.Margin = new Thickness(2, 6, 0, 0)));
        return item;
    }

    private FrameworkElement ColorsCard()
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.CardHeader(Ic.Color, "Theme colors"));
        sp.Children.Add(Ui.Wrap("Everything that uses theme colors changes with them.", muted: true, size: 12.5).Also(t => t.Margin = new Thickness(0, -6, 0, 10)));
        var t = P.Theme;
        foreach (var (label, get, set) in new (string, Func<DeckTheme, string>, Action<DeckTheme, string>)[]
        {
            ("Background", x => x.Background, (x, v) => x.Background = v),
            ("Background 2", x => x.Background2, (x, v) => x.Background2 = v),
            ("Surface", x => x.Surface, (x, v) => x.Surface = v),
            ("Text", x => x.Text, (x, v) => x.Text = v),
            ("Muted text", x => x.Muted, (x, v) => x.Muted = v),
            ("Accent", x => x.Accent, (x, v) => x.Accent = v),
            ("Accent 2", x => x.Accent2, (x, v) => x.Accent2 = v),
        })
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            row.Children.Add(Ui.Text(label, size: 13).Also(x => { x.Width = 110; DockPanel.SetDock(x, Dock.Left); }));
            var swatch = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(5), Background = SlideRenderer.B(get(t)), Margin = new Thickness(0, 0, 8, 0), BorderThickness = new Thickness(1) };
            swatch.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
            var btn = new Button { Style = Ui.S("GhostButton"), Padding = new Thickness(8, 4, 8, 4), HorizontalAlignment = HorizontalAlignment.Left };
            btn.Content = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Children = { swatch, new TextBlock { Text = get(t).ToUpperInvariant(), VerticalAlignment = VerticalAlignment.Center } } };
            var setter = set;
            btn.Click += (_, _) => Pickers.PickColor(btn, t, v =>
            {
                if (v == null) return;
                var th = P.Theme.Clone();
                setter(th, ColorTokens.Hex(ColorTokens.Resolve(v, P.Theme)));
                th.Name = th.Name.EndsWith(" (custom)") ? th.Name : th.Name.Split(" (")[0] + " (custom)";
                SlideOps.ApplyTheme(_doc, th);
            });
            row.Children.Add(btn);
            sp.Children.Add(row);
        }
        return Ui.Card(sp);
    }

    private FrameworkElement FontsCard()
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.CardHeader(Ic.Font, "Theme fonts"));
        sp.Children.Add(Ui.Wrap("Titles and body text use these unless you picked a font yourself.", muted: true, size: 12.5).Also(t => t.Margin = new Thickness(0, -6, 0, 10)));
        foreach (var (name, title, body) in EditorView.FontPairs)
        {
            bool current = P.Theme.TitleFont == title && P.Theme.BodyFont == body;
            var b = new Button { Style = Ui.S("CardButton"), Margin = new Thickness(0, 0, 0, 8), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            var inner = new Border { Style = Ui.S("Card"), Padding = new Thickness(14, 10, 14, 10), BorderThickness = new Thickness(current ? 2 : 1) };
            if (current) inner.SetResourceReference(Border.BorderBrushProperty, "Brush.Accent");
            var st = new StackPanel();
            st.Children.Add(new TextBlock { Text = $"{name}: {title.Split(',')[0]}", FontFamily = new System.Windows.Media.FontFamily(title), FontSize = 17, FontWeight = FontWeights.Bold }.Also(x => x.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text")));
            st.Children.Add(new TextBlock { Text = $"Body text in {body.Split(',')[0]}", FontFamily = new System.Windows.Media.FontFamily(body), FontSize = 13, Margin = new Thickness(0, 2, 0, 0) }.Also(x => x.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted")));
            inner.Child = st;
            b.Content = inner;
            var (t1, b1) = (title, body);
            b.Click += (_, _) => { var th = P.Theme.Clone(); th.TitleFont = t1; th.BodyFont = b1; SlideOps.ApplyTheme(_doc, th); };
            sp.Children.Add(b);
        }
        return Ui.Card(sp);
    }
}
