using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using SlideHawk.Models;

namespace SlideHawk.Services;

public static class DocJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = false,
    };

    public static readonly JsonSerializerOptions Pretty = new(Options) { WriteIndented = true };

    public static string Serialize(Presentation p) => JsonSerializer.Serialize(p, Options);

    /// <summary>Reads a presentation back; pictures come from <paramref name="media"/> (their bytes aren't in the JSON).</summary>
    public static Presentation Deserialize(string json, IReadOnlyDictionary<string, MediaItem>? media = null)
    {
        var p = JsonSerializer.Deserialize<Presentation>(json, Options) ?? new Presentation();
        if (media != null)
            foreach (var (id, item) in p.Media)
                if (media.TryGetValue(id, out var m)) item.Data = m.Data;
        return p.Renumber();
    }
}

/// <summary>
/// The open presentation: its file, whether it has unsaved changes, and undo/redo. Every change is committed with
/// <see cref="Commit"/>, which keeps a snapshot; Undo and Redo swap in a rebuilt presentation (raising
/// <see cref="Reloaded"/>), so views look slides up again by id afterwards.
/// </summary>
public sealed class DocumentSession
{
    private const int MaxUndo = 120;

    public Presentation Pres { get; private set; }
    public string? FilePath { get; private set; }
    public bool IsDirty { get; private set; }
    /// <summary>Opened from a .pptx (Save asks whether to keep PowerPoint format).</summary>
    public bool IsPowerPoint => FilePath != null && Path.GetExtension(FilePath).Equals(".pptx", StringComparison.OrdinalIgnoreCase);

    private readonly List<string> _undo = [];
    private readonly List<string> _redo = [];
    private string _state;

    /// <summary>Something changed. The argument is the slide that changed, or null when slides were added, removed,
    /// moved or the whole presentation changed.</summary>
    public event Action<string?>? Changed;
    /// <summary>The presentation object was replaced (undo, redo, revert).</summary>
    public event Action? Reloaded;
    /// <summary>The file name or the unsaved-changes flag changed.</summary>
    public event Action? StatusChanged;

    public DocumentSession(Presentation p, string? path = null)
    {
        Pres = p.Renumber();
        FilePath = path;
        _state = DocJson.Serialize(Pres);
    }

    public string DisplayName => FilePath != null ? Path.GetFileNameWithoutExtension(FilePath) : (string.IsNullOrWhiteSpace(Pres.Title) ? "Presentation" : Pres.Title);

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    /// <summary>Records the current state as one undo step and tells the views. Pass the slide that changed when only
    /// one slide did (faster refresh).</summary>
    public void Commit(string? slideId = null)
    {
        Pres.Renumber();
        foreach (var s in Pres.Slides) if (s.Animations.Count > 0) Animations.Prune(s);
        if (Pres.Comments.Count > 0)
        {
            var ids = Pres.Slides.Select(s => s.Id).ToHashSet();
            Pres.Comments.RemoveAll(c => !ids.Contains(c.SlideId));
        }
        var json = DocJson.Serialize(Pres);
        if (json == _state) { Changed?.Invoke(slideId); return; }
        _undo.Add(_state);
        if (_undo.Count > MaxUndo) _undo.RemoveAt(0);
        _redo.Clear();
        _state = json;
        Pres.Edited = DateTime.Now;
        SetDirty(true);
        Changed?.Invoke(slideId);
    }

    public bool Undo()
    {
        if (_undo.Count == 0) return false;
        _redo.Add(_state);
        _state = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        Restore();
        return true;
    }

    public bool Redo()
    {
        if (_redo.Count == 0) return false;
        _undo.Add(_state);
        _state = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        Restore();
        return true;
    }

    private void Restore()
    {
        var media = Pres.Media;
        Pres = DocJson.Deserialize(_state, media);
        // Pictures added later and then undone are still kept, so redo can bring them back.
        foreach (var (id, m) in media) Pres.Media.TryAdd(id, m);
        SetDirty(true);
        Reloaded?.Invoke();
    }

    /// <summary>Replaces the whole presentation (restoring an earlier version) as one undo step.</summary>
    public void ReplaceWith(Presentation other)
    {
        var media = Pres.Media;
        _undo.Add(_state);
        if (_undo.Count > MaxUndo) _undo.RemoveAt(0);
        _redo.Clear();
        Pres = DocJson.Deserialize(DocJson.Serialize(other), other.Media).Renumber();
        foreach (var (id, m) in media) Pres.Media.TryAdd(id, m);
        _state = DocJson.Serialize(Pres);
        SetDirty(true);
        Reloaded?.Invoke();
    }

    public void MarkSaved(string path)
    {
        FilePath = path;
        SetDirty(false);
    }

    private void SetDirty(bool dirty)
    {
        IsDirty = dirty;
        StatusChanged?.Invoke();
    }

    /// <summary>Forgets the undo history (after opening a different file into this session is not done; used by tests).</summary>
    public void ClearHistory() { _undo.Clear(); _redo.Clear(); _state = DocJson.Serialize(Pres); }
}
