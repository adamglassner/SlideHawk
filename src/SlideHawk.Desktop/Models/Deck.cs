namespace SlideHawk.Models;

/// <summary>The slide layouts SlideHawk can draw (Views/SlideRenderer.cs).</summary>
public enum SlideLayout { Title, Agenda, Content, TwoColumn, Section, BigNumber, Chart, Picture, Quote, Closing }

public enum TransitionKind { None, Fade, Push, Wipe, Zoom, Morph }

/// <summary>Background decoration drawn behind every slide of a theme.</summary>
public enum ThemeDecor { Orbs, Band, Stars, Corner }

/// <summary>The illustration a Picture slide draws (no image files needed).</summary>
public enum PictureKind { Mountains, Lake, Space, City }

/// <summary>A presentation theme: colors, fonts and decoration. Slides are drawn in their theme's colors whatever the app's light/dark mode.</summary>
public sealed class DeckTheme
{
    public required string Name { get; init; }
    public required string Background { get; init; }
    public required string Background2 { get; init; }
    /// <summary>Cards and chart tracks on the slide.</summary>
    public required string Surface { get; init; }
    public required string Text { get; init; }
    public required string Muted { get; init; }
    public required string Accent { get; init; }
    public required string Accent2 { get; init; }
    public string TitleFont { get; init; } = "Segoe UI Variable Display, Segoe UI";
    public string BodyFont { get; init; } = "Segoe UI";
    public ThemeDecor Decor { get; init; }
}

public sealed class Slide
{
    public SlideLayout Layout { get; init; }
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public string[] Bullets { get; init; } = [];
    /// <summary>Two-column slides: headings and the second list.</summary>
    public string LeftTitle { get; init; } = "";
    public string RightTitle { get; init; } = "";
    public string[] Right { get; init; } = [];
    /// <summary>Big-number slides: the number itself ("24", "$4.8M").</summary>
    public string Big { get; init; } = "";
    /// <summary>Section slides: "01", "02"…</summary>
    public string Kicker { get; init; } = "";
    public string[] ChartLabels { get; init; } = [];
    public double[] ChartValues { get; init; } = [];
    /// <summary>How chart values are written ("{0:0.#}k", "${0:N0}K").</summary>
    public string ValueFormat { get; init; } = "{0:0.##}";
    public PictureKind Picture { get; init; }
    public string Notes { get; init; } = "";
    public TransitionKind Transition { get; init; } = TransitionKind.Fade;

    // Filled in by the Deck
    public Deck Deck { get; internal set; } = null!;
    public int Number { get; internal set; }
    public string Section { get; internal set; } = "";
    public int Index => Number - 1;

    public string LayoutName => Layout switch
    {
        SlideLayout.Title => "Title slide",
        SlideLayout.Agenda => "Agenda",
        SlideLayout.Content => "Title and content",
        SlideLayout.TwoColumn => "Two content",
        SlideLayout.Section => "Section header",
        SlideLayout.BigNumber => "Big number",
        SlideLayout.Chart => "Title and chart",
        SlideLayout.Picture => "Picture with caption",
        SlideLayout.Quote => "Quote",
        _ => "Closing",
    };

    /// <summary>A one-line label for thumbnails, the outline and the presenter view.</summary>
    public string Label => Layout switch
    {
        SlideLayout.BigNumber => $"{Big} {Title}",
        SlideLayout.Quote => "Quote: " + Subtitle.TrimStart('—', ' '),
        _ => Title,
    };

    public Slide? Next => Number < Deck.Slides.Count ? Deck.Slides[Number] : null;
    public Slide? Previous => Number > 1 ? Deck.Slides[Number - 2] : null;
}

public sealed class Deck
{
    public required string Name { get; init; }
    public required string Category { get; init; }
    public required string Description { get; init; }
    public required string Author { get; init; }
    public required DeckTheme Theme { get; init; }
    public DateTime Edited { get; init; }
    public IReadOnlyList<Slide> Slides { get; }

    public Deck(IReadOnlyList<Slide> slides)
    {
        Slides = slides;
        string section = "Introduction";
        for (int i = 0; i < slides.Count; i++)
        {
            var s = slides[i];
            s.Deck = this;
            s.Number = i + 1;
            if (s.Layout == SlideLayout.Section) section = s.Title;
            else if (s.Layout == SlideLayout.Closing && i > 0) section = "Wrap-up";
            s.Section = section;
        }
    }

    public IEnumerable<IGrouping<string, Slide>> Sections => Slides.GroupBy(s => s.Section);

    /// <summary>About one minute per slide, the usual rule of thumb.</summary>
    public string Duration => $"about {Slides.Count} min";

