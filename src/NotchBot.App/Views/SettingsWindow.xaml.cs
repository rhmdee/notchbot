using System.Windows;
using NotchBot.App.Native;
using NotchBot.Core.Config;

namespace NotchBot.App.Views;

public partial class SettingsWindow : Window
{
    public AppConfig UpdatedConfig { get; private set; }

    public SettingsWindow(AppConfig current, IReadOnlyList<MonitorBounds> monitors)
    {
        InitializeComponent();
        UpdatedConfig = new AppConfig
        {
            Port = current.Port,
            MonitorIndex = current.MonitorIndex,
            RunAtStartup = current.RunAtStartup,
            EnableCursorFollow = current.EnableCursorFollow,
            EnableHighLoadDizzy = current.EnableHighLoadDizzy,
            HighLoadCpuThreshold = current.HighLoadCpuThreshold,
            HighLoadRamThreshold = current.HighLoadRamThreshold,
            ShowIdleClockAndBattery = current.ShowIdleClockAndBattery,
            CliPromptCommand = current.CliPromptCommand,
            AccentColorHex = current.AccentColorHex
        };

        foreach (var m in monitors)
        {
            MonitorCombo.Items.Add($"Monitor {m.Index + 1} ({(int)m.Width}x{(int)m.Height}){(m.IsPrimary ? " · Primary" : "")}");
        }
        MonitorCombo.SelectedIndex = Math.Clamp(current.MonitorIndex, 0, Math.Max(0, monitors.Count - 1));
        PortBox.Text = current.Port.ToString();
        CliBox.Text = current.CliPromptCommand;
        StartupCheck.IsChecked = current.RunAtStartup;
        CursorFollowCheck.IsChecked = current.EnableCursorFollow;
        IdleStatusCheck.IsChecked = current.ShowIdleClockAndBattery;
        HighLoadCheck.IsChecked = current.EnableHighLoadDizzy;
        CpuThresholdBox.Text = current.HighLoadCpuThreshold.ToString();
        RamThresholdBox.Text = current.HighLoadRamThreshold.ToString();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (int.TryParse(PortBox.Text.Trim(), out int port) && port is >= 1024 and <= 65535)
        {
            UpdatedConfig.Port = port;
        }
        if (int.TryParse(CpuThresholdBox.Text.Trim(), out int cpuThr))
        {
            UpdatedConfig.HighLoadCpuThreshold = Math.Clamp(cpuThr, 50, 100);
        }
        if (int.TryParse(RamThresholdBox.Text.Trim(), out int ramThr))
        {
            UpdatedConfig.HighLoadRamThreshold = Math.Clamp(ramThr, 50, 100);
        }
        UpdatedConfig.MonitorIndex = Math.Max(0, MonitorCombo.SelectedIndex);
        UpdatedConfig.CliPromptCommand = CliBox.Text.Trim();
        UpdatedConfig.RunAtStartup = StartupCheck.IsChecked == true;
        UpdatedConfig.EnableCursorFollow = CursorFollowCheck.IsChecked == true;
        UpdatedConfig.ShowIdleClockAndBattery = IdleStatusCheck.IsChecked == true;
        UpdatedConfig.EnableHighLoadDizzy = HighLoadCheck.IsChecked == true;

        DialogResult = true;
        Close();
    }
}
