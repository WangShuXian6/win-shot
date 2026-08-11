using System.Text.Json;
using WinUIShot.Models;
using Drawing = System.Drawing;

namespace WinUIShot.Services;

public sealed class SettingsService
{
    private readonly string _settingsDirectory;
    private readonly string _settingsFilePath;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true
    };

    public AppSettings Settings { get; private set; }

    public SettingsService()
    {
        _settingsDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinUIShot");

        _settingsFilePath = Path.Combine(_settingsDirectory, "settings.json");

        Directory.CreateDirectory(_settingsDirectory);

        Settings = Load();
        Normalize(Settings);
        Save();
    }

    public void Replace(AppSettings settings)
    {
        Normalize(settings);
        Settings = settings;
        Save();
    }

    public void Save()
    {
        Normalize(Settings);
        var json = JsonSerializer.Serialize(Settings, _jsonOptions);
        File.WriteAllText(_settingsFilePath, json);
    }

    private AppSettings Load()
    {
        try
        {
            if (!File.Exists(_settingsFilePath))
                return new AppSettings();

            var json = File.ReadAllText(_settingsFilePath);
            return JsonSerializer.Deserialize<AppSettings>(json, _jsonOptions) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    private static void Normalize(AppSettings settings)
    {
        settings.JpegQuality = Math.Clamp(settings.JpegQuality, 0, 100);

        if (string.IsNullOrWhiteSpace(settings.DefaultSaveFolder))
        {
            settings.DefaultSaveFolder =
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        }

        if (settings.Hotkey is null)
            settings.Hotkey = new AppHotkey();

        var annotationColor = Drawing.Color.FromArgb(settings.AnnotationColorArgb);
        settings.AnnotationColorArgb = Drawing.Color.FromArgb(
            255,
            annotationColor.R,
            annotationColor.G,
            annotationColor.B).ToArgb();
    }
}
