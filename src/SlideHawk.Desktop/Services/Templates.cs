using System.IO;
using SlideHawk.Models;

namespace SlideHawk.Services;

/// <summary>A presentation to start from: a built-in one, or one the user saved.</summary>
public sealed class TemplateInfo
{
    public string Name { get; init; } = "";
    public string Category { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>Null for built-in templates.</summary>
    public string? Path { get; init; }
    public Func<Presentation> Make { get; init; } = () => new Presentation();
    public bool IsMine => Path != null;
}

/// <summary>Built-in templates and the user's own (saved as .slidehawk files in SlideHawk's Templates folder).</summary>
public static class Templates
{
    public static string Folder => System.IO.Path.Combine(AppSettings.Root, "Templates");

    public static List<TemplateInfo> BuiltIn()
    {
        var list = new List<TemplateInfo>
        {
            new() { Name = "Pitch deck", Category = "Business", Description = "Problem, solution, market, traction, team and the ask.", Make = Pitch },
            new() { Name = "Project status", Category = "Work", Description = "Where the project stands, what's at risk and what's next.", Make = Status },
            new() { Name = "Lesson", Category = "Education", Description = "Goals, key ideas, an activity and a recap for a class.", Make = Lesson },
            new() { Name = "Photo album", Category = "Personal", Description = "Big pictures with short captions, for trips and family events.", Make = Album },
            new() { Name = "Team meeting", Category = "Work", Description = "Agenda, wins, updates, decisions and action items.", Make = Meeting },
        };
        var samples = SampleDecks.Create();
        for (int i = 0; i < samples.Length; i++)
        {
            int index = i;
            list.Add(new() { Name = samples[i].Title, Category = "Sample · " + samples[i].Category, Description = samples[i].Description, Make = () => SampleDecks.Create()[index] });
        }
        return list;
    }

    public static List<TemplateInfo> Mine()
    {
        var list = new List<TemplateInfo>();
        if (!Directory.Exists(Folder)) return list;
        foreach (var f in Directory.GetFiles(Folder, "*" + PresentationFile.Extension).OrderBy(f => System.IO.Path.GetFileName(f)))
        {
            var path = f;
            string description = "";
            try { description = PresentationFile.Load(path).Description; } catch { }
            list.Add(new() { Name = System.IO.Path.GetFileNameWithoutExtension(f), Category = "My template", Description = description, Path = path, Make = () => PresentationFile.Load(path) });
        }
        return list;
    }

    /// <summary>A fresh, unsaved copy of a template: new ids, today's dates, "Presentation" as the title for built-in ones.</summary>
    public static Presentation NewFrom(TemplateInfo t)
    {
        var p = t.Make();
        var copy = DocJson.Deserialize(DocJson.Serialize(p), p.Media);
        copy.Slides = copy.Slides.Select(SlideFactory.CloneSlide).ToList();
        copy.Created = copy.Edited = DateTime.Now;
        copy.Author = App.Settings.Author;
        return copy.Renumber();
    }

    /// <summary>Saves a presentation as one of the user's templates. Returns the file.</summary>
    public static string Save(Presentation p, string name)
    {
        Directory.CreateDirectory(Folder);
        var safe = string.Concat(name.Split(System.IO.Path.GetInvalidFileNameChars())).Trim();
        if (safe.Length == 0) safe = "Template";
        var path = System.IO.Path.Combine(Folder, safe + PresentationFile.Extension);
        PresentationFile.Save(p, path);
        return path;
    }

    public static void Delete(TemplateInfo t)
    {
        if (t.Path != null && File.Exists(t.Path)) File.Delete(t.Path);
    }

    // ----- Built-in templates -----

    private static Slide S(SlideLayout layout, string title = "", string? subtitle = null, string[]? bullets = null, string? leftTitle = null, string? rightTitle = null,
        string[]? right = null, string? big = null, string? kicker = null, PictureKind picture = PictureKind.None, string notes = "", TransitionKind transition = TransitionKind.Fade)
        => SampleDecks.S(layout, title, subtitle, bullets, leftTitle, rightTitle, right, big, kicker, picture: picture, notes: notes, transition: transition);

    private static Presentation Deck(string name, string category, DeckTheme theme, string description, Slide[] slides)
        => SampleDecks.Deck(name, category, App.Settings.Author, theme, 0, description, slides);

