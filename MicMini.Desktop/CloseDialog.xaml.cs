using System.Windows;

namespace MicMini.Desktop;

internal partial class CloseDialog : Window
{
    public CloseAction Choice { get; private set; }

    public CloseDialog(MainWindow owner)
    {
        InitializeComponent();
        Owner = owner;
        Icon = owner.Icon;
        Resources.MergedDictionaries.Add(owner.Resources);
        MinimizeHint.Text = owner.Preferences.ShowFloatingBar
            ? "最小化后显示悬浮状态栏，录音在后台继续。"
            : "最小化后仅保留系统托盘图标，录音在后台继续。";
    }

    private void Minimize_Click(object sender, RoutedEventArgs e)
    {
        Choice = CloseAction.Minimize;
        DialogResult = true;
    }

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        Choice = CloseAction.Exit;
        DialogResult = true;
    }
}
