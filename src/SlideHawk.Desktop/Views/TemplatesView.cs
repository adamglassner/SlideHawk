using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>Templates: built-in starting points and the user's own. Using one opens an unsaved copy.</summary>
public sealed class TemplatesView : UserControl
{
    public int BuiltInCount { get; private set; }
    public int MineCount { get; private set; }

    public TemplatesView()
    {
        var root = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 20) };
        var save = EditorView.LabeledButton("Save as template…", Ic.SaveCopy, "PrimaryButton", "Save the open presentation as one of your templates", () => MainWindow.Instance?.SaveAsTemplate());
        save.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(save, Dock.Right);
        head.Children.Add(save);
        var titles = new StackPanel();
        titles.Children.Add(new TextBlock { Text = "Templates", Style = Ui.S("PageTitle") });
        titles.Children.Add(new TextBlock { Text = "Start a new presentation from one of these. You get a copy, so the template stays as it is.", Style = Ui.S("Muted"), FontSize = 14, Margin = new Thickness(0, 4, 0, 0) });
        head.Children.Add(titles);
        root.Children.Add(head);

        var mine = Templates.Mine();
        MineCount = mine.Count;
        root.Children.Add(new TextBlock { Text = "My templates", Style = Ui.S("CardTitle"), Margin = new Thickness(0, 0, 0, 12) });
        if (mine.Count == 0)
            root.Children.Add(Ui.Card(Ui.Wrap("You haven't saved any templates yet. Open a presentation you like the look of and choose Save as template. Its slides, theme and layouts become a starting point you can reuse.", muted: true, size: 13.5)).Also(c => c.Margin = new Thickness(0, 0, 0, 24)));
        else root.Children.Add(Grid(mine));

        var builtIn = Templates.BuiltIn();
        BuiltInCount = builtIn.Count;
        root.Children.Add(new TextBlock { Text = "Built in", Style = Ui.S("CardTitle"), Margin = new Thickness(0, 0, 0, 12) });
        root.Children.Add(Grid(builtIn));
        Content = root;
    }

    private static UniformGrid Grid(List<TemplateInfo> items)
    {
        var grid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -16, 24) };
        foreach (var t in items) grid.Children.Add(Card(t).Also(c => c.Margin = new Thickness(0, 0, 16, 16)));
        return grid;
    }

    private static FrameworkElement Card(TemplateInfo t)
    {
        Presentation? preview = null;
        try { preview = t.Make(); } catch { }
        var sp = new StackPanel();
        FrameworkElement thumb = preview?.Slides.FirstOrDefault() is Slide first
            ? SlideRenderer.View(first)
            : new Border { Height = 160 }.Also(b => b.SetResourceReference(Border.BackgroundProperty, "Brush.SurfaceAlt"));
        var frame = new Border { CornerRadius = new CornerRadius(14, 14, 0, 0), ClipToBounds = true, Child = thumb };
        frame.SizeChanged += (_, e) => frame.Clip = new RectangleGeometry(new Rect(new Point(0, 0), new Size(e.NewSize.Width, e.NewSize.Height + 14)), 14, 14);
        sp.Children.Add(frame);
        var info = new StackPanel { Margin = new Thickness(16, 12, 16, 14) };
        info.Children.Add(Ui.Text(t.Category, muted: true, size: 11.5));
        info.Children.Add(Ui.Text(t.Name, size: 15, weight: FontWeights.SemiBold).Also(x => { x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(0, 2, 0, 0); }));
        if (!string.IsNullOrWhiteSpace(t.Description))
            info.Children.Add(Ui.Wrap(t.Description, muted: true, size: 12.5).Also(x => { x.Margin = new Thickness(0, 4, 0, 0); x.MaxHeight = 38; x.TextTrimming = TextTrimming.CharacterEllipsis; }));
        info.Children.Add(Ui.Text($"{preview?.Slides.Count ?? 0} slides{(preview != null ? " · " + preview.Theme.Name : "")}", muted: true, size: 11.5).Also(x => x.Margin = new Thickness(0, 6, 0, 0)));
        sp.Children.Add(info);
        var button = new Button { Style = Ui.S("CardButton"), Content = new Border { Style = Ui.S("Card"), Padding = new Thickness(0), Child = sp }, ToolTip = "Start a new presentation from this template" };
        button.Click += (_, _) => MainWindow.Instance?.NewFromTemplate(t);
        System.Windows.Automation.AutomationProperties.SetName(button, t.Name);
        if (t.IsMine)
        {
            var edit = new MenuItem { Header = "Open the template to change it" };
            edit.Click += (_, _) => MainWindow.Instance?.OpenFile(t.Path!);
            var del = new MenuItem { Header = "Delete template" };
            del.Click += (_, _) =>
            {
                if (!HawkDialog.Confirm("Delete this template?", $"\"{t.Name}\" will be removed from your templates. Presentations you made from it aren't affected.", "Delete", "Cancel", Ic.Delete, danger: true)) return;
                try { Templates.Delete(t); } catch (Exception ex) { HawkDialog.Error("Couldn't delete it", ex.Message); }
                MainWindow.Instance?.GoTo("templates", force: true);
            };
            button.ContextMenu = new ContextMenu { Items = { edit, del } };
            button.ToolTip = "Start a new presentation from this template (right-click to change or delete it)";
        }
        return button;
    }
}
