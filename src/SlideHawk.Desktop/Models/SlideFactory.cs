namespace SlideHawk.Models;

/// <summary>
/// Builds slides from layouts: each layout places its placeholders (title, text, chart, picture…) at fixed spots,
/// scaled to the presentation's slide size. Also has small builders the sample decks use.
/// </summary>
public static class SlideFactory
{
    public static readonly SlideLayout[] Layouts =
    [
        SlideLayout.Title, SlideLayout.Content, SlideLayout.Section, SlideLayout.TwoColumn, SlideLayout.Comparison,
        SlideLayout.TitleOnly, SlideLayout.Blank, SlideLayout.Agenda, SlideLayout.Picture, SlideLayout.Chart,
        SlideLayout.BigNumber, SlideLayout.Quote, SlideLayout.Closing,
    ];

    public static string LayoutName(SlideLayout l) => l switch
    {
        SlideLayout.Title => "Title slide",
        SlideLayout.Agenda => "Agenda",
        SlideLayout.Content => "Title and content",
        SlideLayout.TwoColumn => "Two content",
        SlideLayout.Comparison => "Comparison",
        SlideLayout.Section => "Section header",
        SlideLayout.BigNumber => "Big number",
        SlideLayout.Chart => "Title and chart",
        SlideLayout.Picture => "Picture with caption",
        SlideLayout.Quote => "Quote",
        SlideLayout.TitleOnly => "Title only",
        SlideLayout.Blank => "Blank",
        _ => "Closing",
    };

    /// <summary>True for layouts drawn with the theme's bigger "hero" decoration.</summary>
    public static bool IsHero(SlideLayout l) => l is SlideLayout.Title or SlideLayout.Section or SlideLayout.Closing or SlideLayout.Quote;

    /// <summary>A new slide with the layout's empty placeholders.</summary>
    public static Slide Create(SlideLayout layout, Presentation p)
    {
        var s = new Slide { Layout = layout, Transition = TransitionKind.Fade };
        s.Elements = Placeholders(layout, p.Width, p.Height);
        return s;
    }

    /// <summary>Changes a slide's layout: text from the old placeholders moves into the new ones with the same role;
    /// everything you added yourself stays where it is.</summary>
    public static void ChangeLayout(Slide slide, SlideLayout layout, Presentation p)
    {
        var old = slide.Elements.Where(e => e.Role != "" && e.Role != "deco").GroupBy(e => e.Role).ToDictionary(g => g.Key, g => g.First());
        var keep = slide.Elements.Where(e => e.Role == "").ToList();
        var fresh = Placeholders(layout, p.Width, p.Height);
        foreach (var e in fresh)
        {
            if (!old.TryGetValue(e.Role, out var was)) continue;
            if (e is TextFrame te && was is TextFrame wt && wt.HasText)
            {
                // keep the words and their run formatting, use the new layout's size and alignment
                var align = te.Paragraphs.FirstOrDefault()?.Align ?? TextAlign.Left;
                var bullet = te.Paragraphs.FirstOrDefault()?.Bullet ?? BulletKind.None;
                te.Paragraphs = wt.Paragraphs.Select(x => x.Clone()).ToList();
                foreach (var para in te.Paragraphs) { para.Align = align; if (e.Role is "body" or "body2") para.Bullet = para.Bullet == BulletKind.None && bullet != BulletKind.None ? bullet : para.Bullet; }
            }
            else if (e is ChartElement ce && was is ChartElement wc) { ce.Chart = wc.Chart; ce.Categories = wc.Categories; ce.Series = wc.Series; ce.ValueFormat = wc.ValueFormat; ce.ShowLegend = wc.ShowLegend; ce.ShowValues = wc.ShowValues; }
            else if (e is PictureElement pe && was is PictureElement wp) { pe.MediaId = wp.MediaId; pe.Illustration = wp.Illustration; pe.AltText = wp.AltText; }
        }
        // Old placeholders with content but no matching role in the new layout are kept as ordinary items.
        foreach (var (role, e) in old)
        {
            if (fresh.Any(f => f.Role == role)) continue;
            bool hasContent = e is TextFrame t ? t.HasText : e is ChartElement || e is PictureElement { MediaId: not null } || e is PictureElement { Illustration: not PictureKind.None } || e is TableElement;
            if (hasContent) { e.Role = ""; keep.Add(e); }
        }
        slide.Layout = layout;
        slide.Elements = [.. fresh, .. keep];
    }

