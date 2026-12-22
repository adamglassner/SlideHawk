using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using SlideHawk.Models;
using SlideHawk.Services;

namespace SlideHawk.Views;

/// <summary>Settings: appearance, editing, new presentations, saving, slide show and export. Every change saves at once.</summary>
public sealed class SettingsView : UserControl
{
    private static AppSettings S => App.Settings;

    public SettingsView()
    {
        var root = new StackPanel();
        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
        head.Children.Add(new TextBlock { Text = "Settings", Style = Ui.S("PageTitle") });
        head.Children.Add(new TextBlock { Text = $"SlideHawk {App.VersionText}  ·  changes save as you make them", Style = Ui.S("Muted"), FontSize = 14, Margin = new Thickness(0, 4, 0, 0) });
        root.Children.Add(head);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var left = new StackPanel();
        var right = new StackPanel();
        grid.Children.Add(left.At(0));
        grid.Children.Add(right.At(2));
        root.Children.Add(grid);

        // Appearance
        var look = Card(left, Ic.Sun, "Appearance");
        var modes = new[] { AppTheme.System, AppTheme.Light, AppTheme.Dark };
        var theme = HawkDialog.Choices(["Match Windows", "Light", "Dark"], Math.Max(0, Array.IndexOf(modes, S.Theme)));
        theme.Changed += () => App.SetThemePreference(modes[theme.SelectedIndex]);
        look.Children.Add(theme);
        look.Children.Add(Hint("Slides always keep their own theme colors; this changes SlideHawk around them."));

        // Editing
        var edit = Card(left, Ic.TextEdit, "Editing");
        edit.Children.Add(Toggle("Check spelling as I type", S.SpellCheck, v => S.SpellCheck = v));
        edit.Children.Add(Toggle("Smart guides when moving things", S.SmartGuides, v => S.SmartGuides = v, "Hold Alt while dragging to turn them off for a moment."));
        edit.Children.Add(Toggle("Show gridlines", S.ShowGridlines, v => S.ShowGridlines = v));
        edit.Children.Add(Toggle("Snap to the grid", S.SnapToGrid, v => S.SnapToGrid = v));
        edit.Children.Add(Toggle("Show speaker notes under the slide", S.ShowNotes, v => S.ShowNotes = v));
        edit.Children.Add(Toggle("Show the format pane", S.ShowFormatPane, v => S.ShowFormatPane = v));

        // New presentations
        var fresh = Card(left, Ic.SlideAdd, "New presentations");
        fresh.Children.Add(Label("Theme"));
        var names = SampleDecks.Themes.Select(t => t.Name).ToList();
        var themes = HawkDialog.Choices(names, Math.Max(0, names.IndexOf(S.DefaultTheme)));
        themes.Changed += () => { S.DefaultTheme = names[themes.SelectedIndex]; S.Save(); };
        fresh.Children.Add(themes);
        fresh.Children.Add(Label("Slide size"));
        var size = HawkDialog.Choices(["Widescreen (16:9)", "Standard (4:3)"], S.DefaultWidescreen ? 0 : 1);
        size.Changed += () => { S.DefaultWidescreen = size.SelectedIndex == 0; S.Save(); };
        fresh.Children.Add(size);
        fresh.Children.Add(Label("Author"));
        var author = new TextBox { Text = S.Author, Margin = new Thickness(0, 0, 0, 4) };
        author.LostKeyboardFocus += (_, _) => { S.Author = author.Text.Trim(); S.Save(); };
        System.Windows.Automation.AutomationProperties.SetName(author, "Author");
        fresh.Children.Add(author);
        fresh.Children.Add(Hint("Saved into the file's properties, and shown in PowerPoint's File › Info."));

        // Saving
        var save = Card(right, Ic.Save, "Saving");
        save.Children.Add(Toggle("Keep a recovery copy while I work", S.AutoRecover, v => S.AutoRecover = v, "If SlideHawk or Windows closes unexpectedly, you're offered your work back the next time it starts."));
        var minutes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(28, 0, 0, 10) };
        minutes.Children.Add(Ui.Text("Every", muted: true, size: 13).Also(t => t.VerticalAlignment = VerticalAlignment.Center));
        var mins = new TextBox { Width = 64, Padding = new Thickness(6, 4, 6, 4), Text = S.AutoRecoverMinutes.ToString(CultureInfo.CurrentCulture), Margin = new Thickness(8, 0, 8, 0) };
        mins.LostKeyboardFocus += (_, _) => { if (int.TryParse(mins.Text, out var m) && m is >= 1 and <= 60) { S.AutoRecoverMinutes = m; S.Save(); } else mins.Text = S.AutoRecoverMinutes.ToString(CultureInfo.CurrentCulture); };
        minutes.Children.Add(mins);
        minutes.Children.Add(Ui.Text("minutes", muted: true, size: 13).Also(t => t.VerticalAlignment = VerticalAlignment.Center));
        save.Children.Add(minutes);
        save.Children.Add(Toggle("Save new presentations as PowerPoint (.pptx)", S.SavePptxByDefault, v => S.SavePptxByDefault = v, "SlideHawk's own .slidehawk format keeps everything exactly; .pptx opens anywhere. Charts are saved into .pptx files as pictures."));
        var clear = EditorView.LabeledButton("Clear recent presentations", Ic.History, "GhostButton", "Empty the Recent list on Home", () =>
        {
            S.RecentFiles.Clear();
            S.Save();
            Toaster.Show("Recent presentations cleared.");
        });
        save.Children.Add(clear.Also(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 6, 0, 0); }));

        // Slide show
        var show = Card(right, Ic.Play, "Slide show");
        show.Children.Add(Toggle("End with a black slide", S.EndWithBlackSlide, v => S.EndWithBlackSlide = v));
        show.Children.Add(Toggle("Show slide numbers and key hints", S.ShowSlideShowHints, v => S.ShowSlideShowHints = v));
        show.Children.Add(Label("Presenter view notes size"));
        var noteSizes = new[] { 14.0, 17, 21, 26 };
        var notes = HawkDialog.Choices(["Small", "Medium", "Large", "Extra large"], Math.Max(0, Array.IndexOf(noteSizes, S.PresenterNotesSize)));
        notes.Changed += () => { S.PresenterNotesSize = noteSizes[notes.SelectedIndex]; S.Save(); };
        show.Children.Add(notes);

        // Export
        var export = Card(right, Ic.Export, "Export");
        export.Children.Add(Label("Picture and PDF quality"));
        var dpis = new[] { 96, 144, 220 };
        var dpi = HawkDialog.Choices(["Standard", "High", "Print"], Math.Max(0, Array.IndexOf(dpis, S.ExportDpi)));
        dpi.Changed += () => { S.ExportDpi = dpis[dpi.SelectedIndex]; S.Save(); };
        export.Children.Add(dpi);
        export.Children.Add(Hint("Higher quality makes sharper pictures and bigger files."));

        // About
        var about = Card(right, Ic.Info, "About");
        about.Children.Add(Ui.Wrap($"SlideHawk {App.VersionText}, part of Bytehawk Studio. Opens and saves .slidehawk and PowerPoint .pptx files, exports PDF and pictures, and prints slides, handouts and notes.", size: 13));
        about.Children.Add(Ui.Wrap("Icons: Fluent UI System Icons (MIT).", muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 6, 0, 0)));
        Content = root;
    }

    private static StackPanel Card(StackPanel column, string glyph, string title)
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.CardHeader(glyph, title));
        column.Children.Add(Ui.Card(sp).Also(c => c.Margin = new Thickness(0, 0, 0, 18)));
        return sp;
    }

    private static TextBlock Label(string text) => Ui.Text(text, muted: true, size: 12.5).Also(t => t.Margin = new Thickness(0, 6, 0, 6));
    private static TextBlock Hint(string text) => Ui.Wrap(text, muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 2, 0, 6));

    private static FrameworkElement Toggle(string text, bool on, Action<bool> set, string? hint = null)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        var cb = new CheckBox { Content = text, IsChecked = on };
        cb.Click += (_, _) => { set(cb.IsChecked == true); S.Save(); };
        sp.Children.Add(cb);
        if (hint != null) sp.Children.Add(Ui.Wrap(hint, muted: true, size: 12).Also(t => t.Margin = new Thickness(28, 2, 0, 0)));
        return sp;
    }
}