    public string EditedText
    {
        get
        {
            int days = (DateTime.Today - Edited.Date).Days;
            return days switch { 0 => "Edited today", 1 => "Edited yesterday", < 7 => $"Edited {days} days ago", _ => $"Edited {Edited:MMM d}" };
        }
    }
}

/// <summary>The sample presentations the preview opens with.</summary>
public static class SampleDecks
{
    public static readonly DeckTheme Midnight = new()
    {
        Name = "Midnight", Background = "#0E1A2B", Background2 = "#18294A", Surface = "#1F3354",
        Text = "#FFFFFF", Muted = "#A9B8CC", Accent = "#4FC3F7", Accent2 = "#FF8A5C", Decor = ThemeDecor.Orbs,
    };

    public static readonly DeckTheme Meadow = new()
    {
        Name = "Meadow", Background = "#FBF6EC", Background2 = "#F1E8D4", Surface = "#EDE2C9",
        Text = "#2B2A22", Muted = "#6B675A", Accent = "#3E8E5E", Accent2 = "#E0A43A",
        TitleFont = "Georgia", BodyFont = "Segoe UI", Decor = ThemeDecor.Band,
    };

    public static readonly DeckTheme Nebula = new()
    {
        Name = "Nebula", Background = "#0B0820", Background2 = "#24124A", Surface = "#2C1F57",
        Text = "#FFFFFF", Muted = "#B7B0D6", Accent = "#B388FF", Accent2 = "#FFD166", Decor = ThemeDecor.Stars,
    };

    public static readonly DeckTheme Paper = new()
    {
        Name = "Paper", Background = "#FFFFFF", Background2 = "#F4F6FA", Surface = "#E9EEF6",
        Text = "#111827", Muted = "#6B7280", Accent = "#2563EB", Accent2 = "#F97316", Decor = ThemeDecor.Corner,
    };

    public static readonly DeckTheme Ember = new()
    {
        Name = "Ember", Background = "#2A120A", Background2 = "#5A220F", Surface = "#6B2E18",
        Text = "#FFF4EE", Muted = "#F0C3AE", Accent = "#FF8A5C", Accent2 = "#FFD166", Decor = ThemeDecor.Orbs,
    };

    public static readonly DeckTheme Slate = new()
    {
        Name = "Slate", Background = "#F3F4F1", Background2 = "#E4E7E1", Surface = "#D9DED6",
        Text = "#1E2A24", Muted = "#5C6B63", Accent = "#0E8577", Accent2 = "#C8471F",
        TitleFont = "Cambria, Georgia", Decor = ThemeDecor.Band,
    };

    /// <summary>Every built-in theme, for the Home gallery and the Design pane.</summary>
    public static readonly DeckTheme[] Themes = [Midnight, Meadow, Nebula, Paper, Ember, Slate];

