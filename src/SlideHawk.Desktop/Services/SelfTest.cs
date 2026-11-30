using System.IO;
using System.Windows;
using System.Windows.Threading;
using SlideHawk.Models;
using SlideHawk.Views;

namespace SlideHawk.Services;

/// <summary>
/// <c>SlideHawk.exe --self-test &lt;file&gt;</c>: opens every page in light and dark mode, every sample deck and slide in
/// every view, plays each deck as a slide show, writes PASS/FAIL lines to the file and exits with the number of failures.
/// Used by CI.
/// </summary>
public static class SelfTest
{
    public static string? OutputFile { get; set; }
    public static bool IsRunning => OutputFile != null;

    private static readonly List<string> Lines = [];
    private static int _failures;

    public static void RecordUnhandled(Exception ex) => Fail("unhandled", ex);

    private static void Pass(string what) => Lines.Add($"PASS  {what}");

    private static void Fail(string what, Exception ex)
    {
        _failures++;
        Lines.Add($"FAIL  {what}: {ex.GetType().Name}: {ex.Message}");
    }

    private static async Task Check(string what, Func<Task> action)
    {
        try { await action(); Pass(what); }
        catch (Exception ex) { Fail(what, ex); }
    }

    private static void Expect(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    public static Task Idle() => Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;

    public static async Task<int> RunAsync(MainWindow window)
    {
        Lines.Add($"SlideHawk {App.VersionText} self-test, {DateTime.Now:yyyy-MM-dd h:mm tt}");

        await Check("sample decks are numbered and sectioned", () =>
        {
            foreach (var deck in SampleDecks.All)
            {
                Expect(deck.Slides.Count > 0, $"{deck.Name} has no slides");
                for (int i = 0; i < deck.Slides.Count; i++)
                {
                    var s = deck.Slides[i];
                    Expect(s.Deck == deck && s.Number == i + 1, $"{deck.Name}: slide {i + 1} numbered {s.Number}");
                    Expect(!string.IsNullOrEmpty(s.Section), $"{deck.Name}: slide {s.Number} has no section");
                    if (s.Layout == SlideLayout.Chart) Expect(s.ChartValues.Length == s.ChartLabels.Length && s.ChartValues.Length > 0, $"{deck.Name}: chart on slide {s.Number} has mismatched labels");
                }
            }
            Expect(Enum.GetValues<SlideLayout>().All(l => SampleDecks.All.SelectMany(d => d.Slides).Any(s => s.Layout == l)), "a layout has no sample slide");
            return Task.CompletedTask;
        });

        foreach (var mode in new[] { AppTheme.Light, AppTheme.Dark })
        {
            App.ApplyTheme(mode);
            foreach (var module in ModuleCatalog.All)
            {
                await Check($"{mode}: {module.Title}", async () =>
                {
                    window.GoTo(module.Key, force: true);
                    await Idle();
                    Expect(window.CurrentPage != null, "no page shown");
                });
            }
            foreach (var deck in SampleDecks.All)
            {
                await Check($"{mode}: Slides view for {deck.Name}", async () =>
                {
                    window.OpenDeck(deck, "slides");
                    await Idle();
                    var view = window.CurrentPage as EditorView ?? throw new InvalidOperationException("Slides view not shown");
                    Expect(view.Deck == deck, "wrong deck");
                    Expect(view.ThumbCount == deck.Slides.Count, $"{view.ThumbCount} thumbnails for {deck.Slides.Count} slides");
                    foreach (var slide in deck.Slides) { view.Select(slide); Expect(view.Selected == slide, $"could not select slide {slide.Number}"); }
                    await Idle();
                    view.Select(deck.Slides[0]);
                    for (int i = 1; i < deck.Slides.Count; i++) view.Next();
                    Expect(view.Selected == deck.Slides[deck.Slides.Count - 1], "Next didn't reach the last slide");
                    view.Next();
                    Expect(view.Selected == deck.Slides[deck.Slides.Count - 1], "Next went past the last slide");
                    view.Previous();
                    Expect(view.Selected.Number == deck.Slides.Count - 1 || deck.Slides.Count == 1, "Previous didn't go back");
                    foreach (var tab in EditorView.Tabs) { view.SetTab(tab); Expect(view.CurrentTab == tab, $"tab {tab} not shown"); }
                    bool notes = view.NotesVisible;
                    view.ToggleNotes();
                    Expect(view.NotesVisible != notes, "notes didn't toggle");
                    view.ToggleNotes();
                    await Idle();
                });
                await Check($"{mode}: Slide Sorter for {deck.Name}", async () =>
                {
                    window.OpenDeck(deck, "sorter");
                    await Idle();
                    var view = window.CurrentPage as SorterView ?? throw new InvalidOperationException("Slide Sorter not shown");
                    Expect(view.ThumbCount == deck.Slides.Count, $"{view.ThumbCount} thumbnails for {deck.Slides.Count} slides");
                    view.Select(deck.Slides[deck.Slides.Count - 1]);
                    view.Zoom(1); view.Zoom(1); view.Zoom(-1); view.Zoom(-1); view.Zoom(-1);
                    Expect(view.ThumbCount == deck.Slides.Count, "zooming lost thumbnails");
                    Expect(view.Selected == deck.Slides[deck.Slides.Count - 1], "zooming lost the selection");
                    await Idle();
                });
                await Check($"{mode}: Presenter view for {deck.Name}", async () =>
                {
                    window.OpenSlide(deck.Slides[0], "presenter");
                    await Idle();
                    var view = window.CurrentPage as PresenterView ?? throw new InvalidOperationException("Presenter view not shown");
                    Expect(view.Current == deck.Slides[0], "didn't start on slide 1");
                    for (int i = 1; i < deck.Slides.Count + 2; i++) view.Next();
                    Expect(view.Current == deck.Slides[deck.Slides.Count - 1], "Next didn't stop at the last slide");
                    view.ToggleTimer();
                    Expect(view.TimerRunning, "timer didn't start");
                    view.ToggleTimer();
                    view.ResetTimer();
                    await Idle();
                });
            }
            await Check($"{mode}: views keep your place", async () =>
            {
                var slide = SampleDecks.All[2].Slides[4];
                window.OpenSlide(slide, "slides");
                await Idle();
                window.GoTo("sorter");
                await Idle();
                Expect((window.CurrentPage as SorterView)?.Selected == slide, "Slide Sorter didn't follow the Slides view");
                window.GoTo("presenter");
                await Idle();
                Expect((window.CurrentPage as PresenterView)?.Current == slide, "Presenter view didn't follow");
            });
            await Check($"{mode}: toast", async () => { Toaster.Soon("Self-test"); await Idle(); });
        }

        foreach (var deck in SampleDecks.All)
        {
            await Check($"slide show for {deck.Name}", async () =>
            {
                var show = window.Present(deck);
                await Idle();
                Expect(show.Current == deck.Slides[0], "didn't start on slide 1");
                for (int i = 1; i < deck.Slides.Count; i++) { show.Next(); await Idle(); }
                Expect(show.Current == deck.Slides[deck.Slides.Count - 1], "didn't reach the last slide");
                show.Next();
                Expect(show.AtEnd, "no end screen after the last slide");
                show.Previous();
                Expect(show.Current == deck.Slides[deck.Slides.Count - 1], "couldn't go back from the end screen");
                show.GoTo(1);
                Expect(show.Current == deck.Slides[0], "GoTo(1) failed");
                show.Close();
                await Idle();
            });
        }

        Lines.Add(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        try { File.WriteAllLines(OutputFile!, Lines); } catch { /* nothing else we can do */ }
        return _failures;
    }
}