    private static Presentation Pitch() => Deck("Pitch deck", "Business", SampleDecks.Themes[0], "Problem, solution, market, traction, team and the ask.",
    [
        S(SlideLayout.Title, "Company name", "One sentence about what you do"),
        S(SlideLayout.Content, "The problem", bullets: ["Who has the problem", "How they deal with it today", "Why that isn't good enough"]),
        S(SlideLayout.Content, "Our solution", bullets: ["What it is, in plain words", "The one thing it does better than anything else", "How it works"]),
        S(SlideLayout.BigNumber, "people could use it", big: "12M", subtitle: "How big the market is, and where that number comes from"),
        S(SlideLayout.Comparison, "Why us", leftTitle: "Others", bullets: ["Slow", "Expensive", "Hard to set up"], rightTitle: "Us", right: ["Fast", "Free to start", "Ready in minutes"]),
        S(SlideLayout.Chart, "Traction", "Customers each month"),
        S(SlideLayout.Content, "The team", bullets: ["Name: role and what they've done before", "Name: role and what they've done before", "Name: role and what they've done before"]),
        S(SlideLayout.Closing, "The ask", "How much you're raising and what it pays for"),
    ]);

    private static Presentation Status() => Deck("Project status", "Work", SampleDecks.Themes[5], "Where the project stands, what's at risk and what's next.",
    [
        S(SlideLayout.Title, "Project name: status", "Week of …"),
        S(SlideLayout.BigNumber, "complete", big: "60%", subtitle: "On track for the launch date"),
        S(SlideLayout.Comparison, "This week", leftTitle: "Done", bullets: ["Finished item", "Finished item"], rightTitle: "Next", right: ["Coming up", "Coming up"]),
        S(SlideLayout.Content, "Risks and blockers", bullets: ["Risk: what could happen and what we're doing about it", "Blocker: what we need and from whom"]),
        S(SlideLayout.Agenda, "Milestones", bullets: ["Design done", "Beta", "Launch", "Review"]),
        S(SlideLayout.Closing, "Questions?", "Contact: your name"),
    ]);

    private static Presentation Lesson() => Deck("Lesson", "Education", SampleDecks.Themes[3], "Goals, key ideas, an activity and a recap for a class.",
    [
        S(SlideLayout.Title, "Lesson title", "Course · Lesson number"),
        S(SlideLayout.Agenda, "By the end of this lesson you can", bullets: ["Explain …", "Use …", "Compare …"]),
        S(SlideLayout.Section, "Key idea", "Introduce the main idea", kicker: "01"),
        S(SlideLayout.Content, "Key idea", bullets: ["A definition", "An example", "A common mistake"]),
        S(SlideLayout.Picture, "A picture that explains it", bullets: ["What to notice", "Why it matters"], picture: PictureKind.Mountains),
        S(SlideLayout.Quote, "A question for the class to discuss", "Talk with a partner for two minutes"),
        S(SlideLayout.Content, "Recap", bullets: ["The main idea in one line", "What's next"]),
        S(SlideLayout.Closing, "Homework", "What to read or do before next time"),
    ]);

    private static Presentation Album() => Deck("Photo album", "Personal", SampleDecks.Themes[1], "Big pictures with short captions, for trips and family events.",
    [
        S(SlideLayout.Title, "Our trip", "Month and year"),
        S(SlideLayout.Picture, "Day one", bullets: ["Where we went", "What we did"], picture: PictureKind.Lake),
        S(SlideLayout.Picture, "Day two", bullets: ["Where we went", "What we did"], picture: PictureKind.Mountains),
        S(SlideLayout.Picture, "Day three", bullets: ["Where we went", "What we did"], picture: PictureKind.City),
        S(SlideLayout.Closing, "Until next time", "Thanks for coming along"),
    ]);

    private static Presentation Meeting() => Deck("Team meeting", "Work", SampleDecks.Themes[4], "Agenda, wins, updates, decisions and action items.",
    [
        S(SlideLayout.Title, "Team meeting", "Date"),
        S(SlideLayout.Agenda, "Agenda", bullets: ["Wins", "Updates", "Decisions", "Action items"]),
        S(SlideLayout.Content, "Wins", bullets: ["Something that went well", "Someone to thank"]),
        S(SlideLayout.Comparison, "Updates", leftTitle: "Team A", bullets: ["Update"], rightTitle: "Team B", right: ["Update"]),
        S(SlideLayout.Content, "Decisions", bullets: ["What we decided and why"]),
        S(SlideLayout.Content, "Action items", bullets: ["Task · owner · due date", "Task · owner · due date"]),
    ]);
}
