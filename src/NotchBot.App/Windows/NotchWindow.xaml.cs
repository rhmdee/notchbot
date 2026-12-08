using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using NotchBot.App.Native;
using NotchBot.App.Views;
using NotchBot.Core.Bridge;
using NotchBot.Core.Config;
using NotchBot.Core.Eyes;
using NotchBot.Core.Modules;

namespace NotchBot.App.Windows;

public enum NotchViewMode { Hidden, IdleCompact, PeekNotification, DragDropTarget, Expanded, CommandPalette }

public partial class NotchWindow : Window
{
    private AppConfig _config;
    private readonly EyeStateMachine _eyeSm = new();
    private readonly AgentStateStore _agentStore = new();
    private readonly LocalBridgeServer _bridge = new();
    private readonly SmtcMediaService _media = new();
    private readonly SystemTelemetryService _telemetry = new();
    private readonly HighLoadDetector _highLoadDetector = new();
    private readonly TimerService _timer = new();
    private readonly ClipboardRingBuffer _clipboard = new(25, 5);
    private readonly FileShelfStore _shelf = new();
    private readonly CliPromptRunner _promptRunner;
    private IReadOnlyList<AppShortcut> _startMenuApps = Array.Empty<AppShortcut>();

    private readonly SpringValue _bodyW = new(220, stiffness: 300, damping: 26);
    private readonly SpringValue _bodyH = new(32, stiffness: 300, damping: 26);

    private NotchViewMode _mode = NotchViewMode.IdleCompact;
    private string _activeTab = "Overview";
    private bool _isPinned;
    private bool _isRenderLoopAttached;
    private DateTime _lastRenderTime = DateTime.UtcNow;
    private DateTime _peekUntil = DateTime.MinValue;
    private DateTime _leaveCollapseAt = DateTime.MaxValue;
    private DateTime _lastTelemetryPoll = DateTime.MinValue;
    private DateTime _lastNoteEdit = DateTime.MinValue;
    private bool _notesDirty;
    private MonitorBounds _currentMonitor;
    private IntPtr _hwnd;
    private HwndSource? _hwndSource;
    private readonly DispatcherTimer _housekeepingTimer;

    private static string NotesFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NotchBot", "notes.txt");
    private static string ShelfTempDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NotchBot", "shelf");

    public NotchWindow()
    {
        InitializeComponent();
        _config = AppConfigStore.Load();
        _eyeSm.EnableCursorFollow = _config.EnableCursorFollow;
        _eyeSm.IdleAccentHex = _config.AccentColorHex;
        _highLoadDetector.Configure(_config.HighLoadCpuThreshold, _config.HighLoadRamThreshold);
        _promptRunner = new CliPromptRunner(_bridge, _agentStore, () => _config);
        _promptRunner.StateChanged += () => Dispatcher.BeginInvoke(RefreshAgentUi);

        var monitors = Win32Interop.GetMonitors();
        _currentMonitor = monitors[Math.Clamp(_config.MonitorIndex, 0, monitors.Count - 1)];

        _timer.Completed += () => Dispatcher.BeginInvoke(() =>
        {
            _eyeSm.SetTimerAlert(true);
            ShowPeek("Timer finished!");
            RefreshTimerUi();
            EnsureRenderLoop();
        });

        _bridge.StatusReceived += payload => Dispatcher.BeginInvoke(() =>
        {
            _agentStore.Upsert(payload, DateTimeOffset.UtcNow);
            RefreshAgentUi();
            if (payload.State is "done" or "waiting_approval" or "error")
            {
                ShowPeek($"{payload.AgentName} · {payload.Message ?? payload.State}");
            }
            EnsureRenderLoop();
        });

        _media.MediaChanged += snap => Dispatcher.BeginInvoke(() =>
        {
            _eyeSm.SetMediaState(snap.IsPlaying, snap.AccentHex);
            RefreshMediaUi(snap);
            EnsureRenderLoop();
        });

        _housekeepingTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _housekeepingTimer.Tick += OnHousekeepingTick;

        Loaded += OnWindowLoaded;
    }

