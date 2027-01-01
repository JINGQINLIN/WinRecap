using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace WinRecap
{
    class GpuLoad { public string Name; public string Luid; public double Total, Used, Shared, Busy; public Dictionary<string, double> Engines = new Dictionary<string, double>(); }
    class DiskLoad { public int Index; public string Letters = ""; public double Busy, Read, Write, Latency; }
    class ProcLoad { public string Key; public double Cpu, Memory, Read, Write; public int Count; }

    // 某一刻的性能。只用于显示，不写入记录
    class PerfSample
    {
        public double Cpu, Clock, Power, MemTotal, MemFree, Commit, CommitLimit, Cache, Paged, Nonpaged, Down, Up; public double[] Cores = new double[0];
        public int Processes, Threads, Handles; public string Adapter = ""; public double Link;
        public List<GpuLoad> Gpus = new List<GpuLoad>(); public List<DiskLoad> Disks = new List<DiskLoad>(); public List<ProcLoad> Procs = new List<ProcLoad>();
        public double Mem { get { return MemTotal > 0 ? (MemTotal - MemFree) / MemTotal * 100 : 0; } }
        public double Gpu { get { return Gpus.Count == 0 ? 0 : Gpus.Max(g => g.Busy); } }
        public double Disk { get { return Disks.Count == 0 ? 0 : Disks.Max(d => d.Busy); } }
    }

    // 性能页打开时才创建，读系统自带的性能计数器，不需要管理员权限
    class PerfReader : IDisposable
    {
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQuery(string source, IntPtr user, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhGetFormattedCounterArray(IntPtr counter, uint format, ref int size, out int count, IntPtr buffer);
        [DllImport("pdh.dll")] static extern int PdhCloseQuery(IntPtr query);
        [DllImport("psapi.dll")] static extern bool GetPerformanceInfo(out PERFORMANCE p, int size);
        [StructLayout(LayoutKind.Sequential)] struct PERFORMANCE { public int Size; public UIntPtr Commit, CommitLimit, CommitPeak, Total, Free, Cache, Kernel, Paged, Nonpaged, Page; public int Handles, Processes, Threads; }

        readonly IntPtr query; readonly Dictionary<string, IntPtr> counters = new Dictionary<string, IntPtr>(); readonly List<GpuLoad> cards = Dxgi.Adapters();
        readonly ProcScan scan = new ProcScan(); Dictionary<string, long[]> net = new Dictionary<string, long[]>(); DateTime last; readonly object gate = new object(); bool closed;

        public PerfReader(bool gpuOnly = false)
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out query) != 0) throw new Win32Exception(Lang.T("无法读取性能计数器", "Performance counters are not available"));
            if (gpuOnly) { const string g = @"\GPU Engine(*)\Utilization Percentage"; IntPtr c; if (PdhAddEnglishCounter(query, g, IntPtr.Zero, out c) == 0) counters[g] = c; PdhCollectQueryData(query); return; }
            foreach (string p in new[] { @"\Processor Information(*)\% Processor Utility", @"\Processor Information(_Total)\% Processor Performance", @"\Processor Information(_Total)\Processor Frequency", @"\Energy Meter(*)\Power",
                @"\GPU Engine(*)\Utilization Percentage", @"\GPU Adapter Memory(*)\Dedicated Usage", @"\GPU Adapter Memory(*)\Shared Usage", @"\PhysicalDisk(*)\% Idle Time", @"\PhysicalDisk(*)\Disk Read Bytes/sec", @"\PhysicalDisk(*)\Disk Write Bytes/sec", @"\PhysicalDisk(*)\Avg. Disk sec/Transfer" })
            { IntPtr c; if (PdhAddEnglishCounter(query, p, IntPtr.Zero, out c) == 0) counters[p] = c; } // 有的机器没有某项计数器，缺了就不显示
            PdhCollectQueryData(query); scan.Read(); Network(new PerfSample(), 0); last = DateTime.UtcNow;
        }

        // 最忙的一块显卡在两次读取之间的平均占用
        public double GpuBusy() { lock (gate) { var s = new PerfSample(); if (closed || counters.Count == 0) return -1; PdhCollectQueryData(query); Gpus(s); return s.Gpus.Count == 0 ? -1 : s.Gpu; } }

        List<KeyValuePair<string, double>> Values(string path)
        {
            var r = new List<KeyValuePair<string, double>>(); IntPtr c; if (!counters.TryGetValue(path, out c)) return r; int size = 0, n;
            if (PdhGetFormattedCounterArray(c, 0x8200, ref size, out n, IntPtr.Zero) != unchecked((int)0x800007D2) || size <= 0) return r;
            IntPtr b = Marshal.AllocHGlobal(size);
            try
            {
                if (PdhGetFormattedCounterArray(c, 0x8200, ref size, out n, b) != 0) return r; int step = IntPtr.Size + 16;
                for (int i = 0; i < n; i++) { IntPtr e = b + i * step; if (Marshal.ReadInt32(e, IntPtr.Size) > 1) continue; double v = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(e, IntPtr.Size + 8)); if (!double.IsNaN(v) && !double.IsInfinity(v)) r.Add(new KeyValuePair<string, double>(Marshal.PtrToStringUni(Marshal.ReadIntPtr(e)), v)); }
                return r;
            }
            finally { Marshal.FreeHGlobal(b); }
        }
        double One(string path) { var v = Values(path); return v.Count == 0 ? 0 : v[0].Value; }
        static double Cap(double v) { return Math.Max(0, Math.Min(100, v)); }

        public PerfSample Read()
        {
            lock (gate)
            {
                var s = new PerfSample(); if (closed) return s; PdhCollectQueryData(query); double dt = (DateTime.UtcNow - last).TotalSeconds; last = DateTime.UtcNow;
                var use = Values(@"\Processor Information(*)\% Processor Utility"); s.Cpu = Cap(use.Where(x => x.Key == "_Total").Select(x => x.Value).FirstOrDefault());
                s.Cores = use.Where(x => !x.Key.Contains("_Total")).OrderBy(x => int.Parse(x.Key.Split(',')[0])).ThenBy(x => int.Parse(x.Key.Split(',')[1])).Select(x => Cap(x.Value)).ToArray();
                s.Clock = One(@"\Processor Information(_Total)\Processor Frequency") * One(@"\Processor Information(_Total)\% Processor Performance") / 100;
                s.Power = Values(@"\Energy Meter(*)\Power").Where(x => x.Key.EndsWith("_PKG", StringComparison.OrdinalIgnoreCase)).Sum(x => x.Value) / 1000;
                PERFORMANCE p; if (GetPerformanceInfo(out p, Marshal.SizeOf(typeof(PERFORMANCE))))
                {
                    double g = (double)p.Page; s.MemTotal = (double)p.Total * g; s.MemFree = (double)p.Free * g; s.Commit = (double)p.Commit * g; s.CommitLimit = (double)p.CommitLimit * g; s.Cache = (double)p.Cache * g; s.Paged = (double)p.Paged * g; s.Nonpaged = (double)p.Nonpaged * g; s.Handles = p.Handles; s.Processes = p.Processes; s.Threads = p.Threads;
                }
                Gpus(s); Disks(s); Network(s, dt); s.Procs = scan.Read(); if (dt > 0) foreach (var q in s.Procs) q.Cpu *= 100 / dt / Environment.ProcessorCount; return s;
            }
        }

        // 同一引擎上各进程的占用相加，整卡取最忙的引擎，和任务管理器的算法一致
        void Gpus(PerfSample s)
        {
            foreach (var c in cards) s.Gpus.Add(new GpuLoad { Name = c.Name, Luid = c.Luid, Total = c.Total });
            foreach (var e in Values(@"\GPU Engine(*)\Utilization Percentage").Select(x => new { M = Regex.Match(x.Key, @"_luid_(\w+?_\w+?)_phys_\d+_eng_(\d+)_engtype_(.*)$"), x.Value }).Where(x => x.M.Success).GroupBy(x => new { Luid = x.M.Groups[1].Value.ToLowerInvariant(), Engine = x.M.Groups[2].Value, Type = x.M.Groups[3].Value }))
            {
                var g = s.Gpus.FirstOrDefault(x => x.Luid == e.Key.Luid); if (g == null) continue; double v = Cap(e.Sum(x => x.Value)), was; string t = Regex.Replace(e.Key.Type, @"[\s_]*\d+$", "");
                g.Engines[t] = g.Engines.TryGetValue(t, out was) ? Math.Max(was, v) : v; g.Busy = Math.Max(g.Busy, v);
            }
            foreach (var g in s.Gpus) { Func<string, double> mem = path => Values(path).Where(x => x.Key.ToLowerInvariant().Contains("luid_" + g.Luid)).Sum(x => x.Value); g.Used = mem(@"\GPU Adapter Memory(*)\Dedicated Usage"); g.Shared = mem(@"\GPU Adapter Memory(*)\Shared Usage"); }
        }

        void Disks(PerfSample s)
        {
            Func<string, string, double> at = (path, k) => Values(path).Where(x => x.Key == k).Select(x => x.Value).FirstOrDefault();
            foreach (var d in Values(@"\PhysicalDisk(*)\% Idle Time"))
            {
                var m = Regex.Match(d.Key, @"^(\d+)\s*(.*)$"); if (!m.Success) continue;
                s.Disks.Add(new DiskLoad { Index = int.Parse(m.Groups[1].Value), Letters = m.Groups[2].Value.ToUpperInvariant(), Busy = Cap(100 - d.Value), Read = at(@"\PhysicalDisk(*)\Disk Read Bytes/sec", d.Key), Write = at(@"\PhysicalDisk(*)\Disk Write Bytes/sec", d.Key), Latency = at(@"\PhysicalDisk(*)\Avg. Disk sec/Transfer", d.Key) * 1000 });
            }
            s.Disks = s.Disks.OrderBy(d => d.Index).ToList();
        }

        void Network(PerfSample s, double dt)
        {
            try
            {
                var cur = new Dictionary<string, long[]>(); double best = -1;
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(Collector.RealAdapter))
                {
                    var st = n.GetIPStatistics(); var v = new[] { st.BytesReceived, st.BytesSent }; long[] o; cur[n.Id] = v; if (dt <= 0 || !net.TryGetValue(n.Id, out o)) continue;
                    s.Down += Math.Max(0, v[0] - o[0]) / dt; s.Up += Math.Max(0, v[1] - o[1]) / dt; if (v[0] > best) { best = v[0]; s.Adapter = n.Description; s.Link = n.Speed; }
                }
                net = cur;
            }
            catch (NetworkInformationException) { }
        }

        public void Dispose() { lock (gate) { if (!closed) { closed = true; PdhCloseQuery(query); } } }
    }

    // 各程序自上次读取以来占用处理器的秒数
    class ProcScan
    {
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int kind, IntPtr buffer, int size, out int need);
        Dictionary<long, long[]> cpuTimes; long last;

        // 一次取回全部进程，不逐个打开，因此也看得到管理员权限的进程。同名进程合并
        public List<ProcLoad> Read()
        {
            var r = new Dictionary<string, ProcLoad>(); if (IntPtr.Size != 8) return new List<ProcLoad>(); int size = 1 << 20, need; IntPtr b = Marshal.AllocHGlobal(size);
            try
            {
                int hr; while ((hr = NtQuerySystemInformation(5, b, size, out need)) == unchecked((int)0xC0000004) && size < 1 << 26) { size = Math.Max(need, size) + (1 << 18); Marshal.FreeHGlobal(b); b = IntPtr.Zero; b = Marshal.AllocHGlobal(size); }
                if (hr != 0) return new List<ProcLoad>(); var now = new Dictionary<long, long[]>(); IntPtr e = b;
                while (true)
                {
                    int next = Marshal.ReadInt32(e); long pid = Marshal.ReadInt64(e, 80), t = Marshal.ReadInt64(e, 40) + Marshal.ReadInt64(e, 48), born = Marshal.ReadInt64(e, 32), id = pid ^ born, rd = Marshal.ReadInt64(e, 232), wr = Marshal.ReadInt64(e, 240); long[] was; int len = Marshal.ReadInt16(e, 56); IntPtr name = Marshal.ReadIntPtr(e, 64);
                    if (pid != 0)
                    {
                        string k = name == IntPtr.Zero ? "system" : Marshal.PtrToStringUni(name, len / 2).ToLowerInvariant(); ProcLoad p; if (!r.TryGetValue(k, out p)) r[k] = p = new ProcLoad { Key = k };
                        now[id] = new[] { t, rd, wr }; p.Count++; p.Memory += Marshal.ReadInt64(e, 8); if (cpuTimes != null) { if (!cpuTimes.TryGetValue(id, out was)) was = born > last ? new long[3] : now[id]; p.Cpu += Math.Max(0, t - was[0]) / 1e7; p.Read += Math.Max(0, rd - was[1]); p.Write += Math.Max(0, wr - was[2]); } // 上次之后才启动的，从头算
                    }
                    if (next == 0) break; e += next;
                }
                cpuTimes = now; last = DateTime.UtcNow.ToFileTimeUtc(); return r.Values.ToList();
            }
            finally { if (b != IntPtr.Zero) Marshal.FreeHGlobal(b); }
        }
    }

    // 显卡名称和显存。只列举，不创建设备
    static class Dxgi
    {
        [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid id, out IntPtr factory);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int EnumAdapters1(IntPtr self, uint i, out IntPtr adapter);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetDesc1(IntPtr self, out DESC d);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct DESC { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name; public uint Vendor, Device, Sub, Revision; public UIntPtr Dedicated, System, Shared; public uint Low; public int High; public uint Flags; }
        static T Slot<T>(IntPtr o, int i) where T : class { return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), i * IntPtr.Size), typeof(T)) as T; }
        public static List<GpuLoad> Adapters()
        {
            var r = new List<GpuLoad>(); IntPtr f; var id = new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); if (CreateDXGIFactory1(ref id, out f) < 0) return r;
            try
            {
                IntPtr a; for (uint i = 0; Slot<EnumAdapters1>(f, 12)(f, i, out a) >= 0; i++)
                    try { DESC d; if (Slot<GetDesc1>(a, 10)(a, out d) >= 0 && (d.Flags & 2) == 0) r.Add(new GpuLoad { Name = Specs.Clean(d.Name), Luid = "0x" + d.High.ToString("x8") + "_0x" + d.Low.ToString("x8"), Total = (double)d.Dedicated }); } finally { Marshal.Release(a); }
            }
            finally { Marshal.Release(f); }
            return r;
        }
    }

    // 硬件配置。不读序列号等能识别设备的信息
    class Specs
    {
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        public static TimeSpan Uptime { get { return TimeSpan.FromMilliseconds(GetTickCount64()); } }
        public string Machine = "", Os = "", Cpu = "", Board = "", Bios = "", Memory = "", MemoryKind = "", MemorySpeed = "", Screen = "", Battery = "", Driver = ""; public int Cores, Threads, Sticks; public double BaseClock, L2, L3; public Dictionary<int, string[]> Disks = new Dictionary<int, string[]>(); // 型号、类型、容量、状态

        public static string Clean(string s) { return Regex.Replace(Regex.Replace(s ?? "", @"\((R|TM|C)\)|®|™", "", RegexOptions.IgnoreCase), @"\s+", " ").Trim(); }
        static List<ManagementBaseObject> Ask(string sql, string scope = @"root\cimv2")
        {
            try { using (var q = new ManagementObjectSearcher(scope, sql)) { q.Options.Timeout = TimeSpan.FromSeconds(8); return q.Get().Cast<ManagementBaseObject>().ToList(); } }
            catch (ManagementException) { } catch (COMException) { } catch (UnauthorizedAccessException) { }
            return new List<ManagementBaseObject>();
        }
        static string S(ManagementBaseObject o, string k) { return Clean(Convert.ToString(o[k])); }
        static double N(ManagementBaseObject o, string k) { object v = o[k]; return v == null ? 0 : Convert.ToDouble(v); }
        static string Join(string sep, params string[] a) { return string.Join(sep, a.Where(x => !string.IsNullOrEmpty(x))); }
        public static string Capacity(double bytes) { return bytes >= 1e12 ? (bytes / 1e12).ToString("0.#") + " TB" : (bytes / 1e9).ToString("0") + " GB"; }

        static Specs cache;
        public static Specs Load()
        {
            if (cache != null) return cache; var r = new Specs();
            foreach (var o in Ask("select Name,NumberOfCores,NumberOfLogicalProcessors,MaxClockSpeed,L2CacheSize,L3CacheSize from Win32_Processor")) { r.Cpu = S(o, "Name"); r.Cores += (int)N(o, "NumberOfCores"); r.Threads += (int)N(o, "NumberOfLogicalProcessors"); r.BaseClock = N(o, "MaxClockSpeed"); r.L2 += N(o, "L2CacheSize") / 1024; r.L3 += N(o, "L3CacheSize") / 1024; }
            foreach (var o in Ask("select Manufacturer,Model from Win32_ComputerSystem")) r.Machine = Join(" ", S(o, "Manufacturer"), S(o, "Model"));
            foreach (var o in Ask("select Manufacturer,Product from Win32_BaseBoard")) r.Board = Join(" ", S(o, "Manufacturer"), S(o, "Product"));
            foreach (var o in Ask("select SMBIOSBIOSVersion from Win32_BIOS")) r.Bios = S(o, "SMBIOSBIOSVersion");
            foreach (var o in Ask("select Caption,BuildNumber from Win32_OperatingSystem")) r.Os = Join(" ", S(o, "Caption").Replace("Microsoft ", ""), Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion", "")), "(" + S(o, "BuildNumber") + ")");
            var mem = Ask("select Capacity,ConfiguredClockSpeed,SMBIOSMemoryType,Manufacturer from Win32_PhysicalMemory"); if (mem.Count > 0)
            {
                var kinds = new Dictionary<int, string> { { 20, "DDR" }, { 21, "DDR2" }, { 24, "DDR3" }, { 26, "DDR4" }, { 29, "LPDDR3" }, { 30, "LPDDR4" }, { 34, "DDR5" }, { 35, "LPDDR5" } }; string kind; kinds.TryGetValue((int)N(mem[0], "SMBIOSMemoryType"), out kind); double mt = mem.Max(o => N(o, "ConfiguredClockSpeed"));
                r.Sticks = mem.Count; r.MemoryKind = kind ?? ""; r.MemorySpeed = mt > 0 ? mt + " MT/s" : ""; r.Memory = Join(" ", (mem.Sum(o => N(o, "Capacity")) / (1L << 30)).ToString("0") + " GB", r.MemoryKind, r.MemorySpeed);
            }
            foreach (var o in Ask("select DriverVersion,CurrentHorizontalResolution,CurrentVerticalResolution,CurrentRefreshRate from Win32_VideoController where CurrentHorizontalResolution > 0").Take(1)) { r.Driver = S(o, "DriverVersion"); r.Screen = N(o, "CurrentHorizontalResolution") + " × " + N(o, "CurrentVerticalResolution") + (N(o, "CurrentRefreshRate") > 1 ? " " + N(o, "CurrentRefreshRate") + " Hz" : ""); }
            foreach (var o in Ask("select DeviceId,FriendlyName,MediaType,BusType,Size,HealthStatus from MSFT_PhysicalDisk", @"root\Microsoft\Windows\Storage"))
            {
                int i; if (!int.TryParse(S(o, "DeviceId"), out i)) continue; int bus = (int)N(o, "BusType"), media = (int)N(o, "MediaType"), ok = (int)N(o, "HealthStatus");
                r.Disks[i] = new[] { S(o, "FriendlyName"), Join(" ", bus == 17 ? "NVMe" : bus == 11 ? "SATA" : bus == 7 ? "USB" : "", media == 3 ? "HDD" : media == 4 ? "SSD" : ""), Capacity(N(o, "Size")), ok == 0 ? Lang.T("良好", "Healthy") : ok == 1 ? Lang.T("警告", "Warning") : ok == 2 ? Lang.T("异常", "Unhealthy") : "" };
            }
            foreach (var o in Ask("select FullChargedCapacity from BatteryFullChargedCapacity", @"root\wmi")) r.Battery = (N(o, "FullChargedCapacity") / 1000).ToString("0.#") + " Wh";
            return cache = r;
        }
    }
}
