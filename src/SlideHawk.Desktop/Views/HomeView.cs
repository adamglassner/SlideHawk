using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>Home: greeting with quick actions, recent presentations, the theme gallery, slide show shortcuts and every
/// layout in the sample decks.</summary>
public sealed class HomeView : UserControl
{
    /// <summary>A one-slide deck used to preview the themes.</summary>
    private static readonly Deck ThemePreview = new([new Slide { Layout = SlideLayout.Title, Title = "Presentation title", Subtitle = "Add a subtitle" }])
    {
        Name = "Theme preview", Category = "Theme", Description = "", Author = "", Theme = SampleDecks.Midnight,
    };

    public HomeView()
    {
        var root = new StackPanel();
        root.Children.Add(Hero());

        root.Children.Add(SectionHeader("Recent presentations", "Open Slide Sorter", () => MainWindow.Instance?.GoTo("sorter")));
        var cards = new UniformGrid { Columns = SampleDecks.All.Length, Margin = new Thickness(0, 0, -16, 24) };
        foreach (var d in SampleDecks.All)
            cards.Children.Add(DeckCard(d).Also(c => c.Margin = new Thickness(0, 0, 16, 0)));
        root.Children.Add(cards);

        var mid = new Grid { Margin = new Thickness(0, 0, 0, 18) };
        mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.7, GridUnitType.Star) });
        mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        mid.Children.Add(Themes().At(0));
        mid.Children.Add(Shortcuts().At(2));
        root.Children.Add(mid);

        root.Children.Add(Layouts());
        Content = root;
    }

    private static FrameworkElement Hero()
    {
        var hero = new Border { CornerRadius = new CornerRadius(18), Padding = new Thickness(30, 26, 30, 26), Margin = new Thickness(0, 0, 0, 26) };
        hero.SetResourceReference(Border.BackgroundProperty, "Brush.Hero");
        var dock = new DockPanel();

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(HeroAction(Ic.SlideAdd, "New deck", () => Toaster.Soon("New presentations")));
        actions.Children.Add(HeroAction(Ic.FolderOpen, "Open .pptx", () => Toaster.Soon("Opening PowerPoint files")));
        actions.Children.Add(HeroAction(Ic.Template, "From template", () => Toaster.Soon("Templates")));
        actions.Children.Add(HeroAction(Ic.Play, "Present", () => { var m = MainWindow.Instance; m?.Present(m.CurrentDeck); }));
        DockPanel.SetDock(actions, Dock.Right);
        dock.Children.Add(actions);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        int hour = DateTime.Now.Hour;
        string greeting = hour < 12 ? "Good morning" : hour < 17 ? "Good afternoon" : "Good evening";
        var title = new TextBlock { Text = greeting, FontSize = 30, FontWeight = FontWeights.Bold };
        title.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        title.SetResourceReference(TextBlock.ForegroundProperty, "Brush.HeroText");
        text.Children.Add(title);
        text.Children.Add(Ui.Text($"{DateTime.Now:dddd, MMMM d}", size: 14, brushKey: "Brush.HeroMuted").Also(t => t.Margin = new Thickness(0, 6, 0, 0)));
        text.Children.Add(Ui.Text($"{SampleDecks.All.Length} sample presentations · {SampleDecks.SlideCount} slides · {SampleDecks.Themes.Length} themes", size: 13, brushKey: "Brush.HeroMuted").Also(t => t.Margin = new Thickness(0, 3, 0, 0)));
        dock.Children.Add(text);
        hero.Child = dock;
        return hero;
    }

    private static Button HeroAction(string glyph, string label, Action click)
    {
        var b = new Button { Style = Ui.S("BaseButton"), Width = 104, Padding = new Thickness(8, 12, 8, 10), Margin = new Thickness(8, 0, 0, 0) };
        b.SetResourceReference(BackgroundProperty, "Brush.SidebarCard");
        var sp = new StackPanel();
        sp.Children.Add(Ui.Icon(glyph, 22, "Brush.Highlight").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center));
        sp.Children.Add(Ui.Text(label, size: 12.5, brushKey: "Brush.HeroText").Also(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 7, 0, 0); }));
        b.Content = sp;
        b.Click += (_, _) => click();
        System.Windows.Automation.AutomationProperties.SetName(b, label);
        return b;
    }

    private static DockPanel SectionHeader(string title, string? link, Action? onLink)
    {
        var dock = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        if (link != null)
        {
            var b = new Button { Style = Ui.S("LinkButton"), Content = link };
            b.Click += (_, _) => onLink?.Invoke();
            DockPanel.SetDock(b, Dock.Right);
            dock.Children.Add(b);
        }
        dock.Children.Add(new TextBlock { Text = title, Style = Ui.S("CardTitle"), VerticalAlignment = VerticalAlignment.Center });
        return dock;
    }

    private static FrameworkElement DeckCard(Deck d)
    {
        var sp = new StackPanel();
        var thumb = new Border { CornerRadius = new CornerRadius(14, 14, 0, 0), ClipToBounds = true, Child = SlideRenderer.View(d.Slides[0]) };
        thumb.SizeChanged += (_, e) => thumb.Clip = new System.Windows.Media.RectangleGeometry(new Rect(new Point(0, 0), new Size(e.NewSize.Width, e.NewSize.Height + 14)), 14, 14);
        sp.Children.Add(thumb);
        var info = new StackPanel { Margin = new Thickness(16, 13, 16, 14) };
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        top.Children.Add(new Border
        {
            Width = 9, Height = 9, CornerRadius = new CornerRadius(4.5), Background = SlideRenderer.B(d.Theme.Accent), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
        }.Also(b => DockPanel.SetDock(b, Dock.Left)));
        top.Children.Add(Ui.Text(d.EditedText, muted: true, size: 11.5).Also(t => DockPanel.SetDock(t, Dock.Right)));
        top.Children.Add(Ui.Text(d.Category, muted: true, size: 11.5));
        info.Children.Add(top);
        info.Children.Add(Ui.Text(d.Name, size: 15.5, weight: FontWeights.SemiBold));
        var desc = Ui.Wrap(d.Description, muted: true, size: 12.5, lineHeight: 18);
        desc.Height = 36;
        desc.TextTrimming = TextTrimming.CharacterEllipsis;
        desc.Margin = new Thickness(0, 4, 0, 8);
        info.Children.Add(desc);
        info.Children.Add(Ui.Text($"{d.Slides.Count} slides  ·  {d.Theme.Name} theme  ·  {d.Duration}", muted: true, size: 11.5));
        sp.Children.Add(info);

        var button = new Button { Style = Ui.S("CardButton"), Content = new Border { Style = Ui.S("Card"), Padding = new Thickness(0), Child = sp }, ToolTip = "Open in the Slides view" };
        button.Click += (_, _) => MainWindow.Instance?.OpenDeck(d, "slides");
        System.Windows.Automation.AutomationProperties.SetName(button, d.Name);
        return button;
    }

    private static FrameworkElement Themes()
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.CardHeader(Ic.Brush, "Start with a theme", "SOON"));
        var grid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -12, 0) };
        foreach (var theme in SampleDecks.Themes)
        {
            var item = new StackPanel { Margin = new Thickness(0, 0, 12, 12) };
            var b = new Button { Style = Ui.S("CardButton"), Tag = "New presentations from a theme", ToolTip = $"New presentation with the {theme.Name} theme" };
            b.Content = new Border { CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = SlideRenderer.View(ThemePreview.Slides[0], double.NaN, theme) };
            b.Click += (s, _) => Toaster.Soon(s);
            System.Windows.Automation.AutomationProperties.SetName(b, theme.Name);
            item.Children.Add(b);
            item.Children.Add(Ui.Text(theme.Name, size: 12.5).Also(t => t.Margin = new Thickness(2, 6, 0, 0)));
            grid.Children.Add(item);
        }
        sp.Children.Add(grid);
        return Ui.Card(sp);
    }

    private static FrameworkElement Shortcuts()
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.CardHeader(Ic.Play, "Presenting"));
        foreach (var (keys, what) in new[]
        {
            ("F5", "Play from the first slide"),
            ("Shift+F5", "Play from the current slide"),
            ("→  Space", "Next slide"),
            ("←", "Previous slide"),
            ("Home  End", "First or last slide"),
            ("B  W", "Black or white screen"),
            ("Esc", "End the slide show"),
        })
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            var key = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3, 8, 3), MinWidth = 92, Margin = new Thickness(0, 0, 12, 0) };
            key.SetResourceReference(Border.BackgroundProperty, "Brush.SurfaceAlt");
            key.Child = Ui.Text(keys, size: 12, weight: FontWeights.SemiBold).Also(t => t.HorizontalAlignment = HorizontalAlignment.Center);
            DockPanel.SetDock(key, Dock.Left);
            row.Children.Add(key);
            row.Children.Add(Ui.Text(what, size: 13));
            sp.Children.Add(row);
        }
        sp.Children.Add(Ui.Wrap("Presenter view shows your notes, the next slide and a timer while you rehearse.", muted: true, size: 12, lineHeight: 17).Also(w => w.Margin = new Thickness(0, 10, 0, 8)));
        var open = new Button { Style = Ui.S("GhostButton"), Content = "Open Presenter view", HorizontalAlignment = HorizontalAlignment.Left };
        open.Click += (_, _) => MainWindow.Instance?.GoTo("presenter");
        sp.Children.Add(open);
        return Ui.Card(sp);
    }

    /// <summary>One example of every layout, taken from the sample decks.</summary>
    private static FrameworkElement Layouts()
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.CardHeader(Ic.Layout, "Layouts in the sample decks", "PREVIEW"));
        var grid = new UniformGrid { Columns = 5, Margin = new Thickness(0, 0, -12, 0) };
        var all = SampleDecks.All.SelectMany(d => d.Slides).ToList();
        foreach (var layout in Enum.GetValues<SlideLayout>())
        {
            var slide = all.FirstOrDefault(s => s.Layout == layout && s.Deck != SampleDecks.All[0]) ?? all.FirstOrDefault(s => s.Layout == layout);
            if (slide == null) continue;
            var item = new StackPanel { Margin = new Thickness(0, 0, 12, 14) };
            var b = new Button { Style = Ui.S("CardButton"), ToolTip = $"{slide.Deck.Name}, slide {slide.Number}" };
            b.Content = new Border { CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = SlideRenderer.View(slide) };
            b.Click += (_, _) => MainWindow.Instance?.OpenSlide(slide);
            System.Windows.Automation.AutomationProperties.SetName(b, slide.LayoutName);
            item.Children.Add(b);
            item.Children.Add(Ui.Text(slide.LayoutName, size: 12.5).Also(t => t.Margin = new Thickness(2, 6, 0, 0)));
            grid.Children.Add(item);
        }
        sp.Children.Add(grid);
        return Ui.Card(sp);
    }
}
