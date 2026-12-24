namespace SlideHawk.Models;

/// <summary>A comment on a slide (optionally pinned to one thing on it), with replies.</summary>
public sealed class Comment
{
    public string Id { get; set; } = Ids.New();
    public string SlideId { get; set; } = "";
    /// <summary>The element it's pinned to, or null for the slide as a whole.</summary>
    public string? ElementId { get; set; }
    public string Author { get; set; } = "";
    public string Text { get; set; } = "";
    public DateTime Created { get; set; } = DateTime.Now;
    public bool Resolved { get; set; }
    public List<CommentReply> Replies { get; set; } = [];

    public DateTime LastActivity => Replies.Count > 0 ? Replies.Max(r => r.Created) : Created;
}

public sealed class CommentReply
{
    public string Author { get; set; } = "";
    public string Text { get; set; } = "";
    public DateTime Created { get; set; } = DateTime.Now;
}

/// <summary>Slide numbers, the date and a footer line along the bottom of every slide (Insert › Header &amp; footer).</summary>
public sealed class FooterSettings
{
    public bool SlideNumber { get; set; }
    public bool Date { get; set; }
    /// <summary>Use today's date when shown (otherwise <see cref="FixedDate"/>).</summary>
    public bool DateUpdates { get; set; } = true;
    public string FixedDate { get; set; } = "";
    public string DateFormat { get; set; } = "MMMM d, yyyy";
    public bool ShowFooter { get; set; }
    public string Text { get; set; } = "";
    /// <summary>Leave them off title slides.</summary>
    public bool SkipTitleSlides { get; set; } = true;

    public bool Any => SlideNumber || Date || ShowFooter && Text.Length > 0;
    public FooterSettings Clone() => (FooterSettings)MemberwiseClone();
}

/// <summary>Where a link on a slide goes: a web address, an email, a file, or another slide.</summary>
public static class Links
{
    public const string Next = "slide:next", Previous = "slide:previous", First = "slide:first", Last = "slide:last", End = "slide:end";

    public static bool IsSlideLink(string? link) => link?.StartsWith("slide:") == true;

    public static string Describe(string? link, Presentation p)
    {
        if (string.IsNullOrEmpty(link)) return "";
        return link switch
        {
            Next => "Next slide",
            Previous => "Previous slide",
            First => "First slide",
            Last => "Last slide",
            End => "End the show",
            _ when link.StartsWith("slide:") => p.Slides.FirstOrDefault(s => s.Id == link[6..]) is Slide s ? $"Slide {s.Number}: {s.Label}" : "A deleted slide",
            _ when link.StartsWith("mailto:") => "Email " + link[7..],
            _ => link,
        };
    }
}