    private async void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        Win32Interop.ApplyToolWindowStyle(_hwnd);
        Win32Interop.RegisterHotKey(_hwnd, Win32Interop.HOTKEY_COMMAND_PALETTE, Win32Interop.MOD_ALT, Win32Interop.VK_SPACE);
        Win32Interop.AddClipboardFormatListener(_hwnd);
        Win32Interop.AddTrayIcon(_hwnd, "NotchBot");

        _hwndSource = HwndSource.FromHwnd(_hwnd);
        _hwndSource?.AddHook(WndProc);

        PositionOnMonitor(_currentMonitor);
        LoadQuickNotes();
        UpdateTabHighlight();
        ApplyIdleStatusPreference();
        RefreshTelemetryUi(_telemetry.Sample());
        UpdateIdleClockText();
        var idleW = _config.ShowIdleClockAndBattery ? 220 : 176;
        _bodyW.Snap(idleW);
        UpdateSilhouettePath(idleW, 32, 11, 15);

        _ = Task.Run(() => _startMenuApps = StartMenuIndexer.Scan());
        await _media.InitializeAsync();
        var (started, err) = await _bridge.StartAsync(_config.Port);
        if (!started)
        {
            AgentMessageText.Text = $"Local bridge port {_config.Port} busy ({err}). Change port in Settings.";
        }

