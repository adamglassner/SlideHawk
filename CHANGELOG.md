# Changelog

## 0.4.1 (2026-12-24)

- Diagram text is bigger and easier to read.
- The Rehearse & record page's microphone card no longer cuts off "None found".
- The accessibility summary says "1 error" instead of "1 errors".

## 0.4.0 (2026-12-24)

Rehearse and record, comments and review, version history, compare, the accessibility checker, and the rest of Insert.

- **Rehearse:** present with a timer showing this slide's time and the total, pause or start a slide over, and keep each slide's time so the show runs by itself. Slide Show › Use timings turns that on or off.
- **Record:** the same, while recording your voice on each slide with your microphone. Narration plays by itself in the show. Record from the beginning or from any slide, and clear narration or timings per slide or for everything.
- **Rehearse & record page:** every slide's timing and narration at a glance, with total length, listening, re-recording and clearing.
- **Comments:** comment on a slide or on one thing on it, reply, resolve and reopen, and step through slides with open comments. Comment markers on the slide, a comments pane, and every comment in the presentation on the Share & review page.
- **Accessibility checker:** finds pictures, charts and videos without alt text, slides without titles, repeated titles, hard-to-read text colors, small text and tables without header rows, with one-click fixes (type the alt text or title right there).
- **Version history:** a copy is kept each time you save (the last 40), plus named versions. Open a copy of any version, compare with it, or restore it (you can undo that).
- **Compare:** compare with another presentation or an earlier version and see which slides changed, were added or are only in yours, with what changed on each. Take their version of a slide, add their new slides, or take everything.
- **Insert:** diagrams made of editable shapes (process, cycle, timeline, hierarchy, pyramid, cards; built from a text box's lines), text art, screenshots, links (web, email, file, another slide or an action like "next slide"; Ctrl+K), symbols, date and time, and header & footer (slide numbers, date and footer text on every slide).
- Links work when you click them in the slide show, and the pointer turns into a hand over them.

## 0.3.2 (2026-12-24)

- Clicking through animations quickly finishes the one playing cleanly before starting the next.
- Animation number tags stay on screen for things at the very left edge of a slide.
- The astronomy sample's Morph slide moves its accent line with the title.

## 0.3.1 (2026-12-24)

Polish after looking at 0.3.0's screenshots.

- The slide in the Slides view always fits after the ribbon changes height (switching tabs could leave it too big, with scroll bars).
- The animation pane and the Animations page name things by their text ("Mercury: smallest and…") instead of just "Text".
- The Outline page's buttons sit on their own row, so the slide, bullet and word counts aren't cut off.
- The astronomy sample's Morph slide has a bigger title.

## 0.3.0 (2026-12-24)

Animations, Morph, video and sound, Outline, Templates, and drawing in the slide show.

- **Animations:** 22 effects (entrance: appear, fade, fly in, float in, wipe, zoom, grow & turn, bounce, swivel; emphasis: pulse, teeter, spin, grow/shrink, transparency, color pulse; exit: disappear, fade, fly, float, wipe, zoom, shrink). Each starts on a click, with the previous one or after it, with its own duration, delay, direction and repeats. The Animations tab has the gallery, effect options, Add animation, the Animation Painter, Build slide and Preview; the animation pane lists every animation in click order to reorder, change or remove; numbered tags on the slide show what plays when.
- **Animations page:** every slide's animations at once, build every slide in one go, or clear them.
- **Morph:** things that appear on both slides glide, grow, turn and fade into place. Duplicate a slide, change the copy, and give it the Morph transition. The astronomy sample has one.
- **Video and sound:** insert MP4, WMV, AVI or MOV videos and MP3, WAV, WMA or M4A sounds (Insert tab, Insert page, or drag them in). Poster frames, play automatically or on click, loop, trim, volume, rounded corners, background music that plays across slides, and a hidden sound icon. They play in the slide show and in a preview window while editing.
- **Outline view:** every slide's title and bullets as text. Tab and Shift+Tab change levels, Ctrl+Enter adds a slide; import an outline from a text or Markdown file or the clipboard, and export it.
- **Templates:** five new built-in templates (pitch deck, project status, lesson, photo album, team meeting) plus the samples, and your own: save any presentation as a template, then start from it, change it or delete it.
- **Slide show:** pen, highlighter, eraser and laser pointer (Ctrl+P, Ctrl+I, Ctrl+E, Ctrl+L), six pen colors, E to erase, zoom into the slide (Z, Ctrl+wheel, + and −), and a toolbar that appears when you move the mouse. When the show ends you can keep your ink on the slides. Presenter view starts the show with the pen, laser or zoom.
- PowerPoint files keep everything as before; videos and sounds are saved into them as pictures, and animations aren't written to .pptx yet.

## 0.2.1 (2026-12-22)

Polish after looking at 0.2.0's screenshots.

- The format pane in the Slides view now stays visible on narrower windows (down to about 1,250 pixels wide instead of 1,370).
- Small number boxes (transition speed, timing, recovery minutes) are wide enough to read.
- Long messages wrap instead of being cut off, and the file card in the sidebar stays two lines.
- Sample cards on Home show their whole title.

## 0.2.0 (2026-12-22)

SlideHawk becomes a real presentation editor.

- Editing on the slide: select, move, resize, rotate, smart guides, grid and snap, keyboard nudging, and rich text editing with fonts, sizes, colors, bold/italic/underline/strikethrough, alignment, bullets, numbering, indents and shrink-to-fit.
- Insert text boxes, 25 shapes and lines, pictures (file, paste, drag and drop, picture placeholders), icons, tables and six kinds of chart, each with its own editor. A new Insert page gathers them all and reuses pictures already in the presentation.
- Arrange: order, align, distribute, flip, rotate, lock, exact position and size, alt text.
- Slides: 13 layouts, new/duplicate/delete/hide, drag to reorder, sections, change layout, reset. Undo and redo; copy and paste slides and objects between presentations.
- Design page and ribbon: six themes previewed on your own slide, variants, font pairs, custom theme colors, decoration, slide backgrounds and 16:9 / 4:3 slide size.
- Transitions page: every slide's transition, speed and timing at once, apply to many, loop until Esc.
- Files: new `.slidehawk` format; open and save PowerPoint `.pptx`; recent files; drag files onto the window; Open with from Explorer (installer registers `.slidehawk` and offers SlideHawk for `.pptx`); recovery copy after a crash; asks before losing unsaved changes.
- Export to PDF (slides, notes pages, handouts), PNG and JPEG; print slides, notes pages and handouts.
- Slide show: skips hidden slides, automatic timings, looping, type a number to jump, end screen setting. Presenter view uses the same notes size setting.
- Find a slide by its text (Ctrl+F), Ctrl+M for a new slide, Ctrl+S / Ctrl+Shift+S / F12, Ctrl+O, Ctrl+N, Ctrl+P, Ctrl+Shift+E for export.
- A real Settings page: appearance, editing, new-presentation defaults, saving and recovery, slide show and export quality.

## 0.1.1 (2026-11-29)

Polish for smaller windows.

- Slides: the presentation name shortens with "…" instead of running into the buttons, Comment and Share are icon buttons, and the tool strip wraps onto a second line instead of scrolling sideways.
- Speaker notes start at the top of their pane in the Slides and Presenter views.
- Quote slides: less space between the quote mark and the quote.
- Home and Slide Sorter: shorter lines that fit their cards.

## 0.1.0 (2026-11-29)

First preview: the SlideHawk shell in Bytehawk's Hawkline style.

- Hawkline sidebar: New slide, search, Home, Slides, Slide Sorter, Presenter view, Outline, Design, Transitions, Animations, Insert, Templates, Rehearse & record, Share & review, a list of presentations, light/dark mode and Settings.
- Slides (Normal view): thumbnails by section, the slide, speaker notes, a format pane and a tabbed tool strip.
- Slide Sorter with zoom, and Presenter view with the next slide, notes and a timer.
- A full-screen slide show with fade, push, wipe and zoom transitions, black/white screen and keyboard and mouse controls.
- Home: recent presentations, a theme gallery, shortcuts and every layout.
- Four sample presentations in six themes and ten layouts. Editing, saving and opening PowerPoint files are marked coming soon.
