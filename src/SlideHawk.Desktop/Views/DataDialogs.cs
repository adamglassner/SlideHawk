using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using SlideHawk.Models;

namespace SlideHawk.Views;

/// <summary>Editing a table's cells and a chart's data in a grid of boxes.</summary>
public static class DataDialogs
{
    /// <summary>Edits a table. Returns true when OK was clicked (the table has been changed).</summary>
    public static bool EditTable(TableElement table)
    {
        var cells = table.Cells.Select(r => r.ToList()).ToList();
        if (cells.Count == 0) cells.Add(["", ""]);
        int cols = Math.Max(1, cells.Max(r => r.Count));
        foreach (var r in cells) while (r.Count < cols) r.Add("");

        var root = new StackPanel { Width = 600 };
        var gridHost = new ScrollViewer { MaxHeight = 360, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var boxes = new List<List<TextBox>>();
        void Read()
        {
            for (int r = 0; r < boxes.Count; r++)
                for (int c = 0; c < boxes[r].Count; c++) cells[r][c] = boxes[r][c].Text;
        }
        void Build()
        {
            boxes.Clear();
            var g = new Grid();
            int cc = cells.Max(r => r.Count);
            for (int c = 0; c < cc; c++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 110 });
            for (int r = 0; r < cells.Count; r++)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var row = new List<TextBox>();
                for (int c = 0; c < cc; c++)
                {
                    var box = new TextBox { Text = cells[r][c], Margin = new Thickness(0, 0, 6, 6), FontWeight = r == 0 && table.HeaderRow ? FontWeights.SemiBold : FontWeights.Normal };
                    Grid.SetRow(box, r);
                    Grid.SetColumn(box, c);
                    g.Children.Add(box);
                    row.Add(box);
                }
                boxes.Add(row);
            }
            gridHost.Content = g;
        }
        Build();
        root.Children.Add(gridHost);

        var tools = new WrapPanel { Margin = new Thickness(0, 6, 0, 10) };
        Button Tool(string label, Action act)
        {
            var b = new Button { Style = Ui.S("GhostButton"), Content = label, Margin = new Thickness(0, 0, 6, 6) };
            b.Click += (_, _) => { Read(); act(); Build(); };
            tools.Children.Add(b);
            return b;
        }
        Tool("Add row", () => cells.Add(Enumerable.Repeat("", cells[0].Count).ToList()));
        Tool("Add column", () => { foreach (var r in cells) r.Add(""); });
        Tool("Remove last row", () => { if (cells.Count > 1) cells.RemoveAt(cells.Count - 1); });
        Tool("Remove last column", () => { if (cells[0].Count > 1) foreach (var r in cells) r.RemoveAt(r.Count - 1); });
        root.Children.Add(tools);
        var header = HawkDialog.Check("Header row", table.HeaderRow);
        var first = HawkDialog.Check("First column in bold", table.FirstColumn);
        var banded = HawkDialog.Check("Banded rows", table.Banded);
        root.Children.Add(header);
        root.Children.Add(first);
        root.Children.Add(banded);