    /// <summary>The placeholders for a layout at 1280 × 720, scaled to the slide size.</summary>
    public static List<SlideElement> Placeholders(SlideLayout layout, double width = 1280, double height = 720)
    {
        var list = new List<SlideElement>();
        const double M = 96;
        switch (layout)
        {
            case SlideLayout.Title:
                list.Add(Text("title", 116, 180, 940, 260, 88, title: true, anchor: TextAnchor.Bottom));
                list.Add(Rule(118, 462, 120, 9));
                list.Add(Text("subtitle", 116, 492, 940, 110, 34, color: "muted"));
                break;
            case SlideLayout.Content:
                AddHeading(list);
                list.Add(Text("body", M + 6, 214, 1060, 440, 31, bullet: BulletKind.Bullet));
                break;
            case SlideLayout.Agenda:
                AddHeading(list);
                list.Add(Text("body", M + 6, 214, 1060, 440, 32, bullet: BulletKind.Number));
                break;
            case SlideLayout.TwoColumn:
            case SlideLayout.Comparison:
                AddHeading(list);
                if (layout == SlideLayout.Comparison)
                {
                    list.Add(Card(M, 214, 526, 436, "accent"));
                    list.Add(Card(658, 214, 526, 436, "accent2"));
                    list.Add(Text("heading", M + 40, 240, 450, 56, 34, title: true, color: "accent"));
                    list.Add(Text("heading2", 698, 240, 450, 56, 34, title: true, color: "accent2"));
                    list.Add(Text("body", M + 40, 306, 456, 330, 27, bullet: BulletKind.Bullet, spaceAfter: 0.25));
                    list.Add(Text("body2", 698, 306, 456, 330, 27, bullet: BulletKind.Bullet, spaceAfter: 0.25));
                }
                else
                {
                    list.Add(Text("body", M + 6, 214, 520, 440, 29, bullet: BulletKind.Bullet));
                    list.Add(Text("body2", 664, 214, 520, 440, 29, bullet: BulletKind.Bullet));
                }
                break;
            case SlideLayout.Section:
                list.Add(Text("kicker", 116, 120, 700, 190, 150, title: true, color: "accent", anchor: TextAnchor.Bottom, autoFit: false));
                list.Add(Text("title", 116, 318, 1000, 110, 78, title: true));
                list.Add(Text("subtitle", 116, 436, 1000, 90, 32, color: "muted"));
                break;
            case SlideLayout.BigNumber:
                list.Add(Text("big", M, 90, 1088, 260, 230, title: true, color: "accent", align: TextAlign.Center, anchor: TextAnchor.Bottom, lineSpacing: 1.0));
                list.Add(Text("title", M, 350, 1088, 74, 48, title: true, align: TextAlign.Center));
                list.Add(Rule(580, 446, 120, 8, "accent2"));
                list.Add(Text("subtitle", 196, 474, 888, 100, 28, color: "muted", align: TextAlign.Center));
                break;
            case SlideLayout.Chart:
                AddHeading(list);
                list.Add(Text("subtitle", M, 194, 1000, 44, 24, color: "muted"));
                list.Add(new ChartElement { Role = "chart", X = M, Y = 250, W = 1088, H = 410, Chart = ChartKind.Column, Categories = ["A", "B", "C", "D"], Series = [new ChartSeries { Name = "Series 1", Values = [3, 5, 4, 7] }] });
                break;
            case SlideLayout.Picture:
                list.Add(new PictureElement { Role = "picture", X = 56, Y = 56, W = 504, H = 608, CornerRadius = 28, Shadow = true });
                list.Add(Text("title", 630, 150, 560, 170, 56, title: true, anchor: TextAnchor.Bottom));
                list.Add(Rule(630, 340, 84, 7));
                list.Add(Text("body", 630, 380, 560, 290, 28, bullet: BulletKind.Bullet));
                break;
            case SlideLayout.Quote:
                list.Add(Text("deco", 150, 60, 220, 220, 220, title: true, color: "accent", autoFit: false, text: "\u201C", lineSpacing: 1.0));
                list.Add(Text("title", 156, 250, 968, 230, 56, title: true, italic: true, bold: true, anchor: TextAnchor.Middle));
                list.Add(Text("subtitle", 156, 490, 968, 64, 30, color: "accent2", bold: true));
                break;
            case SlideLayout.Closing:
                list.Add(Text("title", M, 200, 1088, 180, 110, title: true, align: TextAlign.Center, anchor: TextAnchor.Bottom));
                list.Add(Rule(570, 404, 140, 9));
                list.Add(Text("subtitle", 146, 436, 988, 120, 34, color: "muted", align: TextAlign.Center));
                break;
            case SlideLayout.TitleOnly:
                AddHeading(list);
                break;
            case SlideLayout.Blank:
                break;
        }
        if (Math.Abs(width - 1280) > 0.5 || Math.Abs(height - 720) > 0.5) Scale(list, width / 1280, height / 720);
        return list;
    }

    private static void AddHeading(List<SlideElement> list)
    {
        list.Add(Text("title", 96, 62, 1088, 100, 54, title: true, anchor: TextAnchor.Bottom));
        list.Add(Rule(96, 172, 84, 7));
    }

