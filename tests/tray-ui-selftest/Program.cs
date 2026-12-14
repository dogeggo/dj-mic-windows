using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MicMini.Desktop;
using MicMini.Desktop.Services;
using Forms = System.Windows.Forms;

internal static class Program
{
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetWindowLongW(nint hwnd, int index);

    private static bool IsToolWindow(Window window)
    {
        const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000;
        var styles = GetWindowLongW(new WindowInteropHelper(window).Handle, GWL_EXSTYLE);
        return (styles & (WS_EX_TOOLWINDOW | WS_EX_APPWINDOW)) == WS_EX_TOOLWINDOW;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        var checks = 0;
        void Check(bool condition, string name) { if (!condition) throw new Exception(name); checks++; }
        var path = Path.Combine(Path.GetTempPath(), "MicMini-tray-" + Guid.NewGuid().ToString("N"), "settings.json");
        void Preview(FrameworkElement element, string name)
        {
            if (!args.Contains("--preview")) return;
            element.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)element.ActualWidth, (int)element.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(element);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create($"preview-{name}.png");
            encoder.Save(file);
        }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        MainWindow NewWindow() => new(path) { ShowActivated = false, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000 };
        var window = NewWindow();
        using var service = new TrayIconService(window);
        var icon = (Forms.NotifyIcon)typeof(TrayIconService).GetField("tray", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(service)!;
        var menu = icon.ContextMenuStrip!.Items;
        var quit = menu.Cast<Forms.ToolStripItem>().Single(item => item.Text == "退出程序");
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        AppSnapshot State(params DeviceItem[] devices) => new("离线界面验证", "合成状态", true, "未初始化音频", false, false,
            0, 0, "00:00:00", "", "", "", devices, [], [], ParametersReady: true, TransmitterConnected: devices.Any(d => d.Role != "RX" && d.Battery != null));
        var tx = new DeviceItem("测试发射端", "TX 1", "已连接", "合成状态", new(4, true));
        try
        {
            window.Show();
            var snapshot = State(new("测试接收端", "RX", "在线", ""), tx);
            window.Render(snapshot); window.UpdateLayout(); service.Update(snapshot);
            var cards = (Panel)window.FindName("DeviceCards");
            var bars = Children(cards).OfType<ProgressBar>().ToArray();
            Check(bars.Length == 1 && bars[0].Value == 4 && bars[0].Maximum == 7, "TX raw battery level renders in a dedicated bar");
            Check(icon.Visible && icon.Icon is not null, "real tray icon and resource initialized");
            Check(icon.Text.Contains("TX 1：电量等级 4 · 充电中") && !icon.Text.Contains('%'), "hover text displays raw battery and charging without a fabricated percentage");
            window.WindowState = WindowState.Minimized;
            Check(!window.IsVisible && icon.Visible, "minimize hides the window and preserves the tray icon");
            var bar = app.Windows.OfType<FloatingStatusWindow>().Single();
            Check(bar.IsVisible && bar.Topmost && !bar.ShowInTaskbar && !bar.ShowActivated, "floating bar stays on top without taking focus or a taskbar slot");
            Check(IsToolWindow(bar) && !IsToolWindow(window), "only the native floating window opts out of Alt+Tab");
            ProgressBar[] Gauges(DependencyObject container)
            {
                bar.UpdateLayout();
                return Children(container).OfType<ProgressBar>().ToArray();
            }
            Check(bar.Heading.TextWrapping == TextWrapping.NoWrap && bar.Connection.Parent == bar.Heading &&
                bar.Heading.Inlines.FirstInline is System.Windows.Documents.Run { Text: "MIC MINI" } &&
                bar.Connection.Text == "RX 在线", "brand and RX status share a single non-wrapping text line");
            Check(Gauges(bar.TransmitterGauges).Single() is { Value: 4, Maximum: 7 } && bar.Battery.Text == "充电中",
                "floating bar immediately shows the cached TX level and charging state");
            var rx = snapshot.Devices[0] with { Battery = new(5, false) };
            var recording = State(rx, tx) with { AudioAvailable = true, PeakLeft = 0.1, PeakRight = 0.01,
                IsRecording = true, RecordingTime = "00:01:23" };
            service.Update(recording);
            Check(bar.ReceiverGauge.IsVisible && Gauges(bar.ReceiverGauge).Single() is { Value: 5, Maximum: 7 } &&
                icon.Text.Contains("RX：电量等级 5") && icon.Text.Contains("TX 1：电量等级 4"), "RX and TX show independent raw readings");
            window.Render(recording);
            Check(Children(cards).OfType<ProgressBar>().Select(b => b.Value).SequenceEqual([5d, 4d]),
                "console also shows separate RX and TX batteries");
            Check(bar.RecordingState.Text == "录音中" && bar.Duration.Text == "00:01:23", "floating bar shows recording state and duration");
            Check(Math.Abs(bar.LeftMeter.Value - 200.0 / 3) < 0.01 && Math.Abs(bar.RightMeter.Value - 100.0 / 3) < 0.01,
                "both meters follow the console dBFS scale");
            Preview(bar, "floating");
            service.Update(State(tx with { Battery = new(2, false) }));
            Check(icon.Text.Contains("电量等级 2") && !icon.Text.Contains("充电中"), "battery and charging still update while minimized");
            Check(!bar.ReceiverGauge.IsVisible && Gauges(bar.TransmitterGauges).Single().Value == 2 && !bar.Battery.Text.Contains("充电中") &&
                bar.Duration.Text == "00:00:00" && bar.LeftMeter.Value == 0 && bar.RightMeter.Value == 0, "stopped recording and unavailable input clear stale values");
            service.Update(State(rx with { Battery = new(7, true) }, tx, tx with { Role = "TX 2", Battery = new(null, false) }));
            Check(Gauges(bar.TransmitterGauges).Length == 2 && bar.TransmitterRow.ToolTip is string details &&
                details.Contains("TX 1：电量等级 4") && details.Contains("TX 2：电量未读取"), "multi-TX hover distinguishes known and unknown levels");
            Preview(bar, "floating-dual");
            service.Update(State(rx with { Battery = new(0, false) }, tx with { Battery = new(255, false) }));
            Check(Gauges(bar.ReceiverGauge).Single().Value == 0 && bar.ReceiverGauge.ToolTip is string zero && zero.Contains("等级 0") &&
                bar.Battery.Text == "电量未读取" && Gauges(bar.TransmitterGauges).Single().Value == 0, "zero and invalid readings are distinguishable");
            service.Update(State(rx));
            Check(bar.ReceiverGauge.IsVisible && bar.TransmitterGauges.Items.Count == 0 && icon.Text.Contains("发射端未连接"),
                "RX battery alone never counts as a transmitter");
            service.Update(State(rx, tx) with { TransmitterConnected = false, ParametersReady = false });
            Check(!bar.ReceiverGauge.IsVisible && bar.Battery.Text.Contains("未确认") && bar.TransmitterRow.ToolTip == null &&
                !icon.Text.Contains("电量等级"), "cached device information does not claim live battery status");
            service.Update(State());
            Check(bar.Battery.Text.Contains("未连接") && bar.TransmitterRow.ToolTip == null, "TX loss clears visible and hover battery text");
            Click(bar.HideButton);
            Check(!bar.IsVisible && !window.IsVisible && icon.Visible, "hide bar leaves the app in the tray");
            service.Update(recording);
            menu[1].PerformClick();
            Check(bar.IsVisible && bar.Duration.Text == "00:01:23" && menu[1].Text == "隐藏悬浮状态栏", "tray recovers the same live bar");
            Check(IsToolWindow(bar), "restoring the bar from the tray preserves its Alt+Tab exclusion");
            Click(bar.RestoreButton);
            Check(!bar.IsVisible && window.IsVisible, "bar restore button opens console and hides the bar");
            Click(window.FloatingBarButton);
            Check(bar.IsVisible && !window.IsVisible, "console button switches to the floating bar");
            menu[0].PerformClick();
            Check(!bar.IsVisible && window.IsVisible && window.WindowState == WindowState.Normal, "tray open action restores the window");
            snapshot = State(tx with { Battery = new(null, false) });
            service.Update(snapshot); window.Render(snapshot); window.UpdateLayout();
            bars = Children(cards).OfType<ProgressBar>().ToArray();
            Check(bars.Length == 1 && bars[0].Value == 0 && bars[0].Opacity < 1, "missing battery renders a dim empty bar");
            Check(Children(cards).OfType<TextBlock>().Any(t => t.Text == "未读取") && icon.Text.Contains("电量未读取"), "unknown is distinct from zero in both surfaces");
            service.Update(State(tx with { Battery = new(0, false) }));
            Check(icon.Text.Contains("电量等级 0") && !icon.Text.Contains("未读取"), "zero remains a known raw level");
            service.Update(State(tx with { Battery = new(255, false) }));
            Check(icon.Text.Contains("未读取"), "out-of-range data cannot claim a full battery");
            service.Update(State());
            Check(icon.Text.Contains("未连接") && !icon.Text.Contains("等级 4"), "disconnection removes stale hover battery");
            service.Update(State(tx) with { IsRecording = true, RecordingTime = "00:01:23" });
            Check(icon.Text.Contains("正在录音 · 00:01:23"), "recording remains visible in hover text");
            service.Update(State(Enumerable.Range(0, 20).Select(i => tx with { Role = $"TX {i}" }).ToArray()));
            Check(icon.Text.Length <= 127, "multiple targets respect native tooltip length limit");
            var closed = false; var preventClose = true; var closeAttempts = 0;
            window.Closing += (_, e) => { closeAttempts++; e.Cancel = preventClose; };
            window.Closed += (_, _) => closed = true;
            var firmware = new FirmwareWindow(window, ["测试接收端"]) { ShowActivated = false };
            firmware.Show();
            firmware.SetBusy(true, true);
            menu[1].PerformClick();
            quit.PerformClick();
            Check(firmware.IsVisible && window.IsVisible && !bar.IsVisible && closeAttempts == 0, "tray actions cannot hide or close the firmware workflow");
            firmware.SetBusy(false);
            firmware.Close();
            quit.PerformClick();
            Check(!closed && icon.Visible && closeAttempts == 1, "tray exit respects the normal window close guard");
            preventClose = false;
            quit.PerformClick();
            Check(closed && !icon.Visible && !app.Windows.OfType<FloatingStatusWindow>().Any(), "normal tray exit closes both windows and removes the icon");

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "{broken");
            Check(WindowPreferences.Load(path) == new WindowPreferences(), "corrupt preferences default to asking");
            File.WriteAllText(path, """{"OnClose":999}""");
            Check(WindowPreferences.Load(path).OnClose == CloseAction.Ask, "invalid choice cannot trigger exit");
            var exitCode = 0;
            app.Startup += async (_, _) =>
            {
                try
                {
                    var main = NewWindow();
                    await using var controller = new AppController(main);
                    using var tray = new TrayIconService(main);
                    App.ConfigureShutdown(main, controller, tray);
                    main.Show();
                    var finished = new TaskCompletionSource();
                    main.Closed += (_, _) => finished.TrySetResult();

                    void Answer(Action<CloseDialog> choose)
                    {
                        var shown = false;
                        main.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
                        {
                            var dialog = main.OwnedWindows.OfType<CloseDialog>().Single();
                            shown = true;
                            choose(dialog);
                        });
                        main.Close();
                        Check(shown, "Closing opens one owned confirmation dialog");
                    }

                    Answer(dialog =>
                    {
                        Preview(dialog, "close");
                        dialog.RememberChoice.IsChecked = true;
                        dialog.Close();
                    });
                    Check(main.IsVisible && main.IsEnabled && main.Preferences.OnClose == CloseAction.Ask, "closing prompt cancels without saving");
                    Answer(dialog => Click(dialog.MinimizeButton));
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    Check(!main.IsVisible && main.Preferences.OnClose == CloseAction.Ask, "one-time minimize does not change preference");
                    Click(app.Windows.OfType<FloatingStatusWindow>().Single().RestoreButton);
                    Answer(dialog =>
                    {
                        dialog.RememberChoice.IsChecked = true;
                        Click(dialog.MinimizeButton);
                    });
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    Check(!main.IsVisible && WindowPreferences.Load(path).OnClose == CloseAction.Minimize, "remembered minimize is persisted");
                    Click(app.Windows.OfType<FloatingStatusWindow>().Single().RestoreButton);
                    Click(main.PreferencesNav);
                    Check(main.PreferencesPage.IsVisible && main.CloseActionSelector.SelectedIndex == 1, "settings page reflects remembered choice");
                    Preview(main, "preferences");
                    main.ShowFloatingBarCheck.IsChecked = false;
                    main.ShowFloatingBarCheck.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                    main.Close();
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    Check(!main.IsVisible && !app.Windows.OfType<FloatingStatusWindow>().Single().IsVisible, "saved close action can minimize to tray only");
                    tray.RequestExit();
                    await finished.Task.WaitAsync(TimeSpan.FromSeconds(3));
                    Check(!app.Windows.OfType<FloatingStatusWindow>().Any(), "explicit tray exit bypasses saved minimize and completes shutdown");

                    var reopened = NewWindow();
                    await using var nextController = new AppController(reopened);
                    using var nextTray = new TrayIconService(reopened);
                    App.ConfigureShutdown(reopened, nextController, nextTray);
                    reopened.Show();
                    Check(reopened.CloseActionSelector.SelectedIndex == 1 && reopened.ShowFloatingBarCheck.IsChecked == false, "a new window reloads both preferences");
                    Click(reopened.FloatingBarButton);
                    var nextBar = app.Windows.OfType<FloatingStatusWindow>().Single();
                    Check(nextBar.IsVisible, "explicit floating bar works with automatic display disabled");
                    Click(nextBar.RestoreButton);
                    reopened.CloseActionSelector.SelectedIndex = 2;
                    Check(WindowPreferences.Load(path).OnClose == CloseAction.Exit, "users can select direct exit in settings");
                    reopened.CloseActionSelector.SelectedIndex = 0;
                    Check(WindowPreferences.Load(path).OnClose == CloseAction.Ask, "users can restore asking in settings");
                    var exited = new TaskCompletionSource();
                    reopened.Closed += (_, _) => exited.TrySetResult();
                    _ = reopened.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
                    {
                        var dialog = reopened.OwnedWindows.OfType<CloseDialog>().Single();
                        dialog.RememberChoice.IsChecked = true;
                        Click(dialog.ExitButton);
                    });
                    reopened.Close();
                    await exited.Task.WaitAsync(TimeSpan.FromSeconds(3));
                    Check(WindowPreferences.Load(path).OnClose == CloseAction.Exit, "confirmed exit persists before shutdown");
                    var direct = NewWindow();
                    await using var directController = new AppController(direct);
                    using var directTray = new TrayIconService(direct);
                    App.ConfigureShutdown(direct, directController, directTray);
                    direct.Show();
                    var directExit = new TaskCompletionSource();
                    direct.Closed += (_, _) => directExit.TrySetResult();
                    direct.Close();
                    await directExit.Task.WaitAsync(TimeSpan.FromSeconds(3));
                    Check(!direct.IsVisible, "remembered exit closes directly on the next run");
                }
                catch (Exception ex) { Console.Error.WriteLine(ex); exitCode = 1; }
                finally { app.Shutdown(); }
            };
            app.Run();
            if (exitCode != 0) return exitCode;
            Console.WriteLine($"PASS {checks} battery/tray, floating bar and close preference checks; no hardware or recording.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally
        {
            if (!app.Dispatcher.HasShutdownStarted) app.Shutdown();
            if (File.Exists(path)) File.Delete(path);
            if (Directory.Exists(Path.GetDirectoryName(path))) Directory.Delete(Path.GetDirectoryName(path)!);
        }
    }

    private static IEnumerable<DependencyObject> Children(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i); yield return child;
            foreach (var descendant in Children(child)) yield return descendant;
        }
    }
}
