using SlideHawk.Models;

namespace SlideHawk.Services;

/// <summary>Changes to a slide's animations. Each one is a single undo step.</summary>
public static class AnimationOps
{
    public static List<SlideAnimation> Of(Slide s, SlideElement e) => s.Animations.Where(a => a.ElementId == e.Id).ToList();

    /// <summary>Adds an animation to each element. The first starts on a click, the rest with it.</summary>
    public static List<SlideAnimation> Add(DocumentSession doc, Slide s, IEnumerable<SlideElement> elements, AnimEffect effect)
    {
        var added = new List<SlideAnimation>();
        foreach (var e in elements)
        {
            var a = new SlideAnimation
            {
                ElementId = e.Id, Effect = effect, Start = added.Count == 0 ? AnimStart.OnClick : AnimStart.WithPrevious,
                Duration = DefaultDuration(effect),
            };
            s.Animations.Add(a);
            added.Add(a);
        }
        if (added.Count > 0) doc.Commit(s.Id);
        return added;
    }

    /// <summary>Picking an effect in the gallery: changes the element's last animation, or adds one if it has none.</summary>
    public static List<SlideAnimation> Apply(DocumentSession doc, Slide s, IEnumerable<SlideElement> elements, AnimEffect effect)
    {
        var result = new List<SlideAnimation>();
        var fresh = new List<SlideElement>();
        foreach (var e in elements)
        {
            var last = s.Animations.LastOrDefault(a => a.ElementId == e.Id);
            if (last == null) { fresh.Add(e); continue; }
            last.Effect = effect;
            last.Duration = DefaultDuration(effect);
            result.Add(last);
        }
        if (fresh.Count > 0) result.AddRange(Add(doc, s, fresh, effect));
        else if (result.Count > 0) doc.Commit(s.Id);
        return result;
    }

    public static double DefaultDuration(AnimEffect e) => e switch
    {
        AnimEffect.Appear or AnimEffect.Disappear => 0.01,
        AnimEffect.Spin => 2,
        AnimEffect.Bounce => 1.2,
        AnimEffect.Swivel or AnimEffect.Teeter => 1,
        _ => 0.5,
    };

    public static void Update(DocumentSession doc, Slide s, IEnumerable<SlideAnimation> anims, Action<SlideAnimation> change)
    {
        bool any = false;
        foreach (var a in anims) { change(a); any = true; }
        if (any) doc.Commit(s.Id);
    }

    public static void Remove(DocumentSession doc, Slide s, IEnumerable<SlideAnimation> anims)
    {
        var ids = anims.Select(a => a.Id).ToHashSet();
        if (s.Animations.RemoveAll(a => ids.Contains(a.Id)) > 0) doc.Commit(s.Id);
    }

    public static void RemoveAll(DocumentSession doc, Slide s, IEnumerable<SlideElement> elements)
    {
        var ids = elements.Select(e => e.Id).ToHashSet();
        if (s.Animations.RemoveAll(a => ids.Contains(a.ElementId)) > 0) doc.Commit(s.Id);
    }

    /// <summary>Moves an animation earlier (-1) or later (+1) in the order.</summary>
    public static bool Move(DocumentSession doc, Slide s, SlideAnimation a, int delta)
    {
        int i = s.Animations.IndexOf(a), j = i + delta;
        if (i < 0 || j < 0 || j >= s.Animations.Count) return false;
        s.Animations.RemoveAt(i);
        s.Animations.Insert(j, a);
        doc.Commit(s.Id);
        return true;
    }

    /// <summary>Animation Painter: copies the settings of one animation onto other elements.</summary>
    public static void Paint(DocumentSession doc, Slide s, AnimSettings settings, IEnumerable<SlideElement> elements)
    {
        foreach (var e in elements)
        {
            s.Animations.RemoveAll(a => a.ElementId == e.Id);
            s.Animations.Add(new SlideAnimation
            {
                ElementId = e.Id, Effect = settings.Effect, Start = settings.Start, Direction = settings.Direction,
                Duration = settings.Duration, Delay = settings.Delay, Repeat = settings.Repeat,
            });
        }
        doc.Commit(s.Id);
    }

    /// <summary>One click per bullet-like element in reading order: a quick "build" for a slide.</summary>
    public static int BuildSlide(DocumentSession doc, Slide s, AnimEffect effect = AnimEffect.FloatIn)
    {
        s.Animations.Clear();
        foreach (var e in s.Elements.Where(e => !e.Locked && e.Role != "title" && e.Role != "deco").OrderBy(e => e.Y).ThenBy(e => e.X))
            s.Animations.Add(new SlideAnimation { ElementId = e.Id, Effect = effect, Start = AnimStart.OnClick, Duration = DefaultDuration(effect) });
        doc.Commit(s.Id);
        return s.Animations.Count;
    }
}
