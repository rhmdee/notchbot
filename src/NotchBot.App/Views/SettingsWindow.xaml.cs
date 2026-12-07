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
        HighLoadCheck.IsChecked = current.EnableHighLoadDizzy;
        IdleStatusCheck.IsChecked = current.ShowIdleClockAndBattery;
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
        UpdatedConfig.MonitorIndex = Math.Max(0, MonitorCombo.SelectedIndex);
        UpdatedConfig.CliPromptCommand = CliBox.Text.Trim();
        UpdatedConfig.RunAtStartup = StartupCheck.IsChecked == true;
        UpdatedConfig.EnableCursorFollow = CursorFollowCheck.IsChecked == true;
        UpdatedConfig.EnableHighLoadDizzy = HighLoadCheck.IsChecked == true;
        UpdatedConfig.ShowIdleClockAndBattery = IdleStatusCheck.IsChecked == true;

        DialogResult = true;
        Close();
    }
}
