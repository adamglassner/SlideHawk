using SlideHawk.Models;

namespace SlideHawk.Services;

/// <summary>A slide's text as an outline: its title, and its bullets with their indent levels.</summary>
public static class OutlineOps
{
    /// <summary>The text box the outline edits as the slide's body: the body placeholder, or the first other text with words in it.</summary>
    public static TextFrame? Body(Slide s) =>
        s.Elements.OfType<TextFrame>().FirstOrDefault(t => t.Role == "body" && t is not ShapeElement)
        ?? s.Elements.OfType<TextFrame>().FirstOrDefault(t => t.Role is "subtitle" && t.HasText)
        ?? s.Elements.OfType<TextFrame>().FirstOrDefault(t => t.Role is "" && t is not ShapeElement && t.HasText);

    /// <summary>Body lines, each starting with one tab per indent level.</summary>
    public static string BodyText(Slide s)
    {
        var body = Body(s);
        if (body == null) return "";
        return string.Join("\n", body.Paragraphs.Select(p => new string('\t', Math.Clamp(p.Level, 0, 4)) + string.Concat(p.Runs.Select(r => r.Text))));
    }

    public static void SetTitle(Slide s, string title)
    {
        if (s.TitleElement is TextFrame t) t.SetText(title.Replace("\n", " ").Trim());
        else if (title.Trim().Length > 0)
        {
            var p = s.Presentation;
            var ph = SlideFactory.Placeholders(SlideLayout.TitleOnly, p.Width, p.Height).OfType<TextFrame>().FirstOrDefault(e => e.Role == "title");
            if (ph == null) return;
            ph.SetText(title.Trim());
            s.Elements.Add(ph);
        }
    }

    /// <summary>Sets the body from tab-indented lines, keeping the first paragraph's look.</summary>
    public static void SetBody(Slide s, string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        while (lines.Count > 0 && lines[^1].Trim().Length == 0) lines.RemoveAt(lines.Count - 1);
        var body = Body(s);
        if (body == null)
        {
            if (lines.Count == 0) return;
            if (s.Layout is SlideLayout.Title or SlideLayout.TitleOnly or SlideLayout.Blank or SlideLayout.Section)
                SlideFactory.ChangeLayout(s, SlideLayout.Content, s.Presentation);
            body = Body(s);
            if (body == null) return;
        }
        var templatePara = body.Paragraphs.FirstOrDefault()?.Clone() ?? new TextPara { Bullet = body.Role == "body" ? BulletKind.Bullet : BulletKind.None };
        var templateRun = templatePara.Runs.FirstOrDefault()?.Clone() ?? new TextRun();
        templatePara.Runs.Clear();
        body.Paragraphs = lines.Select(line =>
        {
            int level = 0;
            while (level < line.Length && line[level] == '\t') level++;
            var p = templatePara.Clone();
            p.Level = Math.Min(4, level);
            var r = templateRun.Clone();
            r.Text = line[level..].TrimEnd();
            p.Runs.Add(r);
            return p;
        }).ToList();
    }

    /// <summary>The whole presentation as plain text: titles at the left, bullets indented with tabs under them.</summary>
    public static string Export(Presentation p)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var s in p.Slides)
        {
            sb.AppendLine(string.IsNullOrWhiteSpace(s.Title) ? $"Slide {s.Number}" : s.Title.Replace("\n", " "));
            foreach (var line in BodyText(s).Split('\n'))
                if (line.Trim().Length > 0) sb.AppendLine("\t" + line);
        }
        return sb.ToString();
    }

    /// <summary>Slides from an outline: lines at the left start slides, indented lines (tabs, 2+ spaces, "-", "*",
    /// or Markdown "#"/"##") are their bullets. The first slide uses the Title layout when <paramref name="titleFirst"/>.</summary>
    public static List<Slide> Import(string text, Presentation p, bool titleFirst)
    {
        var slides = new List<Slide>();
        Slide? cur = null;
        var bullets = new List<string>();
        void Flush()
        {
            if (cur == null) return;
            if (bullets.Count > 0)
            {
                if (cur.Layout == SlideLayout.Title)
                {
                    if (cur.Elements.FirstOrDefault(e => e.Role == "subtitle") is TextFrame sub) sub.SetText(string.Join(" ", bullets.Select(b => b.Trim())));
                }
                else SetBody(cur, string.Join("\n", bullets));
            }
            slides.Add(cur);
            bullets.Clear();
        }
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            if (raw.Trim().Length == 0) continue;
            var line = raw.Replace("    ", "\t").Replace("  ", "\t");
            int indent = 0;
            while (indent < line.Length && line[indent] == '\t') indent++;
            var rest = line[indent..].Trim();
            bool heading = rest.StartsWith("# ") || rest.StartsWith("## ");
            bool listItem = rest.StartsWith("- ") || rest.StartsWith("* ") || rest.StartsWith("• ");
            if (heading) rest = rest.TrimStart('#').Trim();
            if (listItem) { rest = rest[2..].Trim(); if (indent == 0) indent = 1; }
            if (indent == 0 || heading || cur == null)
            {
                Flush();
                var layout = titleFirst && slides.Count == 0 ? SlideLayout.Title : SlideLayout.Content;
                cur = SlideFactory.Create(layout, p);
                SetTitleOnNew(cur, rest);
            }
            else bullets.Add(new string('\t', Math.Max(0, indent - 1)) + rest);
        }
        Flush();
        return slides;
    }

    private static void SetTitleOnNew(Slide s, string title)
    {
        if (s.Elements.FirstOrDefault(e => e.Role == "title") is TextFrame t) t.SetText(title);
    }

    public static (int Slides, int Bullets, int Words) Count(Presentation p)
    {
        int bullets = 0, words = 0;
        foreach (var s in p.Slides)
        {
            words += Words(s.Title);
            foreach (var line in BodyText(s).Split('\n'))
                if (line.Trim().Length > 0) { bullets++; words += Words(line); }
        }
        return (p.Slides.Count, bullets, words);
    }

    private static int Words(string s) => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
}
