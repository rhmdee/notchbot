using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using NotchBot.Core.Modules;

namespace NotchBot.App.Native;

public sealed class SystemTelemetryService
{
    private ulong _prevIdle, _prevKernel, _prevUser;
    private long _prevBytesRecv, _prevBytesSent;
    private DateTimeOffset _prevNetTime = DateTimeOffset.UtcNow;
    private bool _hasBaseline;

    public SystemMetricsSnapshot Sample()
    {
        var cpu = SampleCpuPercent();
        var (ramUsedGb, ramTotalGb, ramPct) = SampleRam();
        var (batPct, plugged) = SampleBattery();
        var (downKb, upKb) = SampleNetworkKbPerSec();

        return new SystemMetricsSnapshot(cpu, ramUsedGb, ramTotalGb, ramPct, batPct, plugged, downKb, upKb);
    }

    private double SampleCpuPercent()
    {
        if (!Win32Interop.GetSystemTimes(out var idle, out var kernel, out var user))
            return 0;

        ulong i = ToUInt64(idle), k = ToUInt64(kernel), u = ToUInt64(user);
        if (!_hasBaseline)
        {
            _prevIdle = i; _prevKernel = k; _prevUser = u;
            _hasBaseline = true;
            return 0;
        }

        ulong di = i - _prevIdle;
        ulong dk = k - _prevKernel;
        ulong du = u - _prevUser;
        _prevIdle = i; _prevKernel = k; _prevUser = u;

        ulong total = dk + du;
        if (total == 0) return 0;
        return Math.Clamp((1.0 - (double)di / total) * 100.0, 0.0, 100.0);
    }

    private static (double UsedGb, double TotalGb, double Pct) SampleRam()
    {
        var mem = new Win32Interop.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<Win32Interop.MEMORYSTATUSEX>() };
        if (!Win32Interop.GlobalMemoryStatusEx(ref mem)) return (0, 0, 0);

        double totalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
        double availGb = mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
        return (Math.Max(0, totalGb - availGb), totalGb, mem.dwMemoryLoad);
    }

    private static (int Pct, bool PluggedIn) SampleBattery()
    {
        if (!Win32Interop.GetSystemPowerStatus(out var pwr)) return (100, true);
        int pct = pwr.BatteryLifePercent <= 100 ? pwr.BatteryLifePercent : 100;
        bool plugged = pwr.ACLineStatus == 1;
        return (pct, plugged);
    }

    private (double DownKb, double UpKb) SampleNetworkKbPerSec()
    {
        long recv = 0, sent = 0;
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    continue;
                var stats = ni.GetIPv4Statistics();
                recv += stats.BytesReceived;
                sent += stats.BytesSent;
            }
        }
        catch { }

        var now = DateTimeOffset.UtcNow;
        var dt = (now - _prevNetTime).TotalSeconds;
        if (_prevBytesRecv == 0 || dt <= 0.1)
        {
            _prevBytesRecv = recv; _prevBytesSent = sent; _prevNetTime = now;
            return (0, 0);
        }

        var downKb = Math.Max(0, (recv - _prevBytesRecv) / 1024.0 / dt);
        var upKb = Math.Max(0, (sent - _prevBytesSent) / 1024.0 / dt);
        _prevBytesRecv = recv; _prevBytesSent = sent; _prevNetTime = now;
        return (downKb, upKb);
    }

    private static ulong ToUInt64(Win32Interop.FILETIME ft) =>
        ((ulong)ft.dwHighDateTime << 32) | ft.dwLowDateTime;
}
