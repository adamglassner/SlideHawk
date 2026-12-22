using SlideHawk.Models;

namespace SlideHawk.Services;

/// <summary>Changes to whole slides, shared by the Slides view, the thumbnails and the Slide Sorter. Each one is a
/// single undo step.</summary>
public static class SlideOps
{
    /// <summary>Adds a slide after <paramref name="after"/> (or at the end). With no layout given it picks the usual
    /// next one: Title and content after a title slide, otherwise the same layout as the slide before.</summary>
    public static Slide NewSlide(DocumentSession doc, Slide? after, SlideLayout? layout = null)
    {
        var p = doc.Pres;
        var l = layout ?? (after == null ? (p.Slides.Count == 0 ? SlideLayout.Title : SlideLayout.Content)
            : after.Layout is SlideLayout.Title or SlideLayout.Section or SlideLayout.Closing or SlideLayout.Quote or SlideLayout.BigNumber ? SlideLayout.Content : after.Layout);
        var s = SlideFactory.Create(l, p);
        if (after != null) { s.Transition = after.Transition; s.TransitionDuration = after.TransitionDuration; }
        int index = after == null ? p.Slides.Count : p.Slides.IndexOf(after) + 1;
        p.Slides.Insert(Math.Clamp(index, 0, p.Slides.Count), s);
        doc.Commit();
        return s;
    }

    public static List<Slide> Duplicate(DocumentSession doc, IReadOnlyCollection<Slide> slides)
    {
        var p = doc.Pres;
        var ordered = slides.OrderBy(s => p.Slides.IndexOf(s)).ToList();
        if (ordered.Count == 0) return [];
        int insertAt = p.Slides.IndexOf(ordered[^1]) + 1;
        var copies = ordered.Select(s => { var c = SlideFactory.CloneSlide(s); c.SectionName = null; return c; }).ToList();
        p.Slides.InsertRange(insertAt, copies);
        doc.Commit();
        return copies;
    }

    /// <summary>Deletes slides (a presentation always keeps at least one). Returns the slide to show next.</summary>
    public static Slide Delete(DocumentSession doc, IReadOnlyCollection<Slide> slides)
    {
        var p = doc.Pres;
        var gone = slides.Where(p.Slides.Contains).ToList();
        if (gone.Count == 0) return p.Slides[0];
        int first = gone.Min(s => p.Slides.IndexOf(s));
        foreach (var s in gone)
        {
            // A deleted section start hands its section on to the next slide
            int i = p.Slides.IndexOf(s);
            if (s.SectionName != null && i + 1 < p.Slides.Count && !gone.Contains(p.Slides[i + 1]) && p.Slides[i + 1].SectionName == null)
                p.Slides[i + 1].SectionName = s.SectionName;
            p.Slides.Remove(s);
        }
        if (p.Slides.Count == 0) p.Slides.Add(SlideFactory.Create(SlideLayout.Title, p));
        doc.Commit();
        return p.Slides[Math.Clamp(first, 0, p.Slides.Count - 1)];
    }

    /// <summary>Moves slides so the first of them lands at <paramref name="index"/> (counted before the move).</summary>
    public static void Move(DocumentSession doc, IReadOnlyCollection<Slide> slides, int index)
    {
        var p = doc.Pres;
        var moving = slides.OrderBy(s => p.Slides.IndexOf(s)).Where(p.Slides.Contains).ToList();
        if (moving.Count == 0) return;
        int before = moving.Count(s => p.Slides.IndexOf(s) < index);
        foreach (var s in moving) p.Slides.Remove(s);
        int at = Math.Clamp(index - before, 0, p.Slides.Count);
        p.Slides.InsertRange(at, moving);
        doc.Commit();
    }

    public static void SetHidden(DocumentSession doc, IReadOnlyCollection<Slide> slides, bool? hidden = null)
    {
        bool value = hidden ?? !slides.All(s => s.Hidden);
        foreach (var s in slides) s.Hidden = value;
        doc.Commit();
    }

