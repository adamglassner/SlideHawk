<p align="center"><img src="assets/slidehawk-256.png" width="128" alt="SlideHawk icon"></p>

# SlideHawk

A free presentation app for Windows from **Bytehawk Studio**, part of the Hawk suite. It does the same job as Microsoft PowerPoint: build slide decks with themes and layouts, write speaker notes, rehearse in Presenter view and play the slide show full screen. It uses Bytehawk's Hawkline look (the same left sidebar as GuardHawk, LedgerHawk, NoteHawk and PlanHawk).

> **0.4.0:** rehearse and record narration, comments, version history, compare, an accessibility checker, diagrams, links and header & footer, on top of animations, Morph, video and sound, Outline view, templates, `.pptx` files, PDF export and printing.

## What it does

- **Edit slides:** click to select, drag to move, handles to resize and rotate, smart guides and an optional grid. Double-click (or just type) to edit text with bold, italic, underline, strikethrough, fonts, sizes, colors, alignment, bullets, numbering and indents. Text shrinks to fit its box.
- **Put anything on a slide:** text boxes, 25 shapes and lines, pictures (insert, paste, drag in, or fill a picture placeholder), icons, tables you type into, and column, bar, line, area, pie and doughnut charts with their own data sheet.
- **Arrange:** bring forward and send back, align and distribute, flip, rotate, lock, exact position and size, alt text for screen readers.
- **Slides:** new slide with a layout (13 layouts), duplicate, delete, hide, drag to reorder, sections you can rename and move, change layout and reset. Undo and redo everything; copy and paste slides and objects, also between presentations.
- **Design:** six themes (each previewed on your own slide), color variants, font pairs, your own theme colors, background decoration, solid/gradient/picture slide backgrounds, and 16:9 or 4:3 slide size.
- **Transitions:** fade, push, wipe, zoom and morph (a smooth cross-fade for now) with speed, on-click and after-N-seconds timing, per slide or for the whole deck, and looping kiosk shows.
- **Files:** SlideHawk's own `.slidehawk` file, and PowerPoint `.pptx` open and save (text, shapes, pictures, tables, notes, sections, transitions, hidden slides and theme colors; charts are saved as pictures). Recent files, drag a file onto the window, Open with from Explorer, and a recovery copy if SlideHawk closes before you save.
- **Export and print:** PDF of slides, notes pages or handouts (1, 2, 3 with lines, 4, 6 or 9 per page), PNG or JPEG of every slide, and printing of the same layouts.
- **Animations:** 22 entrance, emphasis and exit effects with click, with-previous and after-previous timing, an animation pane, the Animation Painter and Build slide, plus an Animations page for the whole deck.
- **Morph:** things on both slides glide into place.
- **Video and sound:** insert, trim, loop, play automatically or on click, background music across slides.
- **Outline view and templates:** write the deck as an outline (import and export text or Markdown), and start from built-in templates or your own.
- **Rehearse & record:** keep each slide's time, record narration slide by slide, and let the show run by itself.
- **Review:** comments with replies, version history, compare with another presentation, and an accessibility checker with quick fixes.
- **More to insert:** diagrams, text art, screenshots, links, symbols, the date, and slide numbers and footers.
- **Present:** full screen from the start (F5) or the current slide (Shift+F5), hidden slides skipped, automatic timings, black or white screen (B / W), type a number and Enter to jump, Esc to end; pen, highlighter, eraser, laser pointer and zoom, and keep your ink afterwards. Presenter view with the next slide, notes and a timer.
- **Slide Sorter, Insert gallery, Home** with recent files, samples and themes, and **Settings** for spelling, guides, grid, defaults for new presentations, recovery, slide show and export quality.
- Light and dark mode.

## Coming next

- Exporting a narrated show to video, live captions, equations and co-authoring through SlideHawk Server are planned for later releases.

## Run it

- **Installer:** `SlideHawk-<version>-Setup.exe` from Releases (or through the Bytehawk Studio Launcher).
- **From source:** install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), then double-click `run.bat`.
- **Build the exe, zip and installer:** `.\build.ps1` (needs Inno Setup 6: `winget install JRSoftware.InnoSetup`).

## Project layout

| Path | What |
|---|---|
| `src/SlideHawk.Desktop` | WPF (.NET 8) app |
| `src/SlideHawk.Desktop/Models/` | presentations, slides, elements (text, shapes, pictures, tables, charts), layouts, themes and the samples |
| `src/SlideHawk.Desktop/Services/` | open/save (`PresentationFile`, `Pptx.Load`, `Pptx.Save`), undo (`DocumentSession`), clipboard, export and printing |
| `src/SlideHawk.Desktop/Models/ModuleCatalog.cs` | every sidebar section and its planned features |
| `src/SlideHawk.Desktop/Views/SlideRenderer.cs` | draws slides and every kind of element in the theme |
| `src/SlideHawk.Desktop/Views/EditorView.cs` | the Slides (Normal) view; `SlideCanvas.cs` is the editing surface |
| `src/SlideHawk.Desktop/Views/SlideShowWindow.cs` | the full-screen slide show and its transitions |
| `tools/make_icon.py` | draws the app icon |
| `tools/make_icon_font.py` | builds the icon font from Fluent UI System Icons (MIT) |
| `installer/SlideHawk.iss` | Inno Setup installer |

Releasing: bump `<Version>` in the .csproj and push to `main`; CI builds, self-tests, test-installs and publishes the GitHub Release.

© 2026 Bytehawk Studio. MIT License.
