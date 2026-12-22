using System.Text.Json;

namespace GeoGuesser.Core;

public static class Storage
{
    private static readonly JsonSerializerOptions Opts = new() { WriteIndented = true };

    public static string Serialize(object value) => JsonSerializer.Serialize(value, Opts);

    public static T Clone<T>(T value) where T : notnull => JsonSerializer.Deserialize<T>(Serialize(value))!;

    public static void Save(string path, object value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, Serialize(value));
        File.Move(tmp, path, true);
    }

    public static T Load<T>(string path) where T : new() =>
        File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) ?? new T() : new T();
}
