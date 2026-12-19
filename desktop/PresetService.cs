using static PiSense.LocalizationService;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace PiSense;

internal sealed record GamePreset(int Version, Guid Id, string Name, JsonObject Settings)
{
    [JsonIgnore] public bool BuiltIn => Id == Guid.Empty;
    [JsonIgnore] public string DisplayName => BuiltIn ? T("Zenless") : Name;
    [JsonIgnore] public string Group => BuiltIn ? T("BuiltIn") : T("Mine");

    // Both fields were absent in the original schema 1 profiles and presets.
    public static void UpgradeMouseSettings(JsonObject settings)
    {
        if (settings.ContainsKey("first_count") || settings.ContainsKey("instant_return")) return;
        settings["first_count"] = false;
        settings["instant_return"] = false;
    }

    // Only game settings travel between PCs and input devices.
    public static JsonObject SettingsOf(JsonObject profile)
    {
        var settings = profile.DeepClone().AsObject();
        foreach (var key in new[] { "schema", "name", "keyboard", "pointer" })
            settings.Remove(key);
        return settings;
    }

    public JsonObject Profile(string keyboard, string pointer)
    {
        var profile = Settings.DeepClone().AsObject();
        profile.Add("schema", 1);
        profile.Add("name", Name);
        profile.Add("keyboard", keyboard);
        profile.Add("pointer", pointer);
        return profile;
    }
}

internal sealed class PresetService(string directory, Action<JsonObject> validateProfile)
{
    readonly List<GamePreset> items = new();
    readonly GamePreset defaultPreset = ReadDefault();
    public IEnumerable<GamePreset> Items => items.OrderByDescending(p => p.BuiltIn).ThenBy(p => p.Name);
    string FilePath(Guid id) => Path.Combine(directory, $"{id:N}.json");

    static GamePreset ReadDefault()
    {
        using var resource = typeof(GamePreset).Assembly.GetManifestResourceStream("ZenlessZoneZero")!;
        var preset = JsonSerializer.Deserialize<GamePreset>(resource);
        return preset is { BuiltIn: true } ? preset : throw new InvalidDataException(T("BadDefault"));
    }

    void Validate(GamePreset preset)
    {
        if (preset.Version != 1 || preset.Settings == null)
            throw new InvalidDataException(T("BadPreset"));
        GamePreset.UpgradeMouseSettings(preset.Settings);
        if (string.IsNullOrWhiteSpace(preset.Name) || preset.Name.Length > 64 ||
            preset.Name != preset.Name.Trim() || preset.Name.Any(char.IsControl))
            throw new InvalidDataException(T("NameLength"));
        if (items.Any(p => p.Id != preset.Id && StringComparer.OrdinalIgnoreCase.Equals(p.Name, preset.Name)))
            throw new InvalidDataException(T("DuplicateName"));
        validateProfile(preset.Profile("", ""));
    }

    public List<string> Load()
    {
        items.Clear();
        Validate(defaultPreset);
        items.Add(defaultPreset);

        var errors = new List<string>();
        try
        {
            if (!Directory.Exists(directory)) return errors;
            foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
            {
                try
                {
                    var preset = JsonSerializer.Deserialize<GamePreset>(File.ReadAllText(path));
                    if (preset == null || !StringComparer.OrdinalIgnoreCase.Equals(path, FilePath(preset.Id)))
                        throw new InvalidDataException(T("BadId"));
                    if (preset.BuiltIn && preset.Name != defaultPreset.Name)
                        throw new InvalidDataException(T("BadName"));
                    Validate(preset);
                    if (preset.BuiltIn) items.Remove(defaultPreset);
                    items.Add(preset);
                }
                catch (Exception ex) { errors.Add($"{Path.GetFileName(path)} · {ex.Message}"); }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { errors.Add(ex.Message); }
        return errors;
    }

    public GamePreset? Match(JsonObject profile)
    {
        var settings = GamePreset.SettingsOf(profile);
        var matches = Items.Where(p => JsonNode.DeepEquals(p.Settings, settings)).ToList();
        return matches.Find(p => p.Name == profile["name"]?.ToString()) ?? matches.FirstOrDefault();
    }

    public GamePreset Save(string name, JsonObject settings, GamePreset? original = null)
    {
        if (original != null && (!items.Contains(original) || (original.BuiltIn && name != original.Name)))
            throw new InvalidOperationException(T("ReadOnly"));
        var preset = new GamePreset(1, original?.Id ?? Guid.NewGuid(), name.Trim(), settings.DeepClone().AsObject());
        Validate(preset);
        Directory.CreateDirectory(directory);
        string path = FilePath(preset.Id);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                JsonSerializer.Serialize(stream, preset, new JsonSerializerOptions { WriteIndented = true });
                stream.Flush(true);
            }
            File.Move(temp, path, overwrite: original != null);
        }
        finally { File.Delete(temp); }
        if (original != null) items.Remove(original);
        items.Add(preset);
        return preset;
    }

    public bool HasOverride(GamePreset? preset) =>
        preset is { BuiltIn: true } && preset != defaultPreset && items.Contains(preset);

    public GamePreset RestoreDefault(GamePreset preset)
    {
        if (!HasOverride(preset))
            throw new InvalidOperationException(T("NoDefault"));
        File.Delete(FilePath(preset.Id));
        items.Remove(preset);
        items.Add(defaultPreset);
        return defaultPreset;
    }

    public void Delete(GamePreset preset)
    {
        if (preset.BuiltIn || !items.Contains(preset))
            throw new InvalidOperationException(T("CannotDelete"));
        File.Delete(FilePath(preset.Id));
        items.Remove(preset);
    }
}