    /// <summary>Scales items (positions, sizes, font sizes by the smaller factor) when the slide size changes.</summary>
    public static void Scale(IEnumerable<SlideElement> items, double sx, double sy)
    {
        double sf = Math.Min(sx, sy);
        foreach (var e in items)
        {
            e.X *= sx; e.W *= sx; e.Y *= sy; e.H *= sy;
            if (e is TextFrame t)
            {
                t.FontSize *= sf;
                foreach (var p in t.Paragraphs) foreach (var r in p.Runs) if (r.Size is double s) r.Size = s * sf;
            }
            if (e is TableElement tb) tb.FontSize *= sf;
            if (e is ChartElement c) c.FontSize *= sf;
            if (e is PictureElement pic) pic.CornerRadius *= sf;
        }
    }

    // ----- Builders -----

    public static TextFrame Text(string role, double x, double y, double w, double h, double size, bool title = false, string color = "text",
        TextAlign align = TextAlign.Left, TextAnchor anchor = TextAnchor.Top, BulletKind bullet = BulletKind.None, bool italic = false, bool bold = false,
        bool autoFit = true, string text = "", double lineSpacing = 1.2, double spaceAfter = 0.35) => new()
    {
        Role = role, X = x, Y = y, W = w, H = h, FontSize = size, Font = title ? "title" : "body", Bold = title && !italic || bold, Italic = italic,
        Color = color, Anchor = anchor, AutoFit = autoFit, Padding = 6,
        Paragraphs = [new TextPara { Align = align, Bullet = bullet, LineSpacing = lineSpacing, SpaceAfter = bullet == BulletKind.None ? 0.2 : spaceAfter, Runs = [new TextRun { Text = text }] }],
    };

    /// <summary>The short accent bar under titles.</summary>
    public static ShapeElement Rule(double x, double y, double w, double h, string color = "accent") => new()
    {
        Role = "deco", Name = "Accent bar", Shape = ShapeKind.RoundRect, Adjust = 0.5, X = x, Y = y, W = w, H = h, Fill = color, Paragraphs = [],
    };

    /// <summary>A rounded card behind a column of text.</summary>
    public static ShapeElement Card(double x, double y, double w, double h, string accent) => new()
    {
        Role = "deco", Name = "Card", Shape = ShapeKind.RoundRect, Adjust = 0.06, X = x, Y = y, W = w, H = h, Fill = "surface", Opacity = 0.85, Line = accent, LineWidth = 0, Paragraphs = [],
    };

    /// <summary>Fills a slide's placeholders by role.</summary>
    public static Slide Fill(Slide s, string? title = null, string? subtitle = null, string[]? body = null, string[]? body2 = null,
        string? heading = null, string? heading2 = null, string? big = null, string? kicker = null)
    {
        void Set(string role, string? text, BulletKind? bullet = null)
        {
            if (text == null) return;
            if (s.Elements.FirstOrDefault(e => e.Role == role) is TextFrame t) t.SetText(text, bullet);
        }
        Set("title", title);
        Set("subtitle", subtitle);
        Set("heading", heading);
        Set("heading2", heading2);
        Set("big", big);
        Set("kicker", kicker);
        if (body != null) Set("body", string.Join("\n", body));
        if (body2 != null) Set("body2", string.Join("\n", body2));
        return s;
    }

    /// <summary>A plain text paragraph list from lines.</summary>
    public static List<TextPara> Paras(IEnumerable<string> lines, BulletKind bullet = BulletKind.None, TextAlign align = TextAlign.Left)
        => lines.Select(l => new TextPara { Align = align, Bullet = bullet, Runs = [new TextRun { Text = l }] }).ToList();

    /// <summary>A copy of an element with a new id (duplicate, paste).</summary>
    public static SlideElement CloneElement(SlideElement e)
    {
        var json = System.Text.Json.JsonSerializer.Serialize<SlideElement>(e, Services.DocJson.Options);
        var copy = System.Text.Json.JsonSerializer.Deserialize<SlideElement>(json, Services.DocJson.Options)!;
        copy.Id = Ids.New();
        copy.MorphKey = null;
        return copy;
    }

    public static Slide CloneSlide(Slide s)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(s, Services.DocJson.Options);
        var copy = System.Text.Json.JsonSerializer.Deserialize<Slide>(json, Services.DocJson.Options)!;
        copy.Id = Ids.New();
        var map = new Dictionary<string, string>();
        foreach (var e in copy.Elements)
        {
            e.MorphKey ??= e.Id;
            var id = Ids.New();
            map[e.Id] = id;
            e.Id = id;
        }
        foreach (var a in copy.Animations)
        {
            a.Id = Ids.New();
            if (map.TryGetValue(a.ElementId, out var n)) a.ElementId = n;
        }
        Animations.Prune(copy);
        return copy;
    }
}
