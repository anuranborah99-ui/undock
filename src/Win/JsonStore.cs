using System.Text.Json;
using System.Text.Json.Serialization;
using Undock.Core;

namespace Undock.Win;

public sealed class JsonStore : IStore
{
    public static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    readonly string file;
    readonly Action<string> log;
    public JsonStore(string file, Action<string> log) { this.file = file; this.log = log; }

    public Settings Load()
    {
        foreach (var f in new[] { file, file + ".bak" })
            try { if (File.Exists(f) && JsonSerializer.Deserialize<Settings>(File.ReadAllText(f), Options) is { } s) return s; }
            catch (Exception e) when (e is JsonException or IOException) { log($"Settings file {Path.GetFileName(f)} unreadable: {e.Message}"); }
        return new Settings();
    }

    public void Save(Settings s)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(s, Options));
            if (File.Exists(file)) File.Replace(file + ".tmp", file, file + ".bak"); else File.Move(file + ".tmp", file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log("Could not save settings: " + e.Message); }
    }
}
