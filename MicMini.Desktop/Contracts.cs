namespace MicMini.Desktop;

public sealed record SettingItem(string Key, string Title, string Description, string[] Options, int? Value, bool Enabled, string Availability);
public sealed record BatteryItem(byte? LevelRaw, bool Charging)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public byte? Level => LevelRaw is <= 7 ? LevelRaw : null;

    internal string Description => (Level is byte level ? $"电量等级 {level}" : "电量未读取") + (Charging ? " · 充电中" : "");
}
public sealed record DeviceItem(string Name, string Role, string Status, string Detail, BatteryItem? Battery = null);
public sealed record AppSnapshot(
    string ConnectionTitle, string ConnectionDetail, bool ControlConnected,
    string AudioStatus, bool AudioAvailable, bool IsRecording, double PeakLeft, double PeakRight,
    string RecordingTime, string RecordingPath, string Firmware, string Serial,
    IReadOnlyList<DeviceItem> Devices, IReadOnlyList<SettingItem> Settings,
    IReadOnlyList<string> Logs, bool Busy = false, bool ParametersReady = false, bool TransmitterConnected = false)
{
    public bool CanStartRecording => AudioAvailable && TransmitterConnected && !IsRecording && !Busy;
}