        if (!HawkDialog.Form("Edit table", "Type into the cells. Tab moves to the next one.", root, "Done", Ic.TableEdit)) return false;
        Read();
        table.Cells = cells;
        table.HeaderRow = header.IsChecked == true;
        table.FirstColumn = first.IsChecked == true;
        table.Banded = banded.IsChecked == true;
        return true;
    }

    /// <summary>Asks for a table size for Insert › Table. Returns (rows, columns) or null.</summary>
    public static (int Rows, int Cols)? AskTableSize()
    {
        var rows = new TextBox { Text = "4", Width = 80, HorizontalAlignment = HorizontalAlignment.Left };
        var cols = new TextBox { Text = "3", Width = 80, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(HawkDialog.Field("Rows", rows));
        sp.Children.Add(HawkDialog.Field("Columns", cols));
        var error = Ui.Text("", size: 12.5, brushKey: "Brush.Danger");
        sp.Children.Add(error);
        int r = 4, c = 3;
        bool ok = HawkDialog.Form("Insert a table", null, sp, "Insert", Ic.Table, () =>
        {
            if (!int.TryParse(rows.Text, out r) || !int.TryParse(cols.Text, out c) || r < 1 || c < 1 || r > 30 || c > 15)
            {
                error.Text = "Use 1 to 30 rows and 1 to 15 columns.";
                return false;
            }
            return true;
        });
        return ok ? (r, c) : null;
    }

    /// <summary>Edits a chart's type, data and options. Returns true when changed.</summary>
    public static bool EditChart(ChartElement chart)
    {
        var categories = chart.Categories.ToList();
        var series = chart.Series.Select(s => new ChartSeries { Name = s.Name, Color = s.Color, Values = s.Values.ToList() }).ToList();
        if (categories.Count == 0) categories.Add("Category 1");
        if (series.Count == 0) series.Add(new ChartSeries { Name = "Series 1" });
        foreach (var s in series) while (s.Values.Count < categories.Count) s.Values.Add(0);

        var root = new StackPanel { Width = 620 };
        var kinds = Enum.GetValues<ChartKind>().ToList();
        var type = HawkDialog.Choices(kinds.Select(k => k.ToString()), kinds.IndexOf(chart.Chart));
        root.Children.Add(HawkDialog.Field("Chart type", type));

        var gridHost = new ScrollViewer { MaxHeight = 300, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var nameBoxes = new List<TextBox>();
        var catBoxes = new List<TextBox>();
        var valueBoxes = new List<List<TextBox>>();
        var error = Ui.Text("", size: 12.5, brushKey: "Brush.Danger");

        bool Read()
        {
            for (int s = 0; s < nameBoxes.Count; s++) series[s].Name = nameBoxes[s].Text;
            for (int c = 0; c < catBoxes.Count; c++) categories[c] = catBoxes[c].Text;
            for (int c = 0; c < valueBoxes.Count; c++)
                for (int s = 0; s < valueBoxes[c].Count; s++)
                {
                    var text = valueBoxes[c][s].Text.Trim().Replace(",", "");
                    if (text.Length == 0) { series[s].Values[c] = 0; continue; }
                    if (!double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var v) && !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                    {
                        error.Text = $"\"{valueBoxes[c][s].Text}\" isn't a number.";
                        return false;
                    }
                    series[s].Values[c] = v;
                }
            error.Text = "";
            return true;
        }
        void Build()
        {
            nameBoxes.Clear(); catBoxes.Clear(); valueBoxes.Clear();
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
            for (int s = 0; s < series.Count; s++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 100 });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.Children.Add(Ui.Text("Category", muted: true, size: 12).Also(t => t.Margin = new Thickness(2, 0, 0, 6)));
            for (int s = 0; s < series.Count; s++)
            {
                var nb = new TextBox { Text = series[s].Name, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 6, 6) };
                Grid.SetColumn(nb, s + 1);
                g.Children.Add(nb);
                nameBoxes.Add(nb);
            }
            for (int c = 0; c < categories.Count; c++)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var cb = new TextBox { Text = categories[c], Margin = new Thickness(0, 0, 6, 6) };
                Grid.SetRow(cb, c + 1);
                g.Children.Add(cb);
                catBoxes.Add(cb);
                var row = new List<TextBox>();
                for (int s = 0; s < series.Count; s++)
                {
                    var vb = new TextBox { Text = series[s].Values[c].ToString("0.####", CultureInfo.CurrentCulture), Margin = new Thickness(0, 0, 6, 6), TextAlignment = TextAlignment.Right };
                    Grid.SetRow(vb, c + 1);
                    Grid.SetColumn(vb, s + 1);
                    g.Children.Add(vb);
                    row.Add(vb);
                }
                valueBoxes.Add(row);
            }
            gridHost.Content = g;
        }
        Build();
        root.Children.Add(HawkDialog.Field("Data", gridHost));

        var tools = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        void Tool(string label, Action act)
        {
            var b = new Button { Style = Ui.S("GhostButton"), Content = label, Margin = new Thickness(0, 0, 6, 6) };
            b.Click += (_, _) => { if (!Read()) return; act(); Build(); };
            tools.Children.Add(b);
        }
        Tool("Add category", () => { categories.Add($"Category {categories.Count + 1}"); foreach (var s in series) s.Values.Add(0); });
        Tool("Add series", () => series.Add(new ChartSeries { Name = $"Series {series.Count + 1}", Values = Enumerable.Repeat(0.0, categories.Count).ToList() }));
        Tool("Remove last category", () => { if (categories.Count > 1) { categories.RemoveAt(categories.Count - 1); foreach (var s in series) s.Values.RemoveAt(s.Values.Count - 1); } });
        Tool("Remove last series", () => { if (series.Count > 1) series.RemoveAt(series.Count - 1); });
        root.Children.Add(tools);

        var format = new TextBox { Text = chart.ValueFormat };
        root.Children.Add(HawkDialog.Field("Number format", format, "For example {0:0.#} for one decimal, ${0:N0} for dollars, {0:0%} for percent."));
        var values = HawkDialog.Check("Show values", chart.ShowValues);
        var legend = HawkDialog.Check("Show legend", chart.ShowLegend);
        var grid = HawkDialog.Check("Show gridlines", chart.ShowGridlines);
        var highlight = HawkDialog.Check("Highlight the biggest value (one series)", chart.HighlightMax);
        foreach (var c in new[] { values, legend, grid, highlight }) root.Children.Add(c);
        root.Children.Add(error);

        if (!HawkDialog.Form("Edit chart data", null, root, "Done", Ic.Chart, Read)) return false;
        chart.Chart = kinds[type.SelectedIndex];
        chart.Categories = categories;
        chart.Series = series;
        chart.ValueFormat = string.IsNullOrWhiteSpace(format.Text) ? "{0:0.##}" : format.Text;
        chart.ShowValues = values.IsChecked == true;
        chart.ShowLegend = legend.IsChecked == true;
        chart.ShowGridlines = grid.IsChecked == true;
        chart.HighlightMax = highlight.IsChecked == true;
        return true;
    }
}
