using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace MicMini.Desktop;

internal partial class FloatingStatusWindow : Window
{
    public event Action? RestoreRequested;
    private DeviceItem[] transmitters = [];

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetWindowLongW(nint hwnd, int index);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int SetWindowLongW(nint hwnd, int index, int value);

    public FloatingStatusWindow(MainWindow main)
    {
        InitializeComponent();
        // An owned window would be minimized along with the console.
        Resources.MergedDictionaries.Add(main.Resources);
        Icon = main.Icon;
        var workArea = SystemParameters.WorkArea;
        Left = Math.Max(workArea.Left, workArea.Right - Width - 20);
        Top = workArea.Top + 20;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // WPF requires WindowStyle.None for transparency. Mark only this HWND as
        // a tool window before it is shown so the shell excludes it from Alt+Tab.
        const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000;
        var hwnd = new WindowInteropHelper(this).Handle;
        var style = GetWindowLongW(hwnd, GWL_EXSTYLE);
        SetWindowLongW(hwnd, GWL_EXSTYLE, (style | WS_EX_TOOLWINDOW) & ~WS_EX_APPWINDOW);
    }

    public void Render(AppSnapshot state)
    {
        var muted = (Brush)FindResource("TextMuted");
        var accent = (Brush)FindResource("Accent");
        var rx = state.ParametersReady ? state.Devices.FirstOrDefault(d => d.Role == "RX") : null;
        Connection.Text = rx?.IsUsbPoweredReceiver == true ? "在线 · USB"
            : state.ParametersReady ? "在线" : state.ControlConnected ? "仅设备信息"
            : state.Busy ? "检测中" : "未连接";
        Connection.Foreground = state.ControlConnected ? accent : muted;
        UpdateBatteries(state, rx?.Battery);
        Levels.ToolTip = state.AudioStatus;
        Levels.Opacity = state.AudioAvailable ? 1 : 0.45;
        MainWindow.UpdateMeter(LeftMeter, null, state.PeakLeft, state.AudioAvailable);
        MainWindow.UpdateMeter(RightMeter, null, state.PeakRight, state.AudioAvailable);
        RecordingState.Text = state.IsRecording ? "录音中" : state.AudioAvailable ? "未录音" : "无音频";
        RecordingState.Foreground = RecordingDot.Fill = state.IsRecording ? MainWindow.RecordingBrush : muted;
        Duration.Text = state.IsRecording ? state.RecordingTime : "00:00:00";
    }

    private void UpdateBatteries(AppSnapshot state, BatteryItem? receiver)
    {
        if (!Equals(ReceiverGauge.Content, receiver))
        {
            ReceiverGauge.Content = receiver;
            ReceiverGauge.Visibility = receiver is null ? Visibility.Collapsed : Visibility.Visible;
            ReceiverGauge.ToolTip = receiver is null ? null : $"RX：{receiver.Details}\n{BatteryItem.ScaleHint}";
        }

        var current = state.TransmitterConnected
            ? state.Devices.Where(d => d.Role != "RX" && d.Battery is not null).ToArray() : [];
        // Keep the item visuals stable while the audio meters refresh every 100 ms.
        if (!transmitters.SequenceEqual(current))
        {
            transmitters = current;
            EmptyTransmitterRole.Visibility = current.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            TransmitterGauges.ItemsSource = current.Length <= 2 ? current : current[..1];
            TransmitterRow.ToolTip = current.Length == 0 ? null
                : string.Join('\n', current.Select(d => $"{d.Role}：{d.Battery!.Details}")) + "\n" + BatteryItem.ScaleHint;
        }
        var single = current.Length == 1 ? current[0].Battery : null;
        Battery.Foreground = (Brush)FindResource(single?.IsLow == true ? "LowBattery" : "TextMuted");
        Battery.Text = current.Length switch
        {
            0 when state.TransmitterConnected => "在线 · 电量未读取",
            0 when state.ControlConnected && !state.ParametersReady => "状态未确认",
            0 => "未连接",
            1 when single?.Level is null => "电量未读取",
            1 when single.IsLow => single.Status,
            1 when single.Charging => "充电中",
            > 2 => $"另有 {current.Length - 1} 台发射端",
            _ => ""
        };
        Battery.Visibility = Battery.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void DragOrRestore(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) RestoreRequested?.Invoke();
        else if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void Restore_Click(object sender, RoutedEventArgs e) => RestoreRequested?.Invoke();
    private void Hide_Click(object sender, RoutedEventArgs e) => Hide();
}