    public static readonly Deck[] All =
    [
        new([
            new() { Layout = SlideLayout.Title, Title = "Bytehawk Studio 2027", Subtitle = "Roadmap and goals for the year ahead",
                Notes = "Welcome everyone. This is a quick tour of where Bytehawk Studio is today and where we're headed in 2027.", Transition = TransitionKind.Fade },
            new() { Layout = SlideLayout.Agenda, Title = "Today's agenda", Bullets = ["Where we are", "The Hawk suite", "Launcher and servers", "Goals for 2027", "Questions"],
                Notes = "Five parts, about ten minutes in all. Questions at the end, but jump in any time." },
            new() { Layout = SlideLayout.Section, Kicker = "01", Title = "Where we are", Subtitle = "A look back at 2026", Transition = TransitionKind.Push,
                Notes = "Start with what shipped this year." },
            new() { Layout = SlideLayout.BigNumber, Title = "apps in the launcher", Big = "24", Subtitle = "From a single app in the fall to two dozen by the end of the year",
                Notes = "The launcher started with GuardHawk. Every app since then installs and updates from the same place.", Transition = TransitionKind.Zoom },
            new() { Layout = SlideLayout.Chart, Title = "Downloads by quarter", Subtitle = "Sample numbers for this preview",
                ChartLabels = ["Q1", "Q2", "Q3", "Q4"], ChartValues = [1.2, 2.8, 4.1, 7.6], ValueFormat = "{0:0.0}k",
                Notes = "Every quarter beat the one before. Q4 nearly doubled Q3 once the launcher shipped." },
            new() { Layout = SlideLayout.Section, Kicker = "02", Title = "The Hawk suite", Subtitle = "Office and creative apps, in one family", Transition = TransitionKind.Push,
                Notes = "Next, the apps themselves." },
            new() { Layout = SlideLayout.TwoColumn, Title = "Office and creative", LeftTitle = "Office suite", Bullets = ["WriteHawk", "GridHawk", "SlideHawk", "NoteHawk", "DataHawk"],
                RightTitle = "Creative suite", Right = ["PixelHawk", "VectorHawk", "WaveHawk", "ClipHawk", "LensHawk"],
                Notes = "Two halves of the suite. SlideHawk, the app you're looking at, is the newest of the office apps." },
            new() { Layout = SlideLayout.Content, Title = "What every Hawk app shares",
                Bullets = ["The Hawkline sidebar, in light and dark mode", "Installs and updates from the Bytehawk launcher", "Your files stay on your own PC", "Optional self-hosted servers for sync"],
                Notes = "Consistency is the point: learn one Hawk app and you know your way around all of them." },
            new() { Layout = SlideLayout.Picture, Title = "One launcher for everything", Picture = PictureKind.City,
                Bullets = ["Download, install and update every app", "Servers on their own page", "Browser extensions too"],
                Notes = "The launcher is the front door. It also runs on macOS and Linux now." },
            new() { Layout = SlideLayout.Quote, Title = "Make software you'd want your own family to use.", Subtitle = "— Bytehawk Studio",
                Notes = "Our one rule. Pause here for a moment.", Transition = TransitionKind.Morph },
            new() { Layout = SlideLayout.Closing, Title = "Questions?", Subtitle = "Thanks for listening",
                Notes = "Open the floor. If time runs out, questions can go in the team chat." },
        ])
        {
            Name = "Bytehawk 2027 Roadmap", Category = "Company", Author = "Bytehawk Studio", Theme = Midnight, Edited = DateTime.Today,
            Description = "Where the studio is today, the Hawk suite and the goals for next year.",
        },

        new([
            new() { Layout = SlideLayout.Title, Title = "Family Reunion 2027", Subtitle = "Lakeside Park · July 16 to 18",
                Notes = "Thanks for coming to the planning call! Here's the plan so far." },
            new() { Layout = SlideLayout.Agenda, Title = "The weekend at a glance", Bullets = ["Friday: welcome cookout", "Saturday: lake day", "Saturday night: talent show", "Sunday: brunch and family photo"],
                Notes = "Three days, with plenty of free time in between." },
            new() { Layout = SlideLayout.Picture, Title = "Lakeside Park", Picture = PictureKind.Lake, Transition = TransitionKind.Wipe,
                Bullets = ["Twelve cabins by the water", "A sandy beach and canoes", "Easy trails for the little ones"],
                Notes = "Cabins are first come, first served. Tents are welcome too." },
            new() { Layout = SlideLayout.BigNumber, Title = "relatives have said yes", Big = "62", Subtitle = "And we're still hearing back from a few branches of the family",
                Notes = "That's already more than last time." },
            new() { Layout = SlideLayout.Chart, Title = "Who's coming", ChartLabels = ["Kids", "Teens", "Adults", "Grandparents"], ChartValues = [18, 9, 27, 8], ValueFormat = "{0:0}",
                Subtitle = "RSVPs so far",
                Notes = "Lots of kids, so we'll set up a games area by the beach." },
            new() { Layout = SlideLayout.TwoColumn, Title = "Packing list", LeftTitle = "Please bring", Bullets = ["A dish to share on Friday", "Swimsuits and towels", "Your best talent show act"],
                RightTitle = "We've got covered", Right = ["Cabins and bedding", "Saturday dinner", "Canoes and life jackets"],
                Notes = "If you can't cook, bring drinks or ice instead." },
            new() { Layout = SlideLayout.Content, Title = "Ways to help", Bullets = ["Run the grill on Friday night", "Lead a nature walk on Saturday", "Host the talent show", "Take photos all weekend"],
                Notes = "Sign up on the family group chat." },
            new() { Layout = SlideLayout.Closing, Title = "See you at the lake!", Subtitle = "RSVP by May 1",
                Notes = "Thank you all!" },
        ])
        {
            Name = "Family Reunion 2027", Category = "Personal", Author = "You", Theme = Meadow, Edited = DateTime.Today.AddDays(-1),
            Description = "The plan for a summer weekend at the lake with the whole family.",
        },

        new([
            new() { Layout = SlideLayout.Title, Title = "Our Solar System", Subtitle = "Astronomy 101 · Lecture 3",
                Notes = "Today: a tour of the eight planets, from the inside out." },
            new() { Layout = SlideLayout.Agenda, Title = "Today's lecture", Bullets = ["The Sun", "The rocky planets", "The giant planets", "How big is big?"],
                Notes = "We'll finish with a sense of scale, which surprises most people." },
            new() { Layout = SlideLayout.Picture, Title = "The Sun", Picture = PictureKind.Space, Transition = TransitionKind.Zoom,
                Bullets = ["A star, about 4.6 billion years old", "Holds 99.8% of the solar system's mass", "Light from it reaches us in about 8 minutes"],
                Notes = "Everything else in the solar system is a rounding error next to the Sun." },
            new() { Layout = SlideLayout.Section, Kicker = "01", Title = "The rocky planets", Subtitle = "Mercury, Venus, Earth and Mars", Transition = TransitionKind.Push,
                Notes = "The four inner planets are small, dense and rocky." },
            new() { Layout = SlideLayout.Content, Title = "Four small worlds", Bullets = ["Mercury: smallest and closest to the Sun", "Venus: the hottest, under thick clouds", "Earth: the only one with liquid water on the surface", "Mars: cold desert with the tallest volcano"],
                Notes = "Ask the class why Venus is hotter than Mercury even though it's farther out. (Greenhouse effect.)" },
            new() { Layout = SlideLayout.Section, Kicker = "02", Title = "The giant planets", Subtitle = "Jupiter, Saturn, Uranus and Neptune", Transition = TransitionKind.Push,
                Notes = "Beyond the asteroid belt, everything gets much bigger." },
            new() { Layout = SlideLayout.Chart, Title = "Planet sizes", Subtitle = "Diameter compared with Earth (Earth = 1)",
                ChartLabels = ["Mercury", "Venus", "Earth", "Mars", "Jupiter", "Saturn", "Uranus", "Neptune"],
                ChartValues = [0.38, 0.95, 1, 0.53, 11.2, 9.45, 4.0, 3.88], ValueFormat = "{0:0.##}",
                Notes = "Jupiter is about eleven Earths across." },
            new() { Layout = SlideLayout.BigNumber, Title = "Earths would fit inside Jupiter", Big = "1,300", Subtitle = "By volume. It's the largest planet by far.",
                Notes = "Let that sink in, then move on." },
            new() { Layout = SlideLayout.Quote, Title = "The cosmos is within us. We are made of star-stuff.", Subtitle = "— Carl Sagan", Transition = TransitionKind.Morph,
                Notes = "A nice note to end the content on." },
            new() { Layout = SlideLayout.Closing, Title = "Homework", Subtitle = "Read chapter 4 and find Jupiter in the night sky this week",
                Notes = "Jupiter is the brightest point of light after Venus, and it doesn't twinkle." },
        ])
        {
            Name = "Intro to Astronomy", Category = "Education", Author = "You", Theme = Nebula, Edited = DateTime.Today.AddDays(-3),
            Description = "A lecture on the eight planets, from the Sun out to Neptune.",
        },

        new([
            new() { Layout = SlideLayout.Title, Title = "Q4 Sales Review", Subtitle = "Northwind Outdoor Co. · sample data",
                Notes = "Quarterly review. All numbers here are made up for the sample." },
            new() { Layout = SlideLayout.BigNumber, Title = "revenue in Q4", Big = "$4.8M", Subtitle = "Up 18% on Q3, our best quarter yet", Transition = TransitionKind.Zoom,
                Notes = "Lead with the headline." },
            new() { Layout = SlideLayout.Chart, Title = "Revenue by region", Subtitle = "Thousands of dollars",
                ChartLabels = ["North", "South", "East", "West"], ChartValues = [1420, 980, 1260, 1140], ValueFormat = "${0:N0}K",
                Notes = "North led again. South is behind but grew fastest." },
            new() { Layout = SlideLayout.TwoColumn, Title = "Looking back", LeftTitle = "What went well", Bullets = ["Holiday campaign beat its target", "New tent line sold out twice", "Returns down to 3%"],
                RightTitle = "What to fix", Right = ["Stock-outs in December", "Slow shipping in the South", "Too many discount codes"],
                Notes = "Be honest about the misses." },
            new() { Layout = SlideLayout.Content, Title = "Top products", Bullets = ["Ridgeline 2-person tent", "Trailhead daypack", "Summit insulated bottle", "Basecamp camp chair"],
                Notes = "The top four made up nearly half of revenue." },
            new() { Layout = SlideLayout.Section, Kicker = "Q1", Title = "Next quarter", Subtitle = "Priorities for January to March", Transition = TransitionKind.Push,
                Notes = "Now the plan." },
            new() { Layout = SlideLayout.Content, Title = "Q1 priorities", Bullets = ["Keep best sellers in stock", "A second warehouse for the South", "One loyalty program instead of many codes"],
                Notes = "Owners for each will be in the follow-up email." },
            new() { Layout = SlideLayout.Closing, Title = "Discussion", Subtitle = "Questions and ideas welcome",
                Notes = "Leave ten minutes for this." },
        ])
        {
            Name = "Q4 Sales Review", Category = "Work", Author = "You", Theme = Paper, Edited = DateTime.Today.AddDays(-6),
            Description = "A quarterly business review with charts, wins and next steps.",
        },
    ];

    public static int SlideCount => All.Sum(d => d.Slides.Count);
}
