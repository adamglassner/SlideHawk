<p align="center"><img src="assets/slidehawk-256.png" width="128" alt="SlideHawk icon"></p>

# SlideHawk

A free presentation app for Windows from **Bytehawk Studio**, part of the Hawk suite. It does the same job as Microsoft PowerPoint: build slide decks with themes and layouts, write speaker notes, rehearse in Presenter view and play the slide show full screen. It uses Bytehawk's Hawkline look (the same left sidebar as GuardHawk, LedgerHawk, NoteHawk and PlanHawk).

> **Preview (0.1.0):** this is the shell. Four sample presentations open in every view and play as a real slide show. Adding and editing slides, saving, opening `.pptx` files and the rest are marked **coming soon**.

## What works in the preview

- **Slides (Normal view):** slide thumbnails grouped by section, the slide itself, its speaker notes and a format pane with the layout, transition, theme colors and a peek at Design Ideas. A tool strip with Home, Insert, Design, Transitions, Animations, Slide Show, Review and View tabs (the slide show and view buttons work; editing tools are coming soon). Arrow keys, Page Up/Down, Home and End move between slides.
- **Slide Sorter:** every slide at once, grouped by section, with larger and smaller thumbnails. Double-click a slide to open it.
- **Presenter view:** the current slide, the next slide, speaker notes, a timer you can pause and restart, the time of day and a progress bar.
- **Slide show:** full screen from the first slide (F5) or the current one (Shift+F5), with fade, push, wipe and zoom transitions. Click, Space or the arrows to move, B or W for a black or white screen, Esc to end.
- **Home:** recent presentations, a theme gallery, slide show shortcuts and every layout in the sample decks.
- Six themes (Midnight, Meadow, Nebula, Paper, Ember, Slate) and ten layouts (title, agenda, title and content, two content, section header, big number, chart, picture with caption, quote, closing), drawn in the theme's colors whatever the app's light or dark mode.
- Light and dark mode.

## Planned

- Add, edit, duplicate, reorder and delete slides; text boxes, shapes, pictures, icons, tables and charts
- Save and open SlideHawk presentations; open and save PowerPoint files (`.pptx`, `.ppt`, `.potx`); export to PDF, video and pictures
- Outline view, slide master and custom layouts, themes and variants, Design Ideas
- Transitions (including real Morph) and animations with an animation pane
- Rehearse timings, record narration, live captions, pen and laser pointer
- Templates, comments, version history and co-authoring through a self-hosted SlideHawk Server

## Run it

- **Installer:** `SlideHawk-<version>-Setup.exe` from Releases (or through the Bytehawk Studio Launcher).
- **From source:** install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), then double-click `run.bat`.
- **Build the exe, zip and installer:** `.\build.ps1` (needs Inno Setup 6: `winget install JRSoftware.InnoSetup`).

## Project layout

| Path | What |
|---|---|
| `src/SlideHawk.Desktop` | WPF (.NET 8) app |
| `src/SlideHawk.Desktop/Models/Deck.cs` | decks, slides, themes and the sample presentations |
| `src/SlideHawk.Desktop/Models/ModuleCatalog.cs` | every sidebar section and its planned features |
| `src/SlideHawk.Desktop/Views/SlideRenderer.cs` | draws every layout at 1280 × 720 in its theme |
| `src/SlideHawk.Desktop/Views/EditorView.cs` | the Slides (Normal) view |
| `src/SlideHawk.Desktop/Views/SlideShowWindow.cs` | the full-screen slide show and its transitions |
| `tools/make_icon.py` | draws the app icon |
| `tools/make_icon_font.py` | builds the icon font from Fluent UI System Icons (MIT) |
| `installer/SlideHawk.iss` | Inno Setup installer |

Releasing: bump `<Version>` in the .csproj and push to `main`; CI builds, self-tests, test-installs and publishes the GitHub Release.

© 2026 Bytehawk Studio. MIT License.
