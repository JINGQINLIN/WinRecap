using System;
using System.Runtime.InteropServices;
using System.Text;

// 系统库只从 System32 加载，避免“下载”文件夹里的同名 DLL 冒充
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace WinRecap
{
    // 全部系统调用集中在这里，方便审查：没有键盘、窗口标题、剪贴板内容、截图或联网相关的 API。
    static class Native
    {
        public const int WM_ENDSESSION = 0x16, WM_INPUT = 0xFF, WM_WTSSESSION_CHANGE = 0x2B1, WM_CLIPBOARDUPDATE = 0x31D;
        public const int WTS_SESSION_LOCK = 7, WTS_SESSION_UNLOCK = 8;

        [StructLayout(LayoutKind.Sequential)] public struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }
        public delegate bool EnumProc(IntPtr hwnd, IntPtr param);

        [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr hwnd, EnumProc cb, IntPtr param);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr icon);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] d, uint n, uint size);
        [DllImport("user32.dll")] public static extern uint GetRawInputData(IntPtr h, uint cmd, IntPtr data, ref uint size, uint headerSize);
        [DllImport("user32.dll")] public static extern bool AddClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern int GetDeviceCaps(IntPtr dc, int index);
        [DllImport("wtsapi32.dll")] public static extern bool WTSRegisterSessionNotification(IntPtr hwnd, int flags);
        [DllImport("wtsapi32.dll")] public static extern bool WTSUnRegisterSessionNotification(IntPtr hwnd);
        [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int state);
        [DllImport("shell32.dll")] public static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder sb, ref int size);
        [DllImport("kernel32.dll")] public static extern bool AttachConsole(int pid);
        [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int which);
        [DllImport("kernel32.dll")] static extern bool GetConsoleMode(IntPtr h, out uint mode);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool WriteConsole(IntPtr h, string s, int length, out int written, IntPtr reserved);
        // 直接写 Unicode，不受终端代码页影响。输出被重定向时返回 false
        public static bool ConsoleWrite(string s)
        {
            IntPtr h = GetStdHandle(-11); uint mode; int n; return GetConsoleMode(h, out mode) && WriteConsole(h, s, s.Length, out n, IntPtr.Zero);
        }
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [StructLayout(LayoutKind.Sequential)] struct MEMORYSTATUSEX { public uint Length, Load; public ulong a, b, c, d, e, f, g; }

        static long lastIdle, lastTotal;
        // 自上次调用以来的平均处理器占用（%）；首次调用返回 -1
        public static double CpuPercent()
        {
            long i, k, u; if (!GetSystemTimes(out i, out k, out u)) return -1;
            long total = k + u, dt = total - lastTotal, di = i - lastIdle; bool first = lastTotal == 0; lastTotal = total; lastIdle = i;
            return first || dt <= 0 ? -1 : Math.Max(0, Math.Min(100, 100.0 * (dt - di) / dt));
        }
        public static double MemoryPercent() { var m = new MEMORYSTATUSEX(); m.Length = (uint)Marshal.SizeOf(m); return GlobalMemoryStatusEx(ref m) ? m.Load : 0; }

        public static string Explorer { get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"); } }

        public static double IdleSeconds()
        {
            var i = new LASTINPUTINFO(); i.cbSize = (uint)Marshal.SizeOf(i);
            if (!GetLastInputInfo(ref i)) return 0;
            return unchecked((uint)Environment.TickCount - i.dwTime) / 1000.0;
        }

        // 全屏应用、全屏游戏或演示模式：没有键鼠操作也视为正在看
        public static bool IsFullscreen()
        {
            int s; return SHQueryUserNotificationState(out s) == 0 && s >= 2 && s <= 4;
        }

        // 正常使用桌面、没有全屏或演示时才适合弹窗
        public static bool CanNotify() { int s; return IdleSeconds() < 60 && (SHQueryUserNotificationState(out s) != 0 || s == 5 || s == 7); }

        public static string ProcessPath(uint pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION，权限最小
            if (h == IntPtr.Zero) return null;
            try { var sb = new StringBuilder(1024); int n = sb.Capacity; return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null; }
            finally { CloseHandle(h); }
        }

        public static string ForegroundPath(IntPtr hwnd, uint pid)
        {
            string path = ProcessPath(pid);
            if (path != null && path.EndsWith("\\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
            {
                uint real = 0; // 商店应用由宿主窗口承载，需要找到真正的进程
                EnumChildWindows(hwnd, delegate(IntPtr c, IntPtr p) { uint id; GetWindowThreadProcessId(c, out id); if (id != pid) { real = id; return false; } return true; }, IntPtr.Zero);
                if (real != 0) path = ProcessPath(real) ?? path;
            }
            return path;
        }

        public static double MetersPerPixel()
        {
            IntPtr dc = GetDC(IntPtr.Zero);
            try { double mm = GetDeviceCaps(dc, 4), px = GetDeviceCaps(dc, 118); if (px <= 0) px = GetDeviceCaps(dc, 8); return mm > 0 && px > 0 ? mm / px / 1000 : 0.000265; }
            finally { ReleaseDC(IntPtr.Zero, dc); }
        }

        public static string KnownFolder(string guid)
        {
            Guid g; IntPtr p;
            if (!Guid.TryParse(guid, out g) || SHGetKnownFolderPath(ref g, 0, IntPtr.Zero, out p) != 0) return null;
            try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); }
        }
    }
}
