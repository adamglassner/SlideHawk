using System.IO;
using System.Text.Json;

namespace SlideHawk.Services;

public static class AppTheme
{
    public const string System = "System";
    public const string Light = "Light";
    public const string Dark = "Dark";
}

public sealed class RecentFile
{
    public string Path { get; set; } = "";
    public DateTime Opened { get; set; }
}

/// <summary>Per-user preferences saved to %AppData%\SlideHawk\settings.json.</summary>
public sealed class AppSettings
{
    public string Theme { get; set; } = AppTheme.System;

    // Window position and size, restored on the next start.
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public bool WindowMaximized { get; set; }

    // Editor
    public bool SpellCheck { get; set; } = true;
    public bool ShowGridlines { get; set; }
    public bool SnapToGrid { get; set; }
    public bool SmartGuides { get; set; } = true;
    public bool ShowNotes { get; set; } = true;
    public bool ShowFormatPane { get; set; } = true;

    // New presentations
    public string DefaultTheme { get; set; } = "Ember";
    public bool DefaultWidescreen { get; set; } = true;
    public string Author { get; set; } = Environment.UserName;

    // Saving
    public bool AutoRecover { get; set; } = true;
    public int AutoRecoverMinutes { get; set; } = 3;
    public bool SavePptxByDefault { get; set; }
    public List<RecentFile> RecentFiles { get; set; } = new();

    // Slide show
    public double PresenterNotesSize { get; set; } = 17;
    public bool EndWithBlackSlide { get; set; } = true;
    public bool ShowSlideShowHints { get; set; } = true;

    // Export
    public int ExportDpi { get; set; } = 144;

    public void AddRecent(string path)
    {
        RecentFiles.RemoveAll(r => string.Equals(r.Path, path, StringComparison.OrdinalIgnoreCase));
        RecentFiles.Insert(0, new RecentFile { Path = path, Opened = DateTime.Now });
        if (RecentFiles.Count > 20) RecentFiles.RemoveRange(20, RecentFiles.Count - 20);
        Save();
    }

    public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SlideHawk");
    private static string FilePath => Path.Combine(Root, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch
        {
            // Corrupt or unreadable settings fall back to defaults.
        }
        return new AppSettings();
    }

    public void Save()
    {
        if (SelfTest.IsRunning || Screenshots.IsRunning) return; // automated runs never touch real settings
        try
        {
            Directory.CreateDirectory(Root);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // Settings are a convenience; never crash over them.
        }
    }
}