    public static void ChangeLayout(DocumentSession doc, IReadOnlyCollection<Slide> slides, SlideLayout layout)
    {
        foreach (var s in slides) SlideFactory.ChangeLayout(s, layout, doc.Pres);
        doc.Commit();
    }

    /// <summary>Puts a slide's placeholders back where its layout has them (keeps their text).</summary>
    public static void Reset(DocumentSession doc, IReadOnlyCollection<Slide> slides)
    {
        foreach (var s in slides) SlideFactory.ChangeLayout(s, s.Layout, doc.Pres);
        doc.Commit();
    }

    public static void AddSection(DocumentSession doc, Slide start, string name)
    {
        var p = doc.Pres;
        // The slides before the first named section need a section too.
        if (!p.HasSections && start.Index > 0) p.Slides[0].SectionName = "Default section";
        start.SectionName = name;
        doc.Commit();
    }

    public static void RenameSection(DocumentSession doc, string oldName, string newName)
    {
        foreach (var s in doc.Pres.Slides.Where(s => s.SectionName == oldName)) s.SectionName = newName;
        doc.Commit();
    }

    /// <summary>Removes a section (its slides join the section before).</summary>
    public static void RemoveSection(DocumentSession doc, string name)
    {
        var p = doc.Pres;
        foreach (var s in p.Slides.Where(s => s.SectionName == name)) s.SectionName = null;
        // If only the automatic first section is left, drop it too.
        var named = p.Slides.Where(s => s.SectionName != null).ToList();
        if (named.Count == 1 && named[0].Index == 0 && named[0].SectionName == "Default section") named[0].SectionName = null;
        doc.Commit();
    }

    /// <summary>Moves a whole section up (-1) or down (+1) past its neighbour.</summary>
    public static void MoveSection(DocumentSession doc, string name, int direction)
    {
        var p = doc.Pres.Renumber();
        var groups = p.Sections.Select(g => g.ToList()).ToList();
        int i = groups.FindIndex(g => g[0].Section == name);
        int j = i + direction;
        if (i < 0 || j < 0 || j >= groups.Count) return;
        (groups[i], groups[j]) = (groups[j], groups[i]);
        p.Slides = groups.SelectMany(g => g).ToList();
        doc.Commit();
    }

    public static void SetTransition(DocumentSession doc, IEnumerable<Slide> slides, TransitionKind? kind = null, double? duration = null, double? after = null, bool clearAfter = false, bool? onClick = null)
    {
        foreach (var s in slides)
        {
            if (kind is TransitionKind k) s.Transition = k;
            if (duration is double d) s.TransitionDuration = d;
            if (after is double a) s.AdvanceAfter = a;
            if (clearAfter) s.AdvanceAfter = null;
            if (onClick is bool c) s.AdvanceOnClick = c;
        }
        doc.Commit();
    }

    /// <summary>Applies a theme. Slides keep their own colors where they set fixed ones; everything that uses theme
    /// colors and fonts follows the new theme.</summary>
    public static void ApplyTheme(DocumentSession doc, DeckTheme theme)
    {
        doc.Pres.Theme = theme.Clone();
        doc.Commit();
    }

    /// <summary>Changes the slide size, scaling everything on the slides to match (keeps the proportions).</summary>
    public static void SetSlideSize(DocumentSession doc, double width, double height)
    {
        var p = doc.Pres;
        if (Math.Abs(p.Width - width) < 0.5 && Math.Abs(p.Height - height) < 0.5) return;
        double sx = width / p.Width, sy = height / p.Height;
        double s = Math.Min(sx, sy);
        // Fit: scale uniformly and center, like PowerPoint's "Ensure fit"
        double ox = (width - p.Width * s) / 2, oy = (height - p.Height * s) / 2;
        foreach (var slide in p.Slides)
        {
            SlideFactory.Scale(slide.Elements, s, s);
            foreach (var e in slide.Elements) { e.X = Math.Round(e.X + ox, 1); e.Y = Math.Round(e.Y + oy, 1); }
        }
        p.Width = width;
        p.Height = height;
        doc.Commit();
    }
}
