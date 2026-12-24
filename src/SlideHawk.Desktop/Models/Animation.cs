namespace SlideHawk.Models;

public enum AnimCategory { Entrance, Emphasis, Exit }

public enum AnimEffect
{
    // Entrance
    Appear, Fade, FlyIn, FloatIn, Wipe, Zoom, Grow, Bounce, Swivel,
    // Emphasis
    Pulse, Teeter, Spin, GrowShrink, Transparency, ColorPulse,
    // Exit
    Disappear, FadeOut, FlyOut, FloatOut, WipeOut, ZoomOut, Shrink,
}

public enum AnimStart { OnClick, WithPrevious, AfterPrevious }

public enum AnimDirection { Bottom, Left, Right, Top }

/// <summary>One animation on one element of a slide. A slide plays its animations in list order.</summary>
public sealed class SlideAnimation
{
    public string Id { get; set; } = Ids.New();
    public string ElementId { get; set; } = "";
    public AnimEffect Effect { get; set; } = AnimEffect.Fade;
    public AnimStart Start { get; set; } = AnimStart.OnClick;
    public AnimDirection Direction { get; set; } = AnimDirection.Bottom;
    /// <summary>Seconds.</summary>
    public double Duration { get; set; } = 0.5;
    /// <summary>Seconds after its start.</summary>
    public double Delay { get; set; }
    /// <summary>How many times an emphasis effect plays.</summary>
    public int Repeat { get; set; } = 1;

    public AnimSettings Clone() => new() { Effect = Effect, Start = Start, Direction = Direction, Duration = Duration, Delay = Delay, Repeat = Repeat };
}

/// <summary>An animation's settings without its element, for copying with the Animation Painter.</summary>
public sealed class AnimSettings
{
    public AnimEffect Effect { get; set; }
    public AnimStart Start { get; set; }
    public AnimDirection Direction { get; set; }
    public double Duration { get; set; }
    public double Delay { get; set; }
    public int Repeat { get; set; }
}

/// <summary>A group of animations that start together: one click (or the slide arriving) and everything with or after it.</summary>
public sealed class AnimStep
{
    public List<(SlideAnimation Anim, double Begin)> Items { get; } = [];
    public bool OnClick { get; init; }
    public double Length => Items.Count == 0 ? 0 : Items.Max(i => i.Begin + i.Anim.Delay + i.Anim.Duration * Math.Max(1, i.Anim.Repeat));
}

public static class Animations
{
    public static readonly AnimEffect[] Entrances = [AnimEffect.Appear, AnimEffect.Fade, AnimEffect.FlyIn, AnimEffect.FloatIn, AnimEffect.Wipe, AnimEffect.Zoom, AnimEffect.Grow, AnimEffect.Bounce, AnimEffect.Swivel];
    public static readonly AnimEffect[] Emphases = [AnimEffect.Pulse, AnimEffect.Teeter, AnimEffect.Spin, AnimEffect.GrowShrink, AnimEffect.Transparency, AnimEffect.ColorPulse];
    public static readonly AnimEffect[] Exits = [AnimEffect.Disappear, AnimEffect.FadeOut, AnimEffect.FlyOut, AnimEffect.FloatOut, AnimEffect.WipeOut, AnimEffect.ZoomOut, AnimEffect.Shrink];

    public static AnimCategory Category(AnimEffect e) =>
        Entrances.Contains(e) ? AnimCategory.Entrance : Emphases.Contains(e) ? AnimCategory.Emphasis : AnimCategory.Exit;

    public static bool HasDirection(AnimEffect e) => e is AnimEffect.FlyIn or AnimEffect.FlyOut or AnimEffect.Wipe or AnimEffect.WipeOut or AnimEffect.FloatIn or AnimEffect.FloatOut;

    public static string Name(AnimEffect e) => e switch
    {
        AnimEffect.FlyIn => "Fly in",
        AnimEffect.FloatIn => "Float in",
        AnimEffect.GrowShrink => "Grow/shrink",
        AnimEffect.ColorPulse => "Color pulse",
        AnimEffect.FadeOut => "Fade out",
        AnimEffect.FlyOut => "Fly out",
        AnimEffect.FloatOut => "Float out",
        AnimEffect.WipeOut => "Wipe out",
        AnimEffect.ZoomOut => "Zoom out",
        AnimEffect.Grow => "Grow & turn",
        _ => e.ToString(),
    };

    public static string StartName(AnimStart s) => s switch
    {
        AnimStart.OnClick => "On click",
        AnimStart.WithPrevious => "With previous",
        _ => "After previous",
    };

    /// <summary>Drops animations whose element is gone.</summary>
    public static void Prune(Slide s)
    {
        var ids = s.Elements.Select(e => e.Id).ToHashSet();
        s.Animations.RemoveAll(a => !ids.Contains(a.ElementId));
    }

    /// <summary>
    /// Splits the slide's animations into steps. Animations before the first "on click" one start when the slide
    /// arrives (step 0, OnClick false). "With previous" starts with the one before it; "after previous" starts when
    /// the one before it ends.
    /// </summary>
    public static List<AnimStep> Steps(Slide s)
    {
        var steps = new List<AnimStep>();
        AnimStep? cur = null;
        double prevBegin = 0, prevEnd = 0;
        foreach (var a in s.Animations)
        {
            if (s.Elements.All(e => e.Id != a.ElementId)) continue;
            if (cur == null || a.Start == AnimStart.OnClick)
            {
                cur = new AnimStep { OnClick = a.Start == AnimStart.OnClick };
                steps.Add(cur);
                prevBegin = prevEnd = 0;
            }
            double begin = a.Start == AnimStart.AfterPrevious ? prevEnd : prevBegin;
            if (a.Start == AnimStart.OnClick) begin = 0;
            cur.Items.Add((a, begin));
            prevBegin = begin;
            prevEnd = begin + a.Delay + a.Duration * Math.Max(1, a.Repeat);
        }
        return steps;
    }

    /// <summary>Number of clicks the slide's animations need.</summary>
    public static int Clicks(Slide s) => Steps(s).Count(st => st.OnClick);

    /// <summary>Elements that start hidden because their first animation is an entrance.</summary>
    public static HashSet<string> HiddenAtStart(Slide s)
    {
        var hidden = new HashSet<string>();
        var seen = new HashSet<string>();
        foreach (var a in s.Animations)
        {
            if (!seen.Add(a.ElementId)) continue;
            if (Category(a.Effect) == AnimCategory.Entrance) hidden.Add(a.ElementId);
        }
        return hidden;
    }

    /// <summary>The click number shown next to an animation in the editor (0 = plays when the slide arrives).</summary>
    public static Dictionary<string, int> ClickNumbers(Slide s)
    {
        var map = new Dictionary<string, int>();
        int click = 0;
        foreach (var a in s.Animations)
        {
            if (a.Start == AnimStart.OnClick) click++;
            map[a.Id] = click;
        }
        return map;
    }
}
