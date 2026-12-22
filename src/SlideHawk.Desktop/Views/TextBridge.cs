using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using SlideHawk.Models;

namespace SlideHawk.Views;

/// <summary>
/// Converts a text box's paragraphs to a FlowDocument for editing in a RichTextBox, and back. Bulleted and numbered
/// paragraphs become WPF lists, so Enter, Tab and the bullet buttons work the way they do in a word processor.
/// </summary>
public static class TextBridge
{
    public static FlowDocument ToDocument(TextFrame e, DeckTheme t)
    {
        var doc = new FlowDocument
        {
            PagePadding = new Thickness(0),
            FontFamily = SlideRenderer.Font(e.Font, t),
            FontSize = e.FontSize,
            Foreground = SlideRenderer.Paint(e.Color, t),
            FontWeight = e.Bold ? FontWeights.Bold : FontWeights.Normal,
            FontStyle = e.Italic ? FontStyles.Italic : FontStyles.Normal,
            TextAlignment = TextAlignment.Left,
        };
        List? list = null;
        BulletKind listKind = BulletKind.None;
        var paragraphs = e.Paragraphs.Count > 0 ? e.Paragraphs : new List<TextPara> { new() };
        foreach (var para in paragraphs)
        {
            double size = para.Runs.Select(r => r.Size ?? e.FontSize).DefaultIfEmpty(e.FontSize).Max();
            var p = new Paragraph
            {
                Margin = new Thickness(para.Bullet == BulletKind.None ? para.Level * size * 1.3 : 0, 0, 0, para.SpaceAfter * size),
                LineHeight = size * para.LineSpacing,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                TextAlignment = para.Align switch { TextAlign.Center => TextAlignment.Center, TextAlign.Right => TextAlignment.Right, TextAlign.Justify => TextAlignment.Justify, _ => TextAlignment.Left },
                Tag = para,
            };
            foreach (var r in para.Runs)
            {
                var run = new Run(r.Text);
                if (r.Size is double s) run.FontSize = s;
                if (r.Bold) run.FontWeight = FontWeights.Bold;
                if (r.Italic) run.FontStyle = FontStyles.Italic;
                if (r.Font != null) run.FontFamily = SlideRenderer.Font(r.Font, t);
                if (r.Color != null) run.Foreground = SlideRenderer.Paint(r.Color, t);
                var deco = new TextDecorationCollection();
                if (r.Underline) deco.Add(TextDecorations.Underline);
                if (r.Strike) deco.Add(TextDecorations.Strikethrough);
                if (deco.Count > 0) run.TextDecorations = deco;
                p.Inlines.Add(run);
            }
            if (para.Bullet == BulletKind.None)
            {
                list = null;
                doc.Blocks.Add(p);
                continue;
            }
            if (list == null || listKind != para.Bullet)
            {
                list = NewList(para.Bullet, size);
                listKind = para.Bullet;
                doc.Blocks.Add(list);
            }
            // Deeper levels nest lists inside the last item
            List target = list;
            for (int l = 0; l < para.Level; l++)
            {
                var last = target.ListItems.LastListItem;
                if (last == null) break;
                if (last.Blocks.LastBlock is List nested) target = nested;
                else { var n = NewList(para.Bullet, size); last.Blocks.Add(n); target = n; }
            }
            target.ListItems.Add(new ListItem(p));
        }
        return doc;
    }

    private static List NewList(BulletKind kind, double size) => new()
    {
        MarkerStyle = kind == BulletKind.Number ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
        Margin = new Thickness(0),
        Padding = new Thickness(size * 1.3, 0, 0, 0),
    };

