namespace SlideHawk.Models;

/// <summary>
/// Every section of SlideHawk. Home, Slides, Slide Sorter and Presenter view have their own preview pages; everything else
/// uses the generic ComingSoonView built from this data. Add a module here and it appears in the sidebar automatically.
/// </summary>
public static class ModuleCatalog
{
    public static readonly ModuleInfo Home = new()
    {
        Key = "home", Title = "Home", Glyph = Ic.Home, IsComingSoon = false,
        Tagline = "Recent presentations, themes and quick actions.",
    };

    public static readonly ModuleInfo Slides = new()
    {
        Key = "slides", Title = "Slides", Glyph = Ic.Slide, IsComingSoon = false,
        Tagline = "Normal view: slide thumbnails, the slide and its speaker notes.",
    };

    public static readonly ModuleInfo Sorter = new()
    {
        Key = "sorter", Title = "Slide Sorter", Glyph = Ic.Sorter, IsComingSoon = false,
        Tagline = "Every slide of the presentation at once, grouped by section.",
    };

    public static readonly ModuleInfo Presenter = new()
    {
        Key = "presenter", Title = "Presenter view", Glyph = Ic.Presenter, IsComingSoon = false,
        Tagline = "Rehearse with the current and next slide, your notes and a timer.",
    };

