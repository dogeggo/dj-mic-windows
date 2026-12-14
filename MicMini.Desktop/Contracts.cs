namespace MicMini.Desktop;

public sealed record SettingItem(string Key, string Title, string Description, string[] Options, int? Value, bool Enabled, string Availability);
public sealed record BatteryItem(byte? LevelRaw, bool Charging)
{
    // The wire scale runs from 1 (full) to 7 (about to shut down).
    // Zero is not a usable reading, e.g. on a USB-powered Mic Mini 2 RX.
    [System.Text.Json.Serialization.JsonIgnore]
    public byte? Level => LevelRaw is >= 1 and <= 7 ? (byte)(8 - LevelRaw.Value) : null;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsLow => Level is 1 or 2;

    internal string Status => Level switch { 7 => "满电", 2 => "低电量", 1 => "电量极低", _ => "" };
    internal string Label => (Level is byte level ? $"等级 {level}" : "未读取")
        + (Status.Length == 0 ? "" : " · " + Status) + (Charging ? " · 充电中" : "");
    internal string Description => "电量" + Label;
    internal string Details => LevelRaw is null ? Description : $"{Description}（设备原始值 {LevelRaw}）";
    internal const string ScaleHint = "显示等级 1–7，等级越高电量越多。1、2 级为低电量，灰色空电池表示没有有效读数。";
}
public sealed record DeviceItem(string Name, string Role, string Status, string Detail, BatteryItem? Battery = null)
{
    internal bool IsUsbPoweredReceiver { get; private init; }

    internal static DeviceItem ForReceiver(string? productName, string detail, byte levelRaw, bool charging)
    {
        // Use the RX product identity (selector 0). The USB interface and a zero
        // reading alone cannot distinguish a dongle from a battery-powered RX.
        var model = productName?.Trim();
        var usbPowered = string.Equals(model, "DJI Mic Mini 2", StringComparison.OrdinalIgnoreCase);
        // Identity and status can arrive separately. Avoid flashing an empty
        // battery during discovery, but keep actual readings on other models.
        var pending = string.IsNullOrEmpty(model) && levelRaw == 0 && !charging;
        return new DeviceItem(string.IsNullOrEmpty(model) ? "DJI 接收端" : model, "RX",
            usbPowered ? "USB 接收端 · 参数在线" : "参数在线", detail,
            usbPowered || pending ? null : new BatteryItem(levelRaw, charging))
        {
            IsUsbPoweredReceiver = usbPowered
        };
    }
}
public sealed record AppSnapshot(
    string ConnectionTitle, string ConnectionDetail, bool ControlConnected,
    string AudioStatus, bool AudioAvailable, bool IsRecording, double PeakLeft, double PeakRight,
    string RecordingTime, string RecordingPath, string Firmware, string Serial,
    IReadOnlyList<DeviceItem> Devices, IReadOnlyList<SettingItem> Settings,
    IReadOnlyList<string> Logs, bool Busy = false, bool ParametersReady = false, bool TransmitterConnected = false)
{
    public bool CanStartRecording => AudioAvailable && TransmitterConnected && !IsRecording && !Busy;
}
