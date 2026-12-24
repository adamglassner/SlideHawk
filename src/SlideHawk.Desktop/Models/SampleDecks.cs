using SlideHawk.Services;

namespace SlideHawk.Models;

/// <summary>The built-in themes and the sample presentations (shown on Home and used as templates).</summary>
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


    /// <summary>Built fresh each time, so opening a sample never changes the original.</summary>
    public static Presentation[] Create()
    {
        var decks = Build();
        Showcase(decks);
        return decks;
    }

    /// <summary>Animations and a Morph slide in the samples, to show those features off.</summary>
    private static void Showcase(Presentation[] decks)
    {
        void Animate(Slide s, AnimEffect effect, AnimDirection dir = AnimDirection.Bottom)
        {
            foreach (var e in s.Elements.Where(e => e.Role is "body" or "body2" or "chart" or "picture" || e is TableElement).OrderBy(e => e.X).ThenBy(e => e.Y))
                s.Animations.Add(new SlideAnimation { ElementId = e.Id, Effect = effect, Direction = dir, Duration = AnimationOps.DefaultDuration(effect) });
        }
        // Roadmap: the agenda builds; the goals fly in
        var roadmap = decks[0];
        Animate(roadmap.Slides[1], AnimEffect.FloatIn);
        // Astronomy: the Sun slide morphs into a full-bleed picture; rocky planets build one by one
        var astro = decks[2];
        var sun = astro.Slides[2];
        var big = SlideFactory.CloneSlide(sun);
        big.Transition = TransitionKind.Morph;
        big.TransitionDuration = 1.2;
        big.Notes = "Morph: the picture glides out to fill the whole slide.";
        foreach (var e in big.Elements.Where(e => e.Role == "body").ToList()) big.Elements.Remove(e);
        if (big.Elements.OfType<PictureElement>().FirstOrDefault() is PictureElement pic) { pic.X = 0; pic.Y = 0; pic.W = astro.Width; pic.H = astro.Height; pic.CornerRadius = 0; pic.Shadow = false; }
        if (big.TitleElement is TextFrame title) { title.X = 72; title.Y = astro.Height - 170; title.W = 900; title.H = 110; title.Color = "#FFFFFF"; title.Shadow = true; title.FontSize = 72; title.AutoFit = false; title.ForEachRun(r => r.Size = null); big.Elements.Remove(title); big.Elements.Add(title);
            foreach (var rule in big.Elements.Where(e => e.Role == "deco" && e is ShapeElement && e.H < 20)) { rule.X = title.X + 4; rule.Y = title.Y + title.H + 4; } }
        big.Animations.Clear();
        astro.Slides.Insert(3, big);
        astro.Renumber();
        if (astro.Slides.FirstOrDefault(s => s.Title == "Four small worlds") is Slide rocky)
        {
            var body = rocky.Elements.FirstOrDefault(e => e.Role == "body");
            if (body != null) rocky.Animations.Add(new SlideAnimation { ElementId = body.Id, Effect = AnimEffect.Wipe, Direction = AnimDirection.Left, Duration = 0.8 });
        }
        // Q4: the chart wipes up, the table fades in
        var q4 = decks[3];
        if (q4.Slides.FirstOrDefault(s => s.Elements.Any(e => e is ChartElement)) is Slide chartSlide)
            foreach (var c in chartSlide.Elements.OfType<ChartElement>())
                chartSlide.Animations.Add(new SlideAnimation { ElementId = c.Id, Effect = AnimEffect.Wipe, Direction = AnimDirection.Bottom, Duration = 0.9 });
        if (q4.Slides.FirstOrDefault(s => s.Elements.Any(e => e is TableElement)) is Slide tableSlide)
            Animate(tableSlide, AnimEffect.Fade);
    }

    private static Presentation[] Build() =>
    [
        Deck("Bytehawk 2027 Roadmap", "Company", "Bytehawk Studio", Midnight, 0,
            "Where the studio is today, the Hawk suite and the goals for next year.",
        [
            S(layout: SlideLayout.Title, title: "Bytehawk Studio 2027", subtitle: "Roadmap and goals for the year ahead",
                notes: "Welcome everyone. This is a quick tour of where Bytehawk Studio is today and where we're headed in 2027.", transition: TransitionKind.Fade),
            S(layout: SlideLayout.Agenda, title: "Today's agenda", bullets: ["Where we are", "The Hawk suite", "Launcher and servers", "Goals for 2027", "Questions"],
                notes: "Five parts, about ten minutes in all. Questions at the end, but jump in any time."),
            S(layout: SlideLayout.Section, kicker: "01", title: "Where we are", subtitle: "A look back at 2026", transition: TransitionKind.Push,
                notes: "Start with what shipped this year."),
            S(layout: SlideLayout.BigNumber, title: "apps in the launcher", big: "24", subtitle: "From a single app in the fall to two dozen by the end of the year",
                notes: "The launcher started with GuardHawk. Every app since then installs and updates from the same place.", transition: TransitionKind.Zoom),
            S(layout: SlideLayout.Chart, title: "Downloads by quarter", subtitle: "Sample numbers for this preview",
                chartLabels: ["Q1", "Q2", "Q3", "Q4"], chartValues: [1.2, 2.8, 4.1, 7.6], valueFormat: "{0:0.0}k",
                notes: "Every quarter beat the one before. Q4 nearly doubled Q3 once the launcher shipped."),
            S(layout: SlideLayout.Section, kicker: "02", title: "The Hawk suite", subtitle: "Office and creative apps, in one family", transition: TransitionKind.Push,
                notes: "Next, the apps themselves."),
            S(layout: SlideLayout.TwoColumn, title: "Office and creative", leftTitle: "Office suite", bullets: ["WriteHawk", "GridHawk", "SlideHawk", "NoteHawk", "DataHawk"],
                rightTitle: "Creative suite", right: ["PixelHawk", "VectorHawk", "WaveHawk", "ClipHawk", "LensHawk"],
                notes: "Two halves of the suite. SlideHawk, the app you're looking at, is the newest of the office apps."),
            S(layout: SlideLayout.Content, title: "What every Hawk app shares",
                bullets: ["The Hawkline sidebar, in light and dark mode", "Installs and updates from the Bytehawk launcher", "Your files stay on your own PC", "Optional self-hosted servers for sync"],
                notes: "Consistency is the point: learn one Hawk app and you know your way around all of them."),
            S(layout: SlideLayout.Picture, title: "One launcher for everything", picture: PictureKind.City,
                bullets: ["Download, install and update every app", "Servers on their own page", "Browser extensions too"],
                notes: "The launcher is the front door. It also runs on macOS and Linux now."),
            S(layout: SlideLayout.Quote, title: "Make software you'd want your own family to use.", subtitle: "— Bytehawk Studio",
                notes: "Our one rule. Pause here for a moment.", transition: TransitionKind.Morph),
            S(layout: SlideLayout.Closing, title: "Questions?", subtitle: "Thanks for listening",
                notes: "Open the floor. If time runs out, questions can go in the team chat."),
        ]),

        Deck("Family Reunion 2027", "Personal", "You", Meadow, 0,
            "The plan for a summer weekend at the lake with the whole family.",
        [
            S(layout: SlideLayout.Title, title: "Family Reunion 2027", subtitle: "Lakeside Park · July 16 to 18",
                notes: "Thanks for coming to the planning call! Here's the plan so far."),
            S(layout: SlideLayout.Agenda, title: "The weekend at a glance", bullets: ["Friday: welcome cookout", "Saturday: lake day", "Saturday night: talent show", "Sunday: brunch and family photo"],
                notes: "Three days, with plenty of free time in between."),
            S(layout: SlideLayout.Picture, title: "Lakeside Park", picture: PictureKind.Lake, transition: TransitionKind.Wipe,
                bullets: ["Twelve cabins by the water", "A sandy beach and canoes", "Easy trails for the little ones"],
                notes: "Cabins are first come, first served. Tents are welcome too."),
            S(layout: SlideLayout.BigNumber, title: "relatives have said yes", big: "62", subtitle: "And we're still hearing back from a few branches of the family",
                notes: "That's already more than last time."),
            S(layout: SlideLayout.Chart, title: "Who's coming", chartLabels: ["Kids", "Teens", "Adults", "Grandparents"], chartValues: [18, 9, 27, 8], valueFormat: "{0:0}",
                subtitle: "RSVPs so far",
                notes: "Lots of kids, so we'll set up a games area by the beach."),
            S(layout: SlideLayout.TwoColumn, title: "Packing list", leftTitle: "Please bring", bullets: ["A dish to share on Friday", "Swimsuits and towels", "Your best talent show act"],
                rightTitle: "We've got covered", right: ["Cabins and bedding", "Saturday dinner", "Canoes and life jackets"],
                notes: "If you can't cook, bring drinks or ice instead."),
            S(layout: SlideLayout.Content, title: "Ways to help", bullets: ["Run the grill on Friday night", "Lead a nature walk on Saturday", "Host the talent show", "Take photos all weekend"],
                notes: "Sign up on the family group chat."),
            S(layout: SlideLayout.Closing, title: "See you at the lake!", subtitle: "RSVP by May 1",
                notes: "Thank you all!"),
        ]),

        Deck("Intro to Astronomy", "Education", "You", Nebula, 0,
            "A lecture on the eight planets, from the Sun out to Neptune.",
        [
            S(layout: SlideLayout.Title, title: "Our Solar System", subtitle: "Astronomy 101 · Lecture 3",
                notes: "Today: a tour of the eight planets, from the inside out."),
            S(layout: SlideLayout.Agenda, title: "Today's lecture", bullets: ["The Sun", "The rocky planets", "The giant planets", "How big is big?"],
                notes: "We'll finish with a sense of scale, which surprises most people."),
            S(layout: SlideLayout.Picture, title: "The Sun", picture: PictureKind.Space, transition: TransitionKind.Zoom,
                bullets: ["A star, about 4.6 billion years old", "Holds 99.8% of the solar system's mass", "Light from it reaches us in about 8 minutes"],
                notes: "Everything else in the solar system is a rounding error next to the Sun."),
            S(layout: SlideLayout.Section, kicker: "01", title: "The rocky planets", subtitle: "Mercury, Venus, Earth and Mars", transition: TransitionKind.Push,
                notes: "The four inner planets are small, dense and rocky."),
            S(layout: SlideLayout.Content, title: "Four small worlds", bullets: ["Mercury: smallest and closest to the Sun", "Venus: the hottest, under thick clouds", "Earth: the only one with liquid water on the surface", "Mars: cold desert with the tallest volcano"],
                notes: "Ask the class why Venus is hotter than Mercury even though it's farther out. (Greenhouse effect.)"),
            S(layout: SlideLayout.Section, kicker: "02", title: "The giant planets", subtitle: "Jupiter, Saturn, Uranus and Neptune", transition: TransitionKind.Push,
                notes: "Beyond the asteroid belt, everything gets much bigger."),
            S(layout: SlideLayout.Chart, title: "Planet sizes", subtitle: "Diameter compared with Earth (Earth = 1)",
                chartLabels: ["Mercury", "Venus", "Earth", "Mars", "Jupiter", "Saturn", "Uranus", "Neptune"],
                chartValues: [0.38, 0.95, 1, 0.53, 11.2, 9.45, 4.0, 3.88], valueFormat: "{0:0.##}",
                notes: "Jupiter is about eleven Earths across."),
            S(layout: SlideLayout.BigNumber, title: "Earths would fit inside Jupiter", big: "1,300", subtitle: "By volume. It's the largest planet by far.",
                notes: "Let that sink in, then move on."),
            S(layout: SlideLayout.Quote, title: "The cosmos is within us. We are made of star-stuff.", subtitle: "— Carl Sagan", transition: TransitionKind.Morph,
                notes: "A nice note to end the content on."),
            S(layout: SlideLayout.Closing, title: "Homework", subtitle: "Read chapter 4 and find Jupiter in the night sky this week",
                notes: "Jupiter is the brightest point of light after Venus, and it doesn't twinkle."),
        ]),

        Deck("Q4 Sales Review", "Work", "You", Paper, 0,
            "A quarterly business review with charts, wins and next steps.",
        [
            S(layout: SlideLayout.Title, title: "Q4 Sales Review", subtitle: "Northwind Outdoor Co. · sample data",
                notes: "Quarterly review. All numbers here are made up for the sample."),
            S(layout: SlideLayout.BigNumber, title: "revenue in Q4", big: "$4.8M", subtitle: "Up 18% on Q3, our best quarter yet", transition: TransitionKind.Zoom,
                notes: "Lead with the headline."),
            S(layout: SlideLayout.Chart, title: "Revenue by region", subtitle: "Thousands of dollars",
                chartLabels: ["North", "South", "East", "West"], chartValues: [1420, 980, 1260, 1140], valueFormat: "${0:N0}K",
                notes: "North led again. South is behind but grew fastest."),
            S(layout: SlideLayout.TwoColumn, title: "Looking back", leftTitle: "What went well", bullets: ["Holiday campaign beat its target", "New tent line sold out twice", "Returns down to 3%"],
                rightTitle: "What to fix", right: ["Stock-outs in December", "Slow shipping in the South", "Too many discount codes"],
                notes: "Be honest about the misses."),
            Table(S(layout: SlideLayout.TitleOnly, title: "Top products", notes: "The top four made up nearly half of revenue."),
            [
                ["Product", "Units", "Revenue", "vs Q3"],
                ["Ridgeline 2-person tent", "4,120", "$782K", "+31%"],
                ["Trailhead daypack", "9,860", "$591K", "+12%"],
                ["Summit insulated bottle", "21,400", "$535K", "+22%"],
                ["Basecamp camp chair", "6,310", "$410K", "+9%"],
            ]),
            S(layout: SlideLayout.Section, kicker: "Q1", title: "Next quarter", subtitle: "Priorities for January to March", transition: TransitionKind.Push,
                notes: "Now the plan."),
            S(layout: SlideLayout.Content, title: "Q1 priorities", bullets: ["Keep best sellers in stock", "A second warehouse for the South", "One loyalty program instead of many codes"],
                notes: "Owners for each will be in the follow-up email."),
            S(layout: SlideLayout.Closing, title: "Discussion", subtitle: "Questions and ideas welcome",
                notes: "Leave ten minutes for this."),
        ]),
    ];

    public static readonly DeckTheme[] Themes = [Midnight, Meadow, Nebula, Paper, Ember, Slate];

    public static DeckTheme? FindTheme(string name) => Themes.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    internal static Presentation Deck(string name, string category, string author, DeckTheme theme, int days, string description, Slide[] slides)
    {
        var p = new Presentation
        {
            Title = name, Category = category, Author = author, Theme = theme.Clone(), Description = description,
            Created = DateTime.Today.AddDays(days - 30), Edited = DateTime.Today.AddDays(days),
            Slides = slides.ToList(),
        };
        // Charts pick up their look from the deck
        return p.Renumber();
    }

    /// <summary>Adds a table under the title.</summary>
    internal static Slide Table(Slide s, string[][] rows)
    {
        s.Elements.Add(new TableElement
        {
            Name = "Table", X = 96, Y = 196, W = 1088, H = 420, FontSize = 22, FirstColumn = true,
            Cells = rows.Select(r => r.ToList()).ToList(),
        });
        return s;
    }

    /// <summary>One sample slide, built from its layout's placeholders.</summary>
    internal static Slide S(SlideLayout layout, string title = "", string? subtitle = null, string[]? bullets = null,
        string? leftTitle = null, string? rightTitle = null, string[]? right = null, string? big = null, string? kicker = null,
        string[]? chartLabels = null, double[]? chartValues = null, string valueFormat = "{0:0.##}",
        PictureKind picture = PictureKind.None, string notes = "", TransitionKind transition = TransitionKind.Fade)
    {
        // Two columns with headings use the Comparison layout (cards with headings).
        if (layout == SlideLayout.TwoColumn && leftTitle != null) layout = SlideLayout.Comparison;
        var s = new Slide { Layout = layout, Notes = notes, Transition = transition };
        s.Elements = SlideFactory.Placeholders(layout);
        SlideFactory.Fill(s, title: title, subtitle: subtitle, body: bullets, body2: right, heading: leftTitle, heading2: rightTitle, big: big, kicker: kicker);
        if (s.Elements.OfType<ChartElement>().FirstOrDefault() is ChartElement chart && chartValues != null)
        {
            chart.Categories = (chartLabels ?? []).ToList();
            chart.Series = [new ChartSeries { Name = title, Values = chartValues.ToList() }];
            chart.ValueFormat = valueFormat;
            chart.FontSize = chartValues.Length > 5 ? 20 : 25;
        }
        if (s.Elements.OfType<PictureElement>().FirstOrDefault() is PictureElement pic)
        {
            pic.Illustration = picture;
            pic.AltText = picture switch
            {
                PictureKind.City => "A city skyline at sunset",
                PictureKind.Lake => "A lake with cabins, pine trees and a canoe",
                PictureKind.Space => "The Sun glowing among the stars",
                PictureKind.Mountains => "Snowy mountains under a blue sky",
                _ => "",
            };
        }
        // Empty optional placeholders (no subtitle given) are removed so the sample shows no prompts.
        s.Elements.RemoveAll(e => e is TextFrame { HasText: false } t && t.Role is "subtitle" or "kicker" or "heading" or "heading2" or "body2");
        return s;
    }
}
