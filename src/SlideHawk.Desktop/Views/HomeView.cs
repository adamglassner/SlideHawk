using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>Home: greeting with quick actions, recent presentations, samples to start from, new presentations from a
/// theme, and slide show shortcuts.</summary>
public sealed class HomeView : UserControl
{
    public int RecentCount { get; private set; }

    public HomeView()
    {
        var root = new StackPanel();
        root.Children.Add(Hero());

        var recent = App.Settings.RecentFiles.Where(r => File.Exists(r.Path)).Take(8).ToList();
        RecentCount = recent.Count;
        root.Children.Add(SectionHeader("Recent", recent.Count > 0 ? "Open…" : null, () => MainWindow.Instance?.OpenWithDialog()));
        if (recent.Count == 0)
        {
            var empty = new StackPanel();
            empty.Children.Add(Ui.Wrap("Presentations you open or save show up here. SlideHawk opens its own .slidehawk files and PowerPoint .pptx files.", muted: true, size: 13.5));
            empty.Children.Add(EditorView.LabeledButton("Open a presentation…", Ic.FolderOpen, "GhostButton", "Open a .slidehawk or .pptx file (Ctrl+O)", () => MainWindow.Instance?.OpenWithDialog()).Also(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 12, 0, 0); }));
            root.Children.Add(Ui.Card(empty).Also(c => c.Margin = new Thickness(0, 0, 0, 24)));
        }
        else
        {
            var grid = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, -16, 24) };
            foreach (var r in recent) grid.Children.Add(RecentCard(r).Also(c => c.Margin = new Thickness(0, 0, 16, 16)));
            root.Children.Add(grid);
        }

        root.Children.Add(SectionHeader("Start from a sample", "All templates", () => MainWindow.Instance?.GoTo("templates")));
        var samples = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, -16, 24) };
        var decks = SampleDecks.Create();
        for (int i = 0; i < decks.Length; i++)
        {
            int index = i;
            samples.Children.Add(SampleCard(decks[i], () => MainWindow.Instance?.OpenSample(index)).Also(c => c.Margin = new Thickness(0, 0, 16, 0)));
        }
        root.Children.Add(samples);

        var mid = new Grid { Margin = new Thickness(0, 0, 0, 18) };
        mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.7, GridUnitType.Star) });
        mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        mid.Children.Add(Themes().At(0));
        mid.Children.Add(Shortcuts().At(2));
        root.Children.Add(mid);
        Content = root;
    }

    private static FrameworkElement Hero()
    {
        var hero = new Border { CornerRadius = new CornerRadius(18), Padding = new Thickness(30, 26, 30, 26), Margin = new Thickness(0, 0, 0, 26) };
        hero.SetResourceReference(Border.BackgroundProperty, "Brush.Hero");
        var dock = new DockPanel();
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(HeroAction(Ic.SlideAdd, "New", "New presentation (Ctrl+N)", () => MainWindow.Instance?.NewPresentation()));
        actions.Children.Add(HeroAction(Ic.FolderOpen, "Open", "Open a .slidehawk or .pptx file (Ctrl+O)", () => MainWindow.Instance?.OpenWithDialog()));
        actions.Children.Add(HeroAction(Ic.Slide, "Continue", "Back to the presentation you were working on", () => MainWindow.Instance?.GoTo("slides")));
        actions.Children.Add(HeroAction(Ic.Play, "Present", "Play the open presentation (F5)", () => { var m = MainWindow.Instance; if (m != null) m.Present(m.Doc); }));
        DockPanel.SetDock(actions, Dock.Right);
        dock.Children.Add(actions);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        int hour = DateTime.Now.Hour;
        var title = new TextBlock { Text = hour < 12 ? "Good morning" : hour < 17 ? "Good afternoon" : "Good evening", FontSize = 30, FontWeight = FontWeights.Bold };
        title.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        title.SetResourceReference(TextBlock.ForegroundProperty, "Brush.HeroText");
        text.Children.Add(title);
        text.Children.Add(Ui.Text($"{DateTime.Now:dddd, MMMM d}", size: 14, brushKey: "Brush.HeroMuted").Also(t => t.Margin = new Thickness(0, 6, 0, 0)));
        var doc = MainWindow.Instance?.Doc;
        if (doc != null)
            text.Children.Add(Ui.Text($"Open: {doc.DisplayName}{(doc.IsDirty ? " (unsaved changes)" : "")}  ·  {doc.Pres.Slides.Count} slides", size: 13, brushKey: "Brush.HeroMuted").Also(t => t.Margin = new Thickness(0, 3, 0, 0)));
        dock.Children.Add(text);
        hero.Child = dock;
        return hero;
    }

    private static Button HeroAction(string glyph, string label, string tooltip, Action click)
    {
        var b = new Button { Style = Ui.S("BaseButton"), Width = 96, Padding = new Thickness(8, 12, 8, 10), Margin = new Thickness(8, 0, 0, 0), ToolTip = tooltip };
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

    private static Border Thumbnail(FrameworkElement content, double ratio = 9.0 / 16)
    {
        var thumb = new Border { CornerRadius = new CornerRadius(14, 14, 0, 0), ClipToBounds = true, Child = content };
        thumb.SizeChanged += (_, e) => thumb.Clip = new RectangleGeometry(new Rect(new Point(0, 0), new Size(e.NewSize.Width, e.NewSize.Height + 14)), 14, 14);
        return thumb;
    }

    private static FrameworkElement RecentCard(RecentFile r)
    {
        var sp = new StackPanel();
        FrameworkElement picture;
        if (PresentationFile.ReadThumbnail(r.Path) is System.Windows.Media.Imaging.BitmapSource bmp)
            picture = new Image { Source = bmp, Stretch = Stretch.UniformToFill, Height = 120 };
        else
        {
            var g = new Grid { Height = 120 };
            g.SetResourceReference(Panel.BackgroundProperty, "Brush.SurfaceAlt");
            bool pptx = Path.GetExtension(r.Path).Equals(".pptx", StringComparison.OrdinalIgnoreCase);
            g.Children.Add(new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
                Children = { Ui.Icon(Ic.Slides, 34, "Brush.Accent").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center), Ui.Text(pptx ? "PowerPoint" : "SlideHawk", muted: true, size: 12).Also(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 6, 0, 0); }) },
            });
            picture = g;
        }
        sp.Children.Add(Thumbnail(picture));
        var info = new StackPanel { Margin = new Thickness(14, 11, 14, 12) };
        info.Children.Add(Ui.Text(Path.GetFileNameWithoutExtension(r.Path), size: 14.5, weight: FontWeights.SemiBold));
        info.Children.Add(Ui.Text(Ago(r.Opened), muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 3, 0, 0)));
        info.Children.Add(Ui.Text(Path.GetDirectoryName(r.Path) ?? "", muted: true, size: 11).Also(t => { t.Margin = new Thickness(0, 2, 0, 0); t.ToolTip = r.Path; }));
        sp.Children.Add(info);
        var button = new Button { Style = Ui.S("CardButton"), Content = new Border { Style = Ui.S("Card"), Padding = new Thickness(0), Child = sp }, ToolTip = r.Path };
        button.Click += (_, _) => MainWindow.Instance?.OpenFile(r.Path);
        var remove = new MenuItem { Header = "Remove from list" };
        remove.Click += (_, _) => { App.Settings.RecentFiles.Remove(r); App.Settings.Save(); MainWindow.Instance?.GoTo("home", force: true); };
        var folder = new MenuItem { Header = "Show in folder" };
        folder.Click += (_, _) => { try { System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{r.Path}\""); } catch { } };
        button.ContextMenu = new ContextMenu { Items = { folder, remove } };
        System.Windows.Automation.AutomationProperties.SetName(button, Path.GetFileName(r.Path));
        return button;
    }

    private static string Ago(DateTime when)
    {
        var d = DateTime.Now - when;
        if (d.TotalMinutes < 2) return "Opened just now";
        if (d.TotalHours < 1) return $"Opened {(int)d.TotalMinutes} minutes ago";
        if (when.Date == DateTime.Today) return $"Opened today at {when:h:mm tt}";
        if (when.Date == DateTime.Today.AddDays(-1)) return $"Opened yesterday at {when:h:mm tt}";
        return $"Opened {when:MMM d} at {when:h:mm tt}";
    }

    private static FrameworkElement SampleCard(Presentation d, Action open)
    {
        var sp = new StackPanel();
        sp.Children.Add(Thumbnail(SlideRenderer.View(d.Slides[0])));
        var info = new StackPanel { Margin = new Thickness(16, 13, 16, 14) };
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        top.Children.Add(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(4.5), Background = SlideRenderer.B(d.Theme.Accent), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }.Also(b => DockPanel.SetDock(b, Dock.Left)));
        top.Children.Add(Ui.Text(d.Category, muted: true, size: 11.5));
        info.Children.Add(top);
        info.Children.Add(Ui.Text(d.Title, size: 15.5, weight: FontWeights.SemiBold).Also(t => { t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; }));
        var desc = Ui.Wrap(d.Description, muted: true, size: 12.5, lineHeight: 18);
        desc.Height = 36;
        desc.TextTrimming = TextTrimming.CharacterEllipsis;
        desc.Margin = new Thickness(0, 4, 0, 8);
        info.Children.Add(desc);
        info.Children.Add(Ui.Text($"{d.Slides.Count} slides · {d.Theme.Name}", muted: true, size: 11.5));
        sp.Children.Add(info);
        var button = new Button { Style = Ui.S("CardButton"), Content = new Border { Style = Ui.S("Card"), Padding = new Thickness(0), Child = sp }, ToolTip = "Open a copy of this sample to edit" };
        button.Click += (_, _) => open();
        System.Windows.Automation.AutomationProperties.SetName(button, d.Title);
        return button;
    }

    private static FrameworkElement Themes()
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.CardHeader(Ic.Brush, "New presentation with a theme"));
        var grid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -12, 0) };
        var holder = new Presentation();
        foreach (var theme in SampleDecks.Themes)
        {
            var item = new StackPanel { Margin = new Thickness(0, 0, 12, 12) };
            var b = new Button { Style = Ui.S("CardButton"), ToolTip = $"New presentation with the {theme.Name} theme" };
            b.Content = new Border { CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = SlideRenderer.View(EditorView.ThemePreviewSlide(holder, theme), double.NaN, theme) };
            var th = theme;
            b.Click += (_, _) => MainWindow.Instance?.NewPresentation(th);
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
        sp.Children.Add(Ui.CardHeader(Ic.Play, "Handy keys"));
        foreach (var (keys, what) in new[]
        {
            ("Ctrl+M", "New slide"),
            ("Ctrl+D", "Duplicate what's selected"),
            ("Ctrl+Z  Ctrl+Y", "Undo and redo"),
            ("F5", "Play from the first slide"),
            ("Shift+F5", "Play from the current slide"),
            ("B  W", "Black or white screen in the show"),
            ("Esc", "End the slide show"),
        })
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            var key = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3, 8, 3), MinWidth = 96, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top };
            key.SetResourceReference(Border.BackgroundProperty, "Brush.SurfaceAlt");
            key.Child = Ui.Text(keys, size: 12, weight: FontWeights.SemiBold).Also(t => t.HorizontalAlignment = HorizontalAlignment.Center);
            DockPanel.SetDock(key, Dock.Left);
            row.Children.Add(key);
            row.Children.Add(Ui.Wrap(what, size: 13));
            sp.Children.Add(row);
        }
        return Ui.Card(sp);
    }
}
