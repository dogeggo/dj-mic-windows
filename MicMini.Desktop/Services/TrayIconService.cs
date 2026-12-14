using System.Windows;
using Forms = System.Windows.Forms;

namespace MicMini.Desktop.Services;

/// <summary>Keeps the controller running when the window is minimized; never opens device handles.</summary>
public sealed class TrayIconService : IDisposable
{
    private readonly MainWindow window;
    private readonly Forms.NotifyIcon tray;
    private readonly Forms.ContextMenuStrip menu;
    private readonly System.Drawing.Icon icon;
    private readonly Forms.ToolStripItem floatingMenu;
    private FloatingStatusWindow? floating;
    private AppSnapshot? latest;
    private string[] batteries = [];
    private WindowState restoreState = WindowState.Normal;
    private bool disposed;
    internal bool ExitRequested { get; private set; }

    public TrayIconService(MainWindow window)
    {
        this.window = window;
        var resource = Application.GetResourceStream(new Uri("pack://application:,,,/MicMini.Desktop;component/Assets/dji-mimo.ico"))
            ?? throw new IOException("无法读取托盘图标资源。");
        using (resource.Stream)
        using (var original = new System.Drawing.Icon(resource.Stream)) icon = (System.Drawing.Icon)original.Clone();
        menu = new Forms.ContextMenuStrip();
        menu.Items.Add("打开控制台", null, (_, _) => Restore());
        floatingMenu = menu.Items.Add("显示悬浮状态栏", null, (_, _) =>
        {
            if (floating?.IsVisible == true) floating.Hide();
            else SwitchToBar();
        });
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出程序", null, (_, _) => RequestExit());
        tray = new Forms.NotifyIcon
        {
            Icon = icon, ContextMenuStrip = menu, Text = "Mic Mini Desktop\n正在读取设备电量…", Visible = true
        };
        tray.DoubleClick += (_, _) => Restore();
        window.FloatingBarRequested += SwitchToBar;
        window.StateChanged += OnStateChanged;
        window.Closed += OnClosed;
    }

    public void Update(AppSnapshot snapshot)
    {
        if (disposed) return;
        latest = snapshot;
        batteries = snapshot.Devices.Where(device => device.Battery is not null).Select(device =>
        {
            var battery = device.Battery!;
            var level = battery.LevelRaw is <= 7 ? $"电量等级 {battery.LevelRaw}" : "电量未读取";
            return $"{device.Role}：{level}{(battery.Charging ? " · 充电中" : "")}";
        }).ToArray();
        if (floating?.IsVisible == true) floating.Render(snapshot, batteries);
        var lines = new List<string> { "Mic Mini Desktop" };
        lines.AddRange(batteries.Length == 0 ? ["发射端未连接，电量不可用"] : batteries);
        if (snapshot.IsRecording) lines.Add("正在录音 · " + snapshot.RecordingTime);
        lines.Add("双击打开控制台");
        var text = string.Join('\n', lines);
        // NotifyIcon.Text supports at most 127 characters on this Windows/.NET target.
        if (text.Length > 127) text = text[..126] + "…";
        if (tray.Text != text) tray.Text = text;
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (disposed) return;
        if (window.WindowState == WindowState.Minimized)
        {
            window.Hide();
            if (window.Preferences.ShowFloatingBar) ShowBar();
        }
        else
        {
            restoreState = window.WindowState;
            floating?.Hide();
        }
    }

    private bool CanInteract()
    {
        if (disposed || !window.IsEnabled) return false;
        // A modal dialog owns the current action (including firmware operations).
        var dialog = window.OwnedWindows.Cast<Window>().FirstOrDefault(w => w.IsVisible);
        if (dialog is null) return true;
        dialog.Activate();
        return false;
    }

    private void SwitchToBar()
    {
        if (!CanInteract()) return;
        window.WindowState = WindowState.Minimized;
        if (floating?.IsVisible != true) ShowBar();
    }

    private void ShowBar()
    {
        if (floating is null)
        {
            floating = new FloatingStatusWindow(window);
            floating.RestoreRequested += Restore;
            floating.IsVisibleChanged += (_, e) =>
                floatingMenu.Text = (bool)e.NewValue ? "隐藏悬浮状态栏" : "显示悬浮状态栏";
            floating.Closed += (_, _) => floating = null;
        }
        if (latest is not null) floating.Render(latest, batteries);
        floating.Show();
    }

    private void Restore()
    {
        if (!CanInteract()) return;
        floating?.Hide();
        window.Show();
        window.WindowState = restoreState;
        window.Activate();
    }

    internal void RequestExit()
    {
        if (!CanInteract()) return;
        // Explicit exits skip the preference, but still use the guarded Closing path.
        ExitRequested = true;
        try { window.Close(); }
        finally { ExitRequested = false; }
    }

    private void OnClosed(object? sender, EventArgs e) => Dispose();

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        window.FloatingBarRequested -= SwitchToBar;
        window.StateChanged -= OnStateChanged;
        window.Closed -= OnClosed;
        floating?.Close();
        tray.Visible = false;
        tray.Dispose();
        menu.Dispose();
        icon.Dispose();
    }
}
