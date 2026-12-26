using System;
using System.Runtime.InteropServices;
using System.Text;

namespace SlideKeeper.Agent
{
    // 仅由巡检线程采样。某个系统计数器不可用时，其他检查仍然有效。
    internal sealed class ClassroomLoad : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo { public int Size; public Rect Bounds, Work; public int Flags; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Input { public int Size; public uint Tick; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Memory
        {
            public int Size, Load;
            public ulong Total, Available, PageTotal, PageAvailable, VirtualTotal, VirtualAvailable, Extended;
        }
        [StructLayout(LayoutKind.Explicit)]
        private struct Counter { [FieldOffset(0)] public uint Status; [FieldOffset(8)] public double Value; }

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder text, int capacity);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect bounds);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);
        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref Input input);
        [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref Memory memory);
        [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQuery(string source, IntPtr data, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr data, out IntPtr counter);
        [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")] private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out Counter value);
        [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(IntPtr query);

        private readonly bool _windows = Environment.OSVersion.Platform == PlatformID.Win32NT;
        private IntPtr _query, _disk;
        private long _total, _idle;
        private uint _lastSample;
        private bool _sampled, _saturated;

        internal ClassroomLoad()
        {
            if (!_windows) return;
            try
            {
                if (PdhOpenQuery(null, IntPtr.Zero, out _query) == 0 &&
                    PdhAddEnglishCounter(_query, @"\PhysicalDisk(_Total)\% Idle Time", IntPtr.Zero, out _disk) != 0)
                    Dispose();
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { Dispose(); }
        }

        internal static bool HighLoad(double cpu, double diskBusy, ulong availableBytes)
        {
            return cpu >= 80 || diskBusy >= 85 || availableBytes < 768UL * 1024 * 1024;
        }

        private static bool FullScreen()
        {
            IntPtr win = GetForegroundWindow();
            if (win == IntPtr.Zero || win == GetShellWindow() || !GetWindowRect(win, out Rect r)) return false;
            var name = new StringBuilder(64);
            GetClassName(win, name, name.Capacity);
            if (name.ToString() == "WorkerW" || name.ToString() == "Progman") return false;
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (!GetMonitorInfo(MonitorFromWindow(win, 2), ref info)) return false;
            Rect b = info.Bounds;
            // 不把普通最大化窗口的边框当成覆盖整个屏幕的幻灯放映。
            return r.Left <= b.Left && r.Top <= b.Top && r.Right >= b.Right && r.Bottom >= b.Bottom
                && (!IsZoomed(win) || (r.Left == b.Left && r.Top == b.Top && r.Right == b.Right && r.Bottom == b.Bottom));
        }

        internal bool ShouldDefer(bool requireIdle)
        {
            if (!_windows) return false;
            uint now = unchecked((uint)Environment.TickCount);
            if (!_sampled || unchecked(now - _lastSample) >= 2000)
            {
                _lastSample = now;
                _sampled = true;
                double cpu = 0, disk = 0;
                if (GetSystemTimes(out long idle, out long kernel, out long user))
                {
                    long total = kernel + user;
                    if (_total > 0 && total > _total)
                        cpu = 100.0 * (1 - (double)(idle - _idle) / (total - _total));
                    _total = total;
                    _idle = idle;
                }
                if (_query != IntPtr.Zero && PdhCollectQueryData(_query) == 0 &&
                    PdhGetFormattedCounterValue(_disk, 0x200, IntPtr.Zero, out Counter value) == 0 && value.Status <= 1)
                    disk = 100 - value.Value;
                var memory = new Memory { Size = Marshal.SizeOf(typeof(Memory)) };
                _saturated = HighLoad(cpu, disk, GlobalMemoryStatusEx(ref memory) ? memory.Available : ulong.MaxValue);
            }
            if (_saturated || FullScreen()) return true;
            if (!requireIdle) return false;
            var input = new Input { Size = Marshal.SizeOf(typeof(Input)) };
            return !GetLastInputInfo(ref input) || unchecked(now - input.Tick) < 180000;
        }

        public void Dispose()
        {
            if (_query != IntPtr.Zero) PdhCloseQuery(_query);
            _query = IntPtr.Zero;
        }
    }
}
