using System.IO;
using System.Text.Json;

namespace Brisa.Windows;

public sealed class BrisaSettings
{
    public bool LightTheme { get; set; }
    public bool HideRecommendations { get; set; }
    public string Language { get; set; } = "pt";
    public string PreloadMode { get; set; } = "off";
    public double Zoom { get; set; } = 1.0;

    private static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Brisa-Windows", "settings.json");

    public static BrisaSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return new BrisaSettings();
            var json = File.ReadAllText(SettingsPath);
            return JsonSerializer.Deserialize<BrisaSettings>(json) ?? new BrisaSettings();
        }
        catch { return new BrisaSettings(); }
    }

    public void Save()
    {
        var folder = Path.GetDirectoryName(SettingsPath)!;
        Directory.CreateDirectory(folder);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, new JsonSerializerOptions
        {
            WriteIndented = true
        }));
    }

    public BrisaSettings Copy() => new()
    {
        LightTheme = LightTheme,
        HideRecommendations = HideRecommendations,
        Language = Language,
        PreloadMode = PreloadMode,
        Zoom = Zoom
    };
}
