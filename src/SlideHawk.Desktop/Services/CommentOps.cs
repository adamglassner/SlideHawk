using SlideHawk.Models;

namespace SlideHawk.Services;

/// <summary>Adding, answering, resolving and deleting comments. Each is one undo step.</summary>
public static class CommentOps
{
    public static string Me => string.IsNullOrWhiteSpace(App.Settings.Author) ? Environment.UserName : App.Settings.Author;

    public static List<Comment> On(Presentation p, Slide s, bool includeResolved = true) =>
        p.Comments.Where(c => c.SlideId == s.Id && (includeResolved || !c.Resolved)).OrderBy(c => c.Created).ToList();

    public static Comment Add(DocumentSession doc, Slide s, SlideElement? on, string text)
    {
        var c = new Comment { SlideId = s.Id, ElementId = on?.Id, Author = Me, Text = text.Trim() };
        doc.Pres.Comments.Add(c);
        doc.Commit(s.Id);
        return c;
    }

    public static void Reply(DocumentSession doc, Comment c, string text)
    {
        c.Replies.Add(new CommentReply { Author = Me, Text = text.Trim() });
        c.Resolved = false;
        doc.Commit(c.SlideId);
    }

    public static void SetResolved(DocumentSession doc, Comment c, bool resolved)
    {
        c.Resolved = resolved;
        doc.Commit(c.SlideId);
    }

    public static void Edit(DocumentSession doc, Comment c, string text)
    {
        c.Text = text.Trim();
        doc.Commit(c.SlideId);
    }

    public static void Delete(DocumentSession doc, Comment c)
    {
        if (doc.Pres.Comments.Remove(c)) doc.Commit(c.SlideId);
    }

    public static int DeleteAll(DocumentSession doc, Slide? only = null)
    {
        int n = doc.Pres.Comments.RemoveAll(c => only == null || c.SlideId == only.Id);
        if (n > 0) doc.Commit(only?.Id);
        return n;
    }

    /// <summary>The next (or previous) slide after <paramref name="from"/> with an open comment, wrapping around.</summary>
    public static Slide? NextWithComments(Presentation p, Slide from, int direction)
    {
        var withComments = p.Comments.Where(c => !c.Resolved).Select(c => c.SlideId).ToHashSet();
        int n = p.Slides.Count, i = p.Slides.IndexOf(from);
        for (int k = 1; k <= n; k++)
        {
            var s = p.Slides[((i + direction * k) % n + n) % n];
            if (withComments.Contains(s.Id)) return s;
        }
        return null;
    }

    public static string Ago(DateTime when)
    {
        var d = DateTime.Now - when;
        if (d.TotalMinutes < 1) return "just now";
        if (d.TotalHours < 1) return $"{(int)d.TotalMinutes} min ago";
        if (when.Date == DateTime.Today) return when.ToString("h:mm tt");
        if (when.Date == DateTime.Today.AddDays(-1)) return "yesterday " + when.ToString("h:mm tt");
        return when.ToString("MMM d, h:mm tt");
    }

    public static string Initials(string name)
    {
        var parts = name.Split([' ', '.', '_'], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? "?" : parts.Length == 1 ? parts[0][..1].ToUpperInvariant() : (parts[0][..1] + parts[^1][..1]).ToUpperInvariant();
    }
}