    /// <summary>Reads the edited document back into paragraphs. Formatting the user changed becomes per-run
    /// formatting; the rest keeps following the text box (and so the theme).</summary>
    public static List<TextPara> FromDocument(FlowDocument doc, TextFrame e, DeckTheme t)
    {
        var result = new List<TextPara>();
        var baseColor = SlideRenderer.C(e.Color, t);
        var baseFont = SlideRenderer.Font(e.Font, t).Source;
        void ReadBlocks(BlockCollection blocks, BulletKind bullet, int level)
        {
            foreach (var block in blocks)
            {
                switch (block)
                {
                    case Paragraph p:
                        result.AddRange(ReadParagraph(p, bullet, bullet == BulletKind.None ? Math.Clamp((int)Math.Round(p.Margin.Left / Math.Max(1, e.FontSize * 1.3)), 0, 4) : level));
                        break;
                    case List list:
                        var kind = list.MarkerStyle is TextMarkerStyle.Decimal or TextMarkerStyle.LowerLatin or TextMarkerStyle.UpperLatin or TextMarkerStyle.LowerRoman or TextMarkerStyle.UpperRoman ? BulletKind.Number : BulletKind.Bullet;
                        int depth = bullet == BulletKind.None ? 0 : level + 1;
                        foreach (var item in list.ListItems) ReadBlocks(item.Blocks, kind, Math.Min(4, depth));
                        break;
                    case Section sec:
                        ReadBlocks(sec.Blocks, bullet, level);
                        break;
                }
            }
        }

        List<TextPara> ReadParagraph(Paragraph p, BulletKind bullet, int level)
        {
            var paras = new List<TextPara>();
            var template = p.Tag as TextPara;
            TextPara NewPara() => new()
            {
                Bullet = bullet,
                Level = level,
                Align = p.TextAlignment switch { TextAlignment.Center => TextAlign.Center, TextAlignment.Right => TextAlign.Right, TextAlignment.Justify => TextAlign.Justify, _ => TextAlign.Left },
                LineSpacing = template?.LineSpacing ?? 1.2,
                SpaceAfter = template?.SpaceAfter ?? (bullet == BulletKind.None ? 0.2 : 0.35),
            };
            var current = NewPara();
            paras.Add(current);
            foreach (var run in Runs(p.Inlines))
            {
                if (run is null) { current = NewPara(); paras.Add(current); continue; } // line break
                var r = new TextRun { Text = run.Text };
                if (Math.Abs(run.FontSize - e.FontSize) > 0.05) r.Size = Math.Round(run.FontSize, 2);
                r.Bold = run.FontWeight.ToOpenTypeWeight() >= 600;
                r.Italic = run.FontStyle == FontStyles.Italic || run.FontStyle == FontStyles.Oblique;
                var deco = Decorations(run);
                r.Underline = deco.Any(d => d.Location == TextDecorationLocation.Underline);
                r.Strike = deco.Any(d => d.Location == TextDecorationLocation.Strikethrough);
                if (run.Foreground is SolidColorBrush b && b.Color != baseColor) r.Color = ColorTokens.Hex(b.Color);
                if (run.FontFamily.Source != baseFont) r.Font = run.FontFamily.Source;
                var last = current.Runs.LastOrDefault();
                if (last != null && last.SameStyle(r)) last.Text += r.Text;
                else current.Runs.Add(r);
            }
            return paras;
        }

        ReadBlocks(doc.Blocks, BulletKind.None, 0);
        // Trailing empty paragraph that RichTextBox keeps is dropped only when it's the sole extra
        if (result.Count == 0) result.Add(new TextPara());
        return result;
    }

    /// <summary>Every run in order; null marks a line break.</summary>
    private static IEnumerable<Run?> Runs(InlineCollection inlines)
    {
        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case Run r: yield return r; break;
                case LineBreak: yield return null; break;
                case Span span:
                    foreach (var inner in Runs(span.Inlines)) yield return inner;
                    break;
            }
        }
    }

    private static List<TextDecoration> Decorations(Inline inline)
    {
        var list = new List<TextDecoration>();
        DependencyObject? d = inline;
        while (d is Inline i)
        {
            if (i.TextDecorations != null) list.AddRange(i.TextDecorations);
            d = i.Parent;
        }
        if (d is Paragraph p && p.TextDecorations != null) list.AddRange(p.TextDecorations);
        return list;
    }

    /// <summary>The whole text of a document as plain lines.</summary>
    public static string PlainText(FlowDocument doc) => new TextRange(doc.ContentStart, doc.ContentEnd).Text.TrimEnd('\r', '\n');
}
