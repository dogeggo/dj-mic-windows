using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace MicMini.Desktop;

internal partial class FloatingStatusWindow : Window
{
    public event Action? RestoreRequested;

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

    public void Render(AppSnapshot state, string[] batteries)
    {
        var muted = (Brush)FindResource("TextMuted");
        var accent = (Brush)FindResource("Accent");
        Connection.Text = state.ParametersReady ? "RX 在线" : state.ControlConnected ? "仅设备信息"
            : state.Busy ? "检测中" : "RX 未连接";
        Connection.Foreground = state.ControlConnected ? accent : muted;
        Battery.Text = !state.TransmitterConnected
            ? state.ControlConnected && !state.ParametersReady ? "发射端状态未确认" : "发射端未连接"
            : batteries.Length == 0 ? "发射端在线 · 电量未读取"
            : batteries.Length == 1 ? batteries[0] : $"{batteries.Length} 台发射端 · 悬停查看电量";
        Battery.ToolTip = state.TransmitterConnected && batteries.Length > 0
            ? string.Join('\n', batteries) + "\n电量按设备原始等级 0–7 显示" : null;
        Levels.ToolTip = state.AudioStatus;
        Levels.Opacity = state.AudioAvailable ? 1 : 0.45;
        MainWindow.UpdateMeter(LeftMeter, null, state.PeakLeft, state.AudioAvailable);
        MainWindow.UpdateMeter(RightMeter, null, state.PeakRight, state.AudioAvailable);
        RecordingState.Text = state.IsRecording ? "录音中" : state.AudioAvailable ? "未录音" : "无音频";
        RecordingState.Foreground = RecordingDot.Fill = state.IsRecording ? MainWindow.RecordingBrush : muted;
        Duration.Text = state.IsRecording ? state.RecordingTime : "00:00:00";
    }

    private void DragOrRestore(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) RestoreRequested?.Invoke();
        else if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void Restore_Click(object sender, RoutedEventArgs e) => RestoreRequested?.Invoke();
    private void Hide_Click(object sender, RoutedEventArgs e) => Hide();
}
