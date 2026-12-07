using System.Text.Json;
using System.Text.Json.Serialization;

namespace MapDrawHelper.Core;

/// <summary>
/// Pure client-side persisted settings for MapDrawHelper.
/// </summary>
public sealed class HelperSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public StabilizerPreset Preset { get; set; } = StabilizerPreset.Medium;

    public bool ShowGuide { get; set; } = true;

    public static string GetDefaultPath()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(appData))
        {
            appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        }

        if (string.IsNullOrWhiteSpace(appData))
        {
            appData = Path.GetTempPath();
        }

        return Path.Combine(appData, "SlayTheSpire2", "MapDrawHelper", "settings.json");
    }

    public static HelperSettings Load(string? customPath = null)
    {
        string path = string.IsNullOrWhiteSpace(customPath) ? GetDefaultPath() : customPath;
        try
        {
            if (!File.Exists(path))
            {
                return new HelperSettings();
            }

            string json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json))
            {
                return new HelperSettings();
            }

            HelperSettings? loaded = JsonSerializer.Deserialize<HelperSettings>(json, JsonOptions);
            if (loaded is null)
            {
                return new HelperSettings();
            }

            if (!Enum.IsDefined(loaded.Preset))
            {
                loaded.Preset = StabilizerPreset.Medium;
            }

            return loaded;
        }
        catch
        {
            return new HelperSettings();
        }
    }

    public void Save(string? customPath = null)
    {
        string path = string.IsNullOrWhiteSpace(customPath) ? GetDefaultPath() : customPath;
        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonSerializer.Serialize(this, JsonOptions);
            File.WriteAllText(path, json);
        }
        catch
        {
            // Ignore persistence errors to keep gameplay uninterrupted.
        }
    }
}
