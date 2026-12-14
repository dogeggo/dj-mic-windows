using System.Text.Json;
using System.Text.Json.Serialization;

namespace MicMini.Desktop;

[JsonConverter(typeof(JsonStringEnumConverter<CloseAction>))]
internal enum CloseAction { Ask, Minimize, Exit }

internal sealed record WindowPreferences(CloseAction OnClose = CloseAction.Ask, bool ShowFloatingBar = true)
{
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MicMiniDesktop", "settings.json");

    public static WindowPreferences Load(string path)
    {
        try
        {
            var settings = JsonSerializer.Deserialize<WindowPreferences>(File.ReadAllText(path));
            if (settings is not null && Enum.IsDefined(settings.OnClose)) return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(this));
            File.Move(temp, path, overwrite: true);
        }
        finally { File.Delete(temp); }
    }
}
