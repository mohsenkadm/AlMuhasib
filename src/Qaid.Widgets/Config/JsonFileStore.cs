using System.IO;
using System.Text.Json;

namespace Qaid.Widgets.Config;

internal static class JsonFileStore
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static T? Read<T>(string path)
    {
        if (!File.Exists(path))
            return default;

        for (var i = 0; i < 4; i++)
        {
            try
            {
                var json = File.ReadAllText(path);
                return JsonSerializer.Deserialize<T>(json, Options);
            }
            catch (IOException)
            {
                Thread.Sleep(40);
            }
            catch
            {
                return default;
            }
        }

        return default;
    }

    public static void Write<T>(string path, T value)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        var json = JsonSerializer.Serialize(value, Options);
        var temp = path + ".tmp";
        File.WriteAllText(temp, json);
        File.Copy(temp, path, overwrite: true);
        try { File.Delete(temp); } catch { /* ignore */ }
    }
}