    public static readonly IReadOnlyList<ModuleInfo> Sidebar =
    [
        Home,
        Slides,
        Sorter,
        Presenter,
        new()
        {
            Key = "outline", Title = "Outline", Glyph = Ic.Outline, IsComingSoon = false,
            Tagline = "Write the whole presentation as an outline of titles and bullets.",
            Description = "Type your talk as an outline: every top-level line becomes a slide title and the lines under it become its bullets. Paste an outline from WriteHawk or NoteHawk and SlideHawk builds the slides for you.",
            PrimaryAction = "New outline",
            Kpis = ["Slides", "Bullets", "Words"],
            Columns = ["Slide", "Title", "Bullets", "Layout"],
            Features =
            [
                "Titles and bullets as one outline",
                "Promote and demote with Tab",
                "Paste an outline to make slides",
                "Collapse slides to see the big picture",
                "Import from WriteHawk and NoteHawk",
                "Print the outline as a handout",
            ],
        },
        new()
        {
            Key = "design", Title = "Design", Glyph = Ic.Brush, IsComingSoon = false,
            Tagline = "Themes, color variants, fonts, backgrounds and slide size.",
            Description = "Pick a theme for the whole presentation and a variant for its colors and fonts. Design Ideas suggests layouts for the slide you're on, and you can edit the slide master to change every slide at once.",
            PrimaryAction = "Browse themes",
            Kpis = ["Themes", "Variants", "Layouts", "Masters"],
            Columns = ["Theme", "Colors", "Fonts", "Used in"],
            Features =
            [
                "Built-in themes and color variants",
                "Design Ideas for the current slide",
                "Slide master and layouts",
                "Background colors, gradients and pictures",
                "16:9, 4:3 and custom slide sizes",
                "Save your own theme",
                "Use colors from a Bytehawk design system",
                "Theme fonts for titles and body text",
            ],
        },
        new()
        {
            Key = "transitions", Title = "Transitions", Glyph = Ic.Transition, IsComingSoon = false,
            Tagline = "How each slide arrives: fade, push, wipe, zoom and morph.",
            Description = "Choose how the slide show moves from one slide to the next and preview it right away. Morph animates matching objects smoothly between two slides, and you can set timings to advance slides on their own.",
            PrimaryAction = "Apply to all",
            Kpis = ["Slides with transitions", "Morph", "Auto-advance"],
            Columns = ["Slide", "Transition", "Duration", "Advance"],
            Features =
            [
                "Fade, push, wipe, zoom, cover and more",
                "Morph between slides",
                "Effect options and duration",
                "Advance on click or after a time",
                "Transition sounds",
                "Apply to every slide at once",
            ],
        },
        new()
        {
            Key = "animations", Title = "Animations", Glyph = Ic.Sparkle, IsComingSoon = false,
            Tagline = "Bring text, pictures and charts onto a slide one by one.",
            Description = "Add entrance, emphasis, exit and motion path animations to anything on a slide, then order them in the animation pane. Build bullet points one at a time or reveal a chart series by series.",
            PrimaryAction = "Add animation",
            Kpis = ["Animated objects", "Entrance", "Emphasis", "Exit"],
            Columns = ["Order", "Object", "Effect", "Start", "Duration"],
            Features =
            [
                "Entrance, emphasis and exit effects",
                "Motion paths",
                "Animation pane with timing",
                "Bullets one at a time",
                "Charts by series or by category",
                "Triggers and Animation Painter",
            ],
        },
        new()
        {
            Key = "media", Title = "Insert", Glyph = Ic.Images, IsComingSoon = false,
            Tagline = "Pictures, shapes, icons, charts, tables, video and audio.",
            Description = "Everything you can put on a slide: your own pictures and stock images, shapes and icons, tables and charts linked to GridHawk, video and audio clips, screen recordings, equations and text boxes.",
            PrimaryAction = "Insert picture",
            Kpis = ["Pictures", "Videos", "Charts", "Icons"],
            Columns = ["Item", "Type", "Slide", "Size"],
            Features =
            [
                "Pictures from your PC and from ShutterHawk",
                "Shapes, icons and stickers",
                "Tables",
                "Charts linked to GridHawk",
                "Video and audio clips",
                "Screen recording",
                "SmartArt-style diagrams",
                "Equations and symbols",
            ],
        },
        new()
        {
            Key = "templates", Title = "Templates", Glyph = Ic.Template, IsComingSoon = false,
            Tagline = "Start from a finished deck for pitches, lessons, reports and events.",
            Description = "Ready-made presentations with real layouts for business reviews, pitch decks, lessons, photo albums, weddings and family events. Save any presentation as your own template.",
            PrimaryAction = "New from template",
            Kpis = ["Templates", "My templates", "Used this month"],
            Columns = ["Template", "Category", "Slides", "Last used"],
            Features =
            [
                "Template gallery with previews",
                "Business, education and personal templates",
                "Photo album maker",
                "Save a deck as a template",
                "Open PowerPoint templates (.potx)",
            ],
        },
        new()
        {
            Key = "rehearse", Title = "Rehearse & record", Glyph = Ic.Record, IsComingSoon = false,
            Tagline = "Practice with timings and record a narrated video of your talk.",
            Description = "Rehearse your timings slide by slide, then record your voice, camera and ink as you present. Export the recording as a video to share with people who couldn't be there.",
            PrimaryAction = "Start recording",
            Kpis = ["Rehearsals", "Recorded slides", "Total time"],
            Columns = ["Recording", "Slides", "Length", "Date"],
            Features =
            [
                "Rehearse timings",
                "Record narration, camera and ink",
                "Speaker coach with pace and filler words",
                "Export to MP4 video",
                "Live captions and subtitles",
                "Present to a RingHawk call",
            ],
        },
        new()
        {
            Key = "share", Title = "Share & review", Glyph = Ic.Comments, IsComingSoon = false,
            Tagline = "Comments, co-authoring and version history.",
            Description = "Share a presentation with others, leave comments on slides and see who changed what. Co-author live through a self-hosted SlideHawk Server, or export to PDF and send it.",
            PrimaryAction = "Share",
            Kpis = ["Comments", "Open threads", "People", "Versions"],
            Columns = ["Comment", "Slide", "From", "When"],
            Features =
            [
                "Comments and replies on slides",
                "Version history",
                "Compare two presentations",
                "Co-author through SlideHawk Server (self-hosted)",
                "Export to PDF, video and pictures",
                "Accessibility checker",
            ],
        },
    ];

    public static readonly ModuleInfo Settings = new()
    {
        Key = "settings", Title = "Settings", Glyph = Ic.Settings, IsComingSoon = false,
        Tagline = "Appearance, slide show options, file formats and proofing.",
        Description = "Choose light or dark mode, the default theme and slide size for new presentations, which monitor the slide show and presenter view use, and how SlideHawk opens and saves PowerPoint files.",
        PrimaryAction = "Save",
        Columns = ["Setting", "Value"],
        Features =
        [
            "Light, dark or match Windows",
            "Default theme and slide size",
            "Slide show and presenter view monitors",
            "Open and save PowerPoint files (.pptx, .ppt)",
            "Export to PDF and pictures",
            "Spelling and grammar",
            "AutoSave and recovery",
            "Keyboard shortcuts",
        ],
    };

    public static IEnumerable<ModuleInfo> All => Sidebar.Append(Settings);

    public static ModuleInfo? Find(string key) => All.FirstOrDefault(m => m.Key == key);
}