        _housekeepingTimer.Start();
        EnsureRenderLoop();
    }

    private void PositionOnMonitor(MonitorBounds mon)
    {
        _currentMonitor = mon;
        var dpi = VisualTreeHelper.GetDpi(this);
        double monLeftDip = mon.Left / dpi.DpiScaleX;
        double monTopDip = mon.Top / dpi.DpiScaleY;
        double monWidthDip = mon.Width / dpi.DpiScaleX;

        Left = monLeftDip + (monWidthDip - Width) / 2.0;
        Top = monTopDip;
    }

    private void EnsureRenderLoop()
    {
        if (!_isRenderLoopAttached && _mode != NotchViewMode.Hidden)
        {
            _lastRenderTime = DateTime.UtcNow;
            CompositionTarget.Rendering += OnCompositionRendering;
            _isRenderLoopAttached = true;
        }
    }

    private void StopRenderLoop()
    {
        if (_isRenderLoopAttached)
        {
            CompositionTarget.Rendering -= OnCompositionRendering;
            _isRenderLoopAttached = false;
        }
    }

    private void OnCompositionRendering(object? sender, EventArgs e)
    {
        var now = DateTime.UtcNow;
        var dt = (now - _lastRenderTime).TotalSeconds;
        _lastRenderTime = now;

        var w = _bodyW.Step(dt);
        var h = _bodyH.Step(dt);
        double ear = h > 60 ? 14 : 11;
        double rBot = h > 60 ? 22 : 15;
        UpdateSilhouettePath(w, h, ear, rBot);

        var idleSec = Win32Interop.GetUserIdleSeconds();
        var eyeState = _eyeSm.Tick(dt, idleSec);

        if (_mode == NotchViewMode.IdleCompact) IdleEyes.UpdateState(eyeState);
        else if (_mode == NotchViewMode.PeekNotification) PeekEyes.UpdateState(eyeState);
        else if (_mode == NotchViewMode.Expanded) ExpandedEyes.UpdateState(eyeState);
        else if (_mode == NotchViewMode.CommandPalette) CmdEyes.UpdateState(eyeState);

        if (!eyeState.NeedsAnimationFrame && _bodyW.IsSettled && _bodyH.IsSettled)
        {
            StopRenderLoop();
        }
    }

    private void OnHousekeepingTick(object? sender, EventArgs e)
    {
        var now = DateTime.UtcNow;

        // 1. Fullscreen auto-hide check
        bool fs = Win32Interop.IsFullscreenAppActive(_hwnd, _currentMonitor);
        if (fs && _mode != NotchViewMode.Hidden)
        {
            SetMode(NotchViewMode.Hidden);
            return;
        }
        if (!fs && _mode == NotchViewMode.Hidden)
        {
            SetMode(NotchViewMode.IdleCompact);
        }
        if (_mode == NotchViewMode.Hidden) return;

        // 2. Cursor tracking & dwell-hover gate
        var pt = Win32Interop.GetCursorPosition();
        var dpi = VisualTreeHelper.GetDpi(this);
        double cx = (Left + Width / 2.0) * dpi.DpiScaleX;
        double cy = (Top + 18.0) * dpi.DpiScaleY;
        double dx = (pt.X - cx) / dpi.DpiScaleX;
        double dy = (pt.Y - cy) / dpi.DpiScaleY;
        bool insideIdlePill = Math.Abs(dx) <= (_config.ShowIdleClockAndBattery ? 118 : 95) && dy >= -18 && dy <= 24;

        _eyeSm.UpdateCursor(dx, dy, insideIdlePill, 0.033);
        if (_mode == NotchViewMode.IdleCompact && _eyeSm.ShouldDwellExpand)
        {
            _eyeSm.ResetDwell();
            SetMode(NotchViewMode.Expanded);
        }
        if (_config.EnableCursorFollow && Math.Abs(dx) < 500 && Math.Abs(dy) < 350)
        {
            EnsureRenderLoop();
        }

        // 3. Peek expiry & hover-leave collapse
        if (_mode == NotchViewMode.PeekNotification && now >= _peekUntil)
        {
            SetMode(NotchViewMode.IdleCompact);
        }
        if (_mode == NotchViewMode.Expanded && !_isPinned && now >= _leaveCollapseAt && !QuickNotesBox.IsFocused)
        {
            _leaveCollapseAt = DateTime.MaxValue;
            SetMode(NotchViewMode.IdleCompact);
        }

        // 4. Timer tick
        if (_timer.IsRunning)
        {
            _timer.Tick(0.033);
            RefreshTimerUi();
        }

        // 5. Periodic 1s / 8s housekeeping (clock, TTL expiry, adaptive telemetry, debounced notes)
        if (_notesDirty && (now - _lastNoteEdit).TotalMilliseconds >= 500)
        {
            SaveQuickNotes();
        }

        var pollInterval = (_mode == NotchViewMode.Expanded) ? 1.0 : 8.0;
        if ((now - _lastTelemetryPoll).TotalSeconds >= pollInterval)
        {
            var elapsed = Math.Min(10.0, (now - _lastTelemetryPoll).TotalSeconds);
            _lastTelemetryPoll = now;

            TrayClockText.Text = DateTime.Now.ToString("HH:mm");
            UpdateIdleClockText();
            if (_mode == NotchViewMode.Expanded) RefreshVolumeIcon();
            if (_agentStore.ExpireStale(DateTimeOffset.UtcNow))
            {
                RefreshAgentUi();
            }

            var metrics = _telemetry.Sample();
            if (_config.EnableHighLoadDizzy)
            {
                var high = _highLoadDetector.Update(metrics.CpuPercent, metrics.RamPercent, elapsed);
                _eyeSm.SetHighSystemLoad(high);
            }
            else
            {
                _eyeSm.SetHighSystemLoad(false);
            }
            RefreshTelemetryUi(metrics);
        }
    }

    private void SetMode(NotchViewMode mode)
    {
        _mode = mode;
        Visibility = mode == NotchViewMode.Hidden ? Visibility.Collapsed : Visibility.Visible;

        IdleLayer.Visibility = mode == NotchViewMode.IdleCompact ? Visibility.Visible : Visibility.Collapsed;
        PeekLayer.Visibility = mode == NotchViewMode.PeekNotification ? Visibility.Visible : Visibility.Collapsed;
        DropTargetLayer.Visibility = mode == NotchViewMode.DragDropTarget ? Visibility.Visible : Visibility.Collapsed;
        ExpandedLayer.Visibility = mode == NotchViewMode.Expanded ? Visibility.Visible : Visibility.Collapsed;
        CommandPaletteLayer.Visibility = mode == NotchViewMode.CommandPalette ? Visibility.Visible : Visibility.Collapsed;

        switch (mode)
        {
            case NotchViewMode.Hidden:
                StopRenderLoop();
                return;
            case NotchViewMode.IdleCompact:
                NotchShadow.Opacity = 0.0;
                _bodyW.Target = _config.ShowIdleClockAndBattery ? 220 : 176;
                _bodyH.Target = 32;
                UpdateIdleClockText();
                break;
            case NotchViewMode.PeekNotification:
                NotchShadow.Opacity = 0.0;
                _bodyW.Target = 284; _bodyH.Target = 36;
                break;
            case NotchViewMode.DragDropTarget:
                NotchShadow.Opacity = 0.35;
                _bodyW.Target = 600; _bodyH.Target = 124;
                break;
            case NotchViewMode.Expanded:
                NotchShadow.Opacity = 0.45;
                _bodyW.Target = 600; _bodyH.Target = 236;
                TrayClockText.Text = DateTime.Now.ToString("HH:mm");
                RefreshVolumeIcon();
                break;
            case NotchViewMode.CommandPalette:
                NotchShadow.Opacity = 0.45;
                _bodyW.Target = 600; _bodyH.Target = 248;
                Activate();
                CmdInputBox.Focus();
                CmdInputBox.SelectAll();
                break;
        }

        EnsureRenderLoop();
    }

    private void ShowPeek(string message)
    {
        if (_mode is NotchViewMode.Expanded or NotchViewMode.CommandPalette or NotchViewMode.Hidden) return;
        PeekMessageText.Text = message;
        _peekUntil = DateTime.UtcNow.AddSeconds(3);
        SetMode(NotchViewMode.PeekNotification);
    }

    private void UpdateSilhouettePath(double bodyW, double h, double ear, double rBot)
    {
        double totalW = bodyW + ear * 2.0;
        double xL = ear;
        double xR = ear + bodyW;

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(0, 0), true, true);
            ctx.QuadraticBezierTo(new Point(xL, 0), new Point(xL, ear), true, true);
            ctx.LineTo(new Point(xL, h - rBot), true, true);
            ctx.QuadraticBezierTo(new Point(xL, h), new Point(xL + rBot, h), true, true);
            ctx.LineTo(new Point(xR - rBot, h), true, true);
            ctx.QuadraticBezierTo(new Point(xR, h), new Point(xR, h - rBot), true, true);
            ctx.LineTo(new Point(xR, ear), true, true);
            ctx.QuadraticBezierTo(new Point(xR, 0), new Point(totalW, 0), true, true);
        }
        geo.Freeze();
        NotchSilhouette.Data = geo;
        NotchHost.Width = totalW;
        NotchHost.Height = h;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Interop.WM_HOTKEY && wParam.ToInt32() == Win32Interop.HOTKEY_COMMAND_PALETTE)
        {
            SetMode(_mode == NotchViewMode.CommandPalette ? NotchViewMode.IdleCompact : NotchViewMode.CommandPalette);
            handled = true;
        }
        else if (msg == Win32Interop.WM_CLIPBOARDUPDATE)
        {
            CaptureClipboardEntry();
            handled = true;
        }
        else if (msg == Win32Interop.WM_TRAYICON)
        {
            int mouseMsg = lParam.ToInt32();
            if (mouseMsg == Win32Interop.WM_LBUTTONDBLCLK)
            {
                SetMode(_mode == NotchViewMode.Expanded ? NotchViewMode.IdleCompact : NotchViewMode.Expanded);
                handled = true;
            }
            else if (mouseMsg == Win32Interop.WM_RBUTTONUP)
            {
                ShowTrayContextMenu();
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    private void ShowTrayContextMenu()
    {
        var menu = new ContextMenu();
        var toggleItem = new MenuItem { Header = _mode == NotchViewMode.Expanded ? "Collapse Notch" : "Expand Notch" };
        toggleItem.Click += (_, _) => SetMode(_mode == NotchViewMode.Expanded ? NotchViewMode.IdleCompact : NotchViewMode.Expanded);

        var settingsItem = new MenuItem { Header = "Settings..." };
        settingsItem.Click += (_, _) => OpenSettingsWindow();

        var quitItem = new MenuItem { Header = "Quit NotchBot" };
        quitItem.Click += (_, _) => Application.Current.Shutdown();

        menu.Items.Add(toggleItem);
        menu.Items.Add(settingsItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(quitItem);
        menu.IsOpen = true;
    }

    // --- UI Refresh Helpers ---
    private void RefreshAgentUi()
    {
        var primary = _agentStore.GetPrimaryActive();
        if (primary is null)
        {
            _eyeSm.SetAgentState("idle");
            AgentNameText.Text = "No Agent Connected";
            AgentStateText.Text = "Idle";
            AgentMessageText.Text = $"Listening on http://127.0.0.1:{_config.Port}/api/v1/status";
            FocusAgentBtn.Visibility = Visibility.Collapsed;
            return;
        }

        _eyeSm.SetAgentState(primary.State);
        AgentNameText.Text = primary.AgentName;
        AgentStateText.Text = primary.State.Replace("_", " ");
        AgentMessageText.Text = string.IsNullOrWhiteSpace(primary.Message) ? "Active" : primary.Message;
        FocusAgentBtn.Visibility = primary.TargetWindow is not null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshMediaUi(MediaSnapshot snap)
    {
        MediaTitleText.Text = snap.Title;
        MediaArtistText.Text = string.IsNullOrWhiteSpace(snap.SourceApp) ? snap.Artist : $"{snap.Artist} · {snap.SourceApp}";
        MediaArtImage.Source = snap.AlbumArt;
        MediaPlayPauseBtn.Content = snap.IsPlaying ? "Pause" : "Play";
        IdleMusicEq.Visibility = snap.IsPlaying ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateIdleClockText()
    {
        if (_timer.IsRunning)
        {
            IdleClockText.Text = _timer.FormatCompact();
            IdleClockText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#34D399"));
            IdleClockText.Visibility = Visibility.Visible;
        }
        else if (_config.ShowIdleClockAndBattery)
        {
            IdleClockText.Text = DateTime.Now.ToString("HH:mm");
            IdleClockText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94A3B8"));
            IdleClockText.Visibility = Visibility.Visible;
        }
        else
        {
            IdleClockText.Visibility = Visibility.Collapsed;
        }
    }

    private void ApplyIdleStatusPreference()
    {
        IdleLayer.Width = _config.ShowIdleClockAndBattery ? 220 : 176;
        IdleBatteryBorder.Visibility = _config.ShowIdleClockAndBattery ? Visibility.Visible : Visibility.Collapsed;
        UpdateIdleClockText();
        if (_mode == NotchViewMode.IdleCompact)
        {
            _bodyW.Target = _config.ShowIdleClockAndBattery ? 220 : 176;
            EnsureRenderLoop();
        }
    }

    private void RefreshTimerUi()
    {
        var formatted = _timer.FormatCompact();
        TimerBigText.Text = formatted;
        TimerToggleBtn.Content = _timer.IsRunning ? "Pause" : "Start";
        UpdateIdleClockText();
    }

    private void RefreshTelemetryUi(SystemMetricsSnapshot m)
    {
        SysCpuText.Text = $"{m.CpuPercent:0}%";
        SysCpuBar.Value = m.CpuPercent;
        SysRamText.Text = $"{m.RamUsedGb:0.0} GB";
        SysRamSubText.Text = $"of {m.RamTotalGb:0} GB ({m.RamPercent:0}%)";
        SysRamBar.Value = m.RamPercent;
        SysBatText.Text = $"{m.BatteryPercent}%";
        SysBatSubText.Text = m.IsPluggedIn ? "Plugged in" : "On battery";
        SysBatBar.Value = m.BatteryPercent;

        double fillW = Math.Max(2, 10.0 * (m.BatteryPercent / 100.0));
        string batColor = m.BatteryPercent <= 20 ? "#FB7185" : (m.BatteryPercent <= 40 ? "#F59E0B" : "#34D399");
        var batBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(batColor));
        TrayBatteryFill.Width = fillW;
        TrayBatteryFill.Background = batBrush;
        IdleBatteryFill.Width = fillW;
        IdleBatteryFill.Background = batBrush;

        SysNetDownText.Text = m.NetDownKbPerSec >= 1024 ? $"{m.NetDownKbPerSec / 1024.0:0.1} MB/s" : $"{m.NetDownKbPerSec:0} KB/s";
        SysNetUpText.Text = m.NetUpKbPerSec >= 1024 ? $"Up {m.NetUpKbPerSec / 1024.0:0.1} MB/s" : $"Up {m.NetUpKbPerSec:0} KB/s";

        var ramMb = Process.GetCurrentProcess().PrivateMemorySize64 / (1024.0 * 1024.0);
        SysFootprintText.Text = $"NotchBot Footprint: {ramMb:0.0} MB RAM";
    }

    private void RefreshShelfUi()
    {
        var items = _shelf.Items;
        ShelfItemsControl.ItemsSource = items;
        ShelfEmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CaptureClipboardEntry()
    {
        try
        {
            bool excluded = Win32Interop.IsClipboardExcludedFromHistory();
            if (Clipboard.ContainsText())
            {
                if (_clipboard.TryPushText(Clipboard.GetText(), excluded))
                {
                    ClipboardListBox.ItemsSource = _clipboard.Entries.Where(e => e.Kind == ClipboardEntryKind.Text).ToList();
                }
            }
        }
        catch { }
    }

    // --- Event Handlers ---
    private void OnNotchMouseEnter(object sender, MouseEventArgs e) => _leaveCollapseAt = DateTime.MaxValue;
    private void OnNotchMouseLeave(object sender, MouseEventArgs e)
    {
        if (_mode == NotchViewMode.Expanded && !_isPinned)
        {
            _leaveCollapseAt = DateTime.UtcNow.AddMilliseconds(400);
        }
    }
    private void OnNotchMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_mode == NotchViewMode.IdleCompact || _mode == NotchViewMode.PeekNotification)
        {
            _eyeSm.SetTimerAlert(false);
            SetMode(NotchViewMode.Expanded);
        }
    }
    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (_mode == NotchViewMode.CommandPalette) SetMode(NotchViewMode.IdleCompact);
    }
    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _mode is NotchViewMode.Expanded or NotchViewMode.CommandPalette)
        {
            SetMode(NotchViewMode.IdleCompact);
            e.Handled = true;
        }
    }

    // Drag & Drop File Shelf
    private void OnWindowPreviewDragEnter(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            if (_mode == NotchViewMode.IdleCompact || _mode == NotchViewMode.PeekNotification)
                SetMode(NotchViewMode.DragDropTarget);
        }
    }
    private void OnWindowPreviewDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }
    private void OnWindowPreviewDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            foreach (var f in files) _shelf.AddFile(f);
            RefreshShelfUi();
            _eyeSm.TriggerHappy(2.5);
            _activeTab = "Shelf";
            UpdateTabHighlight();
            SetMode(NotchViewMode.Expanded);
        }
    }
    private void OnShelfItemMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed && sender is FrameworkElement fe && fe.DataContext is ShelfItem item)
        {
            if (File.Exists(item.FilePath) || Directory.Exists(item.FilePath))
            {
                DragDrop.DoDragDrop(fe, new DataObject(DataFormats.FileDrop, new[] { item.FilePath }), DragDropEffects.Copy);
            }
        }
    }
    private void OnShelfRemoveClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Guid id }) { _shelf.Remove(id); RefreshShelfUi(); }
    }
    private void OnShelfClearAllClick(object sender, RoutedEventArgs e)
    {
        _shelf.ClearAndPurgeTempFiles();
        RefreshShelfUi();
    }

    // Tabs & Top Chrome Controls
    private void OnTabClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tab })
        {
            _activeTab = tab;
            UpdateTabHighlight();
        }
    }
    private void UpdateTabHighlight()
    {
        PanelOverview.Visibility = _activeTab == "Overview" ? Visibility.Visible : Visibility.Collapsed;
        PanelShelf.Visibility = _activeTab == "Shelf" ? Visibility.Visible : Visibility.Collapsed;
        PanelClipboard.Visibility = _activeTab == "Clipboard" ? Visibility.Visible : Visibility.Collapsed;
        PanelTimer.Visibility = _activeTab == "Timer" ? Visibility.Visible : Visibility.Collapsed;
        PanelSystem.Visibility = _activeTab == "System" ? Visibility.Visible : Visibility.Collapsed;

        var activeBg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#232836"));
        var activeFg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F8FAFC"));
        var mutedFg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#64748B"));

        foreach (var btn in new[] { TabBtnOverview, TabBtnShelf, TabBtnClipboard, TabBtnTimer, TabBtnSystem })
        {
            bool isAct = (btn.Tag as string) == _activeTab;
            btn.Background = isAct ? activeBg : Brushes.Transparent;
            btn.Foreground = isAct ? activeFg : mutedFg;
        }
    }

    private static readonly Geometry VolumeOnGeo = Geometry.Parse("M2,6 H5 L8.5,3 V13 L5,10 H2 Z M11,5.5 Q13,8 11,10.5 M12.8,3.8 Q15.5,8 12.8,12.2");
    private static readonly Geometry VolumeMutedGeo = Geometry.Parse("M2,6 H5 L8.5,3 V13 L5,10 H2 Z M11,5.5 L14.5,10.5 M14.5,5.5 L11,10.5");

    private void RefreshVolumeIcon()
    {
        bool muted = Win32Interop.IsMasterVolumeMuted();
        TrayVolumeIcon.Data = muted ? VolumeMutedGeo : VolumeOnGeo;
        TrayVolumeIcon.Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString(muted ? "#FB7185" : "#94A3B8"));
    }

    private void OnPinClick(object sender, RoutedEventArgs e)
    {
        _isPinned = !_isPinned;
        PinBtn.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(_isPinned ? "#38BDF8" : "#64748B"));
    }
    private void OnSettingsClick(object sender, RoutedEventArgs e) => OpenSettingsWindow();
    private void OnQuickSettingsClick(object sender, RoutedEventArgs e) => Win32Interop.OpenQuickSettings();
    private void OnCalendarClick(object sender, RoutedEventArgs e) => Win32Interop.OpenCalendarFlyout();

    private void OpenSettingsWindow()
    {
        var win = new SettingsWindow(_config, Win32Interop.GetMonitors());
        if (win.ShowDialog() == true)
        {
            int oldPort = _config.Port;
            _config = win.UpdatedConfig;
            AppConfigStore.Save(null, _config);
            Win32Interop.SetRunAtStartup(_config.RunAtStartup);
            _eyeSm.EnableCursorFollow = _config.EnableCursorFollow;
            _highLoadDetector.Configure(_config.HighLoadCpuThreshold, _config.HighLoadRamThreshold);
            if (!_config.EnableHighLoadDizzy) _eyeSm.SetHighSystemLoad(false);
            ApplyIdleStatusPreference();

            var mons = Win32Interop.GetMonitors();
            PositionOnMonitor(mons[Math.Clamp(_config.MonitorIndex, 0, mons.Count - 1)]);
            if (_config.Port != oldPort) _ = _bridge.StartAsync(_config.Port);
        }
    }

    // Overview, Timer, Clipboard, Notes, Command Palette handlers
    private void OnFocusAgentClick(object sender, RoutedEventArgs e)
    {
        var primary = _agentStore.GetPrimaryActive();
        if (primary?.TargetWindow is not null) Win32Interop.TryFocusWindow(primary.TargetWindow);
    }
    private void OnDismissAgentClick(object sender, RoutedEventArgs e)
    {
        var primary = _agentStore.GetPrimaryActive();
        if (primary is not null)
        {
            _agentStore.Dismiss(primary.AgentId);
            RefreshAgentUi();
        }
    }
    private async void OnMediaPrevClick(object sender, RoutedEventArgs e) => await _media.PreviousAsync();
    private async void OnMediaPlayPauseClick(object sender, RoutedEventArgs e) => await _media.PlayPauseAsync();
    private async void OnMediaNextClick(object sender, RoutedEventArgs e) => await _media.NextAsync();

    private void OnTimerPresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string s } && int.TryParse(s, out int mins))
        {
            _eyeSm.SetTimerAlert(false);
            _timer.Start(TimeSpan.FromMinutes(mins));
            _eyeSm.TriggerHappy(1.5);
            RefreshTimerUi();
        }
    }
    private void OnTimerToggleClick(object sender, RoutedEventArgs e)
    {
        _eyeSm.SetTimerAlert(false);
        _timer.TogglePause();
        RefreshTimerUi();
    }
    private void OnTimerResetClick(object sender, RoutedEventArgs e)
    {
        _eyeSm.SetTimerAlert(false);
        _timer.Reset();
        RefreshTimerUi();
    }

    private void OnClipboardItemClick(object sender, MouseButtonEventArgs e)
    {
        if (ClipboardListBox.SelectedItem is ClipboardEntry { Text: string t })
        {
            try { Clipboard.SetText(t); _eyeSm.TriggerHappy(1.2); } catch { }
        }
    }
    private void LoadQuickNotes()
    {
        try { if (File.Exists(NotesFilePath)) QuickNotesBox.Text = File.ReadAllText(NotesFilePath); } catch { }
    }
    private void OnQuickNotesChanged(object sender, TextChangedEventArgs e)
    {
        _notesDirty = true;
        _lastNoteEdit = DateTime.UtcNow;
        NotesStatusText.Text = "Saving...";
    }
    private void SaveQuickNotes()
    {
        _notesDirty = false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(NotesFilePath)!);
            File.WriteAllText(NotesFilePath, QuickNotesBox.Text);
            NotesStatusText.Text = "Saved";
        }
        catch { }
    }

    private void OnCmdInputChanged(object sender, TextChangedEventArgs e)
    {
        var results = CommandParser.Parse(CmdInputBox.Text, _startMenuApps);
        CmdResultsList.ItemsSource = results;
        if (results.Count > 0) CmdResultsList.SelectedIndex = 0;
    }
    private void OnCmdInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down && CmdResultsList.Items.Count > 0)
        {
            CmdResultsList.SelectedIndex = (CmdResultsList.SelectedIndex + 1) % CmdResultsList.Items.Count;
            CmdResultsList.ScrollIntoView(CmdResultsList.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Up && CmdResultsList.Items.Count > 0)
        {
            CmdResultsList.SelectedIndex = CmdResultsList.SelectedIndex <= 0
                ? CmdResultsList.Items.Count - 1
                : CmdResultsList.SelectedIndex - 1;
            CmdResultsList.ScrollIntoView(CmdResultsList.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && CmdResultsList.SelectedItem is ParsedCommand cmd)
        {
            ExecuteCommand(cmd);
            e.Handled = true;
        }
    }
    private void OnCmdResultDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (CmdResultsList.SelectedItem is ParsedCommand cmd) ExecuteCommand(cmd);
    }
    private void ExecuteCommand(ParsedCommand cmd)
    {
        switch (cmd)
        {
            case AgentPromptCommand p:
                _ = _promptRunner.DispatchAsync(p.Prompt);
                break;
            case MathResultCommand m:
                try { Clipboard.SetText(m.Formatted); } catch { }
                ShowPeek($"Copied {m.Formatted}");
                break;
            case TimerCommand t:
                _timer.Start(t.Duration);
                RefreshTimerUi();
                break;
            case SystemControlCommand s:
                if (s.Action == "Mute") Win32Interop.ToggleMute();
                else if (s.Action == "Lock") Win32Interop.LockWorkStation();
                else if (s.Action == "Sleep") Win32Interop.SleepComputer();
                else Win32Interop.OpenQuickSettings();
                break;
            case LaunchAppCommand a:
                try { Process.Start(new ProcessStartInfo(a.Shortcut.Path) { UseShellExecute = true }); } catch { }
                break;
        }
        CmdInputBox.Text = "";
        SetMode(NotchViewMode.IdleCompact);
    }

    public void CleanupOnExit()
    {
        StopRenderLoop();
        _housekeepingTimer.Stop();
        if (_notesDirty) SaveQuickNotes();
        _shelf.ClearAndPurgeTempFiles();
        _bridge.Dispose();
        _media.Dispose();
        if (_hwnd != IntPtr.Zero)
        {
            Win32Interop.UnregisterHotKey(_hwnd, Win32Interop.HOTKEY_COMMAND_PALETTE);
            Win32Interop.RemoveClipboardFormatListener(_hwnd);
            Win32Interop.RemoveTrayIcon(_hwnd);
        }
    }
}
