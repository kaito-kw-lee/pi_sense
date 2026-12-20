using System.IO;
using System.Text.Json;

namespace PiSense;

internal static class AppSettings
{
    public static string? Read(string path) => ReadSetting(path, "language");
    public static bool IsDark(string path) => ReadSetting(path, "theme") == "dark";

    static string? ReadSetting(string path, string key)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty(key, out var code)
                && code.ValueKind == JsonValueKind.String) return code.GetString();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return null;
    }

    public static bool Save(string path, string language, bool dark)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(new { language, theme = dark ? "dark" : "light" }));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
