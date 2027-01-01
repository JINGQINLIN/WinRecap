using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace WinRecap
{
    // 托盘采集器：每秒看一次前台程序，每 15 秒看一次低频项，每分钟落盘一次。
    class Collector : NativeWindow, IDisposable
    {
        const double IdleAfter = 120, WatchLimit = 3 * 3600;

        readonly Store store; readonly Settings set; readonly EventWaitHandle quit;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 1000 };
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ToolStripMenuItem pause = new ToolStripMenuItem(), open = new ToolStripMenuItem(), exit = new ToolStripMenuItem(), update = new ToolStripMenuItem();
        readonly SoundMeter sound = new SoundMeter();
        readonly double metersPerPixel = Native.MetersPerPixel();
        readonly int headerSize = 8 + 2 * IntPtr.Size;
        readonly IntPtr rawBuffer = Marshal.AllocHGlobal(256);

        Day day; HashSet<string> hidden; DateTime hiddenStamp; string wiped, plusWiped;
        bool sApps, sInput, sSound, sNet, sLoad, sDevice, sMeeting, sAi, sFlow, sVoice, sEnergy, sFriction, sDisk, sMouse, plusOn, wasHung; PlusWatch watch; Plus plus; DateTime lastDisk = DateTime.MinValue; DateTime lastAi = DateTime.MinValue, lastCheck = DateTime.MinValue;
        readonly DateTime started = DateTime.UtcNow; DateTime lastTick = DateTime.UtcNow, lastSave = DateTime.UtcNow, lastSlow = DateTime.MinValue, lastCopy = DateTime.MinValue;
        bool locked, paused, onBattery, multiScreen;
        string lastReal; DateTime lastVoice = DateTime.MinValue, lastScan = DateTime.MinValue; readonly ProcScan procs = new ProcScan(); bool sWindows, beat; readonly WindowWatch windows = new WindowWatch(); readonly CoreMeter cores = new CoreMeter(); readonly BinWatch bin = new BinWatch(); readonly StayWatch stay = new StayWatch(); readonly GpuMeter gpu = new GpuMeter(); bool sHistory; DateTime lastKeep = DateTime.MinValue; int plugged = -1; double capLevel; DateTime capSince;
        IntPtr fgWindow; uint fgPid; string key, name, hint, runKey; double run;
        Native.POINT cursor; int cursorTick; int soundAge;
        Dictionary<string, long[]> net = new Dictionary<string, long[]>();
        readonly Queue<Period> jobs = new Queue<Period>(); Process job; Period jobPeriod; DateTime retryAfter = DateTime.MinValue;

        public Collector(Store s, EventWaitHandle quitSignal)
        {
            store = s; quit = quitSignal; set = new Settings(s.SettingsFile); wiped = set.Get("wiped", ""); plusWiped = set.Get("plus.wiped", "");
            day = store.Load(Today()); LoadHidden();
            CreateHandle(new CreateParams { Caption = "WinRecap" }); watch = new PlusWatch(Handle);
            Native.GetCursorPos(out cursor); Native.WTSRegisterSessionNotification(Handle, 0);
            var menu = new ContextMenuStrip();
            open.Click += delegate { Ui("overview"); }; open.Font = new Font(menu.Font, FontStyle.Bold); menu.Items.Add(open);
            pause.Click += delegate { set.Set("paused", paused ? "0" : "1"); Apply(); }; menu.Items.Add(pause);
            update.Click += delegate { Process.Start(new ProcessStartInfo(Application.ExecutablePath, "update --data \"" + store.Root + "\"") { UseShellExecute = false }); }; menu.Items.Add(update);
            menu.Items.Add(new ToolStripSeparator()); exit.Click += delegate { Application.Exit(); }; menu.Items.Add(exit);
            tray.ContextMenuStrip = menu; tray.MouseClick += delegate(object o, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Ui("overview"); };
            Apply(); tray.Visible = true;
            // 文件被占用、程序正在更新等临时问题，下一秒重试
            timer.Tick += delegate { try { Tick(); } catch (IOException) { } catch (UnauthorizedAccessException) { } catch (System.ComponentModel.Win32Exception) { } catch (InvalidOperationException) { } };
            timer.Start();
        }

        static string Today() { return DateTime.Now.ToString("yyyy-MM-dd"); }
        void Ui(string page) { Process.Start(new ProcessStartInfo(Application.ExecutablePath, "ui " + page + " --data \"" + store.Root + "\"") { UseShellExecute = false }); }

        // 关掉的范围连监听都不注册
        void Apply()
        {
            sApps = set.Scope("apps"); sSound = set.Scope("sound"); sNet = set.Scope("network"); sLoad = set.Scope("load"); sDevice = set.Scope("device"); sMeeting = set.Scope("meeting"); sAi = set.Scope("ai"); sFlow = set.Scope("flow"); sVoice = set.Scope("voice"); sEnergy = set.Scope("energy"); if (!sEnergy) lastScan = DateTime.MinValue;
            sFriction = set.Scope("friction"); sDisk = set.Scope("disk"); sWindows = set.Scope("windows"); sHistory = set.Scope("history"); watch.Keyboard(set.Scope("keys")); watch.Rage = set.Scope("rage"); watch.Trail = set.Scope("trail"); bool any = watch.Listening || watch.Rage || watch.Trail;
            if (!any && plusOn) { plusOn = false; plus = null; } else if (any && !plusOn) { plusOn = true; plus = store.LoadPlus(day.Date); }
            bool input = set.Scope("input"), mouse = input || watch.Rage || watch.Trail;
            if (mouse != sMouse)
            {
                sMouse = mouse; // 这里只注册鼠标（用途 0x02）。键盘只在开启增强报告后由 PlusWatch 注册
                Native.RegisterRawInputDevices(new[] { new Native.RAWINPUTDEVICE { UsagePage = 1, Usage = 2, Flags = mouse ? 0x100u : 1u, Target = mouse ? Handle : IntPtr.Zero } }, 1, (uint)Marshal.SizeOf(typeof(Native.RAWINPUTDEVICE)));
            }
            if (input != sInput)
            {
                sInput = input; if (input) Native.AddClipboardFormatListener(Handle); else Native.RemoveClipboardFormatListener(Handle); // 只收到“变化了”的通知，不读取内容
            }
            if (!sSound && !sVoice) sound.Release(); soundAge = 0; if (!sNet) net.Clear();
            paused = set.On("paused", false); Lang.Load(set); open.Text = Lang.T("打开 WinRecap", "Open WinRecap"); exit.Text = Lang.T("退出", "Quit"); pause.Text = paused ? Lang.T("继续记录", "Resume recording") : Lang.T("暂停记录", "Pause recording"); runKey = null; string v = Updater.Available(set); update.Visible = v != null; update.Text = Lang.T("更新到 ", "Update to ") + v;
            string w = set.Get("wiped", ""); if (w != wiped) { wiped = w; day = new Day(Today()); if (plusOn) plus = new Plus(day.Date); }
            string pw = set.Get("plus.wiped", ""); if (pw != plusWiped) { plusWiped = pw; if (plusOn) plus = new Plus(day.Date); }
            tray.Text = "WinRecap · " + (paused ? Lang.T("已暂停", "Paused") : Lang.T("正在记录", "Recording")); Icon old = tray.Icon; tray.Icon = Brand.Icon(paused); if (old != null) old.Dispose();
        }

        void LoadHidden()
        {
            DateTime stamp = File.Exists(store.HideFile) ? File.GetLastWriteTimeUtc(store.HideFile) : DateTime.MinValue;
            if (hidden != null && stamp == hiddenStamp) return;
            hidden = store.Hidden(); hiddenStamp = stamp; fgWindow = IntPtr.Zero;
            if (hidden.Count > 0) { day.Hide(hidden); if (plus != null) plus.Hide(hidden); store.PurgeHidden(hidden); }
        }

        void Tick()
        {
            if (quit.WaitOne(0)) { Application.Exit(); return; }
            DateTime utc = DateTime.UtcNow, now = DateTime.Now; double dt = (utc - lastTick).TotalSeconds; lastTick = utc;
            try { if (set.Changed()) { set.Load(); Apply(); } } catch (IOException) { }
            if (now.ToString("yyyy-MM-dd") != day.Date) { stay.End(day, 23); SaveNow(); day = store.Load(now.ToString("yyyy-MM-dd")); if (plusOn) plus = store.LoadPlus(day.Date); }
            bool on = !paused && !locked; if (paused || !sWindows) windows.Forget(); else if ((beat = !beat)) windows.Look(day, hidden, utc); // 每 2 秒看一次
            if ((utc - lastSlow).TotalSeconds >= 15 || lastSlow > utc) { double gap = (utc - lastSlow).TotalSeconds; lastSlow = utc; Slow(on, gap < 40 ? gap : 0); }
            if ((utc - lastSave).TotalSeconds >= 60 || lastSave > utc) { SaveNow(); Reports(now); }
            FinishJob(); if ((utc - started).TotalSeconds > 45) Notify(now); // 刚开机时先不打扰
            if (sAi && !paused && (utc - lastAi).TotalHours >= 6 && (utc - started).TotalSeconds > 90) { lastAi = utc; using (Process.Start(new ProcessStartInfo(Application.ExecutablePath, "ai --data \"" + store.Root + "\"") { UseShellExecute = false })) { } } // 单独进程，读完即退
            if (set.On("update.auto", true) && (utc - lastCheck).TotalHours >= 6 && (utc - started).TotalSeconds > 120) CheckUpdate(utc, now);
            if (sDisk && !paused && (utc - lastDisk).TotalHours >= 6 && (utc - started).TotalSeconds > 200 && SystemInformation.PowerStatus.PowerLineStatus != PowerLineStatus.Offline) { lastDisk = utc; using (Process.Start(new ProcessStartInfo(Application.ExecutablePath, "disk --data \"" + store.Root + "\"") { UseShellExecute = false })) { } }
            if (sHistory && !paused && (utc - lastKeep).TotalHours >= 6 && (utc - started).TotalSeconds > 60) { lastKeep = utc; using (Process.Start(new ProcessStartInfo(Application.ExecutablePath, "keep --data \"" + store.Root + "\"") { UseShellExecute = false })) { } } // Windows 的日志只留几周，每天抄一份
            if (dt <= 0 || dt > 5 || !on) { runKey = null; stay.End(day, now.Hour); return; } // dt 过大说明刚从睡眠恢复

            double[] h = day.Hours[now.Hour]; double level;
            if (sSound || sVoice) { if (soundAge-- <= 0) { sound.Refresh(); soundAge = 60; } if (sound.Playing(out level)) { if (sSound) { h[Day.Sound] += dt; h[Day.Volume] += level * dt; } if (sVoice) Voice(utc); } }
            double idle = Native.IdleSeconds(); bool watching = idle >= IdleAfter && idle < WatchLimit && Native.IsFullscreen();
            if (idle >= IdleAfter && !watching) { h[Day.Idle] += dt; runKey = null; stay.End(day, now.Hour); return; }
            Foreground();
            if (key == "lockapp.exe") { runKey = null; stay.End(day, now.Hour); return; } if (sFlow) stay.Look(day, key, now.Hour, dt);
            h[Day.Active] += dt; day.Touch(now); if (watching) h[Day.Watch] += dt;
            if (sDevice) { if (onBattery) h[Day.Battery] += dt; if (multiScreen) h[Day.Screens] += dt; }
            if (sFriction && key != null && key != Day.HiddenKey) { bool hung = fgWindow != IntPtr.Zero && Native.IsHungAppWindow(fgWindow); if (hung) { double[] s = day.StuckOf(key); s[1] += dt; if (!wasHung) s[2]++; } else if (Native.BusyCursor()) day.StuckOf(key)[0] += dt; wasHung = hung; }
            if (sWindows && key != null && key != Day.HiddenKey && !Category.SystemParts.Contains(key)) WindowWatch.Stand(day, key, fgWindow, dt);
            if (key == null || !sApps) return;
            AppUse a = day.App(key, name, hint); a.Hours[now.Hour] += dt;
            if (runKey == null) lastReal = null; if (sFlow) Flow(now); if (key != runKey) { if (runKey != null) h[Day.Switches]++; a.Opens++; runKey = key; run = 0; }
            run += dt; if (run > a.Longest) a.Longest = run;
        }

        // 每天一次，由单独的进程联网，采集器自己从不联网。没连上时 6 小时后再试
        void CheckUpdate(DateTime utc, DateTime now)
        {
            lastCheck = utc; DateTime last; if (DateTime.TryParse(set.Get("update.checked", ""), out last) && last <= now && (now - last).TotalHours < 20) return;
            using (Process.Start(new ProcessStartInfo(Application.ExecutablePath, "check --data \"" + store.Root + "\"") { UseShellExecute = false })) { }
        }

        // 换了程序就记一次来回；中间闪过的系统界面不算。停留满 5 秒的才算当天最先和最后用的
        void Flow(DateTime now)
        {
            if (key == Day.HiddenKey || Category.SystemParts.Contains(key)) return; if (lastReal != null && lastReal != key) day.Pair(lastReal, key); lastReal = key;
            if (key == runKey && run >= 5 && now.Hour >= 5) { if (day.FirstApp == "") day.FirstApp = key; day.LastApp = key; }
        }
        // 每 5 秒看一次是谁在出声
        void Voice(DateTime utc)
        {
            double gap = (utc - lastVoice).TotalSeconds; if (gap < 5 && gap >= 0) return; lastVoice = utc; if (gap > 10 || gap < 0) gap = 5;
            foreach (string k in sound.Sources().Select(Native.ProcessPath).Where(p => p != null).Select(p => Path.GetFileName(p).ToLowerInvariant()).Distinct()) if (!hidden.Contains(k)) day.LoadOf(k)[1] += gap;
        }
        // 每分钟扫一次各程序用了多少处理器时间，后台程序也算
        void Energy(bool record, DateTime utc)
        {
            double age = (utc - lastScan).TotalSeconds; if (age < 60 && age >= 0) return; bool fresh = lastScan != DateTime.MinValue && age < 120 && age >= 0; lastScan = utc; var all = procs.Read();
            if (record && fresh) foreach (var p in all) if (p.Key.EndsWith(".exe") && !hidden.Contains(p.Key)) { if (p.Cpu > 0) day.LoadOf(p.Key)[0] += p.Cpu; double[] u = day.UsageOf(p.Key); u[0] = Math.Max(u[0], p.Memory / 1048576); u[1] += p.Read / 1048576; u[2] += p.Write / 1048576; }
        }

        void Foreground()
        {
            IntPtr w = Native.RealWindow(Native.GetForegroundWindow()); uint pid; if (w == IntPtr.Zero) { key = null; fgWindow = w; return; }
            Native.GetWindowThreadProcessId(w, out pid); if (w == fgWindow && pid == fgPid) return;
            fgWindow = w; fgPid = pid; string path = Native.ForegroundPath(w, pid);
            if (path == null) { key = null; return; }
            key = Path.GetFileName(path).ToLowerInvariant();
            if (hidden.Contains(key)) { key = Day.HiddenKey; name = "已隐藏"; hint = ""; }
            else { name = Category.FriendlyName(path); hint = Category.HintOf(path); }
        }

        void Slow(bool record, double gap)
        {
            LoadHidden(); double[] h = day.Hours[DateTime.Now.Hour];
            if (sDevice) { onBattery = SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline; multiScreen = SystemInformation.MonitorCount > 1; Power(record); }
            if (sLoad) { double c = Native.CpuPercent(); if (record && gap > 0 && c >= 0) { h[Day.Cpu] += c * gap; h[Day.Mem] += Native.MemoryPercent() * gap; h[Day.LoadSecs] += gap; } }
            if (sMeeting && record && gap > 0) { if (CaptureState.InUse("microphone")) h[Day.Mic] += gap; if (CaptureState.InUse("webcam")) h[Day.Cam] += gap; }
            if (sEnergy) Energy(record, DateTime.UtcNow); if (sFlow && record) { double[] w = day.Hourly("windows.max"); int at = DateTime.Now.Hour; w[at] = Math.Max(w[at], Native.WindowCount()); }
            if (sNet) Network(record, h); if (sLoad) { cores.Look(day, record); gpu.Look(day, DateTime.Now.Hour, DateTime.UtcNow, !record || SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline); } if (sDisk && record) bin.Look(day, DateTime.Now.Hour, DateTime.UtcNow); if (sWindows && !paused) windows.Age(day, hidden, DateTime.UtcNow);
        }

        // 每小时最高和最低的电量，插上和拔下电源的次数。没有电池的电脑不记
        void Power(bool record)
        {
            var p = SystemInformation.PowerStatus; if (p.BatteryChargeStatus == BatteryChargeStatus.Unknown || (p.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) != 0 || p.BatteryLifePercent > 1) return; int on = p.PowerLineStatus == PowerLineStatus.Online ? 1 : p.PowerLineStatus == PowerLineStatus.Offline ? 0 : -1, hour = DateTime.Now.Hour; if (on < 0) return;
            if (record) { double v = Math.Round(p.BatteryLifePercent * 100); double[] hi = day.Hourly("power.high.max"), low = day.Hourly("power.used.max"); hi[hour] = Math.Max(hi[hour], v); low[hour] = Math.Max(low[hour], 100 - v); if (plugged >= 0 && on != plugged) day.Hourly(on == 1 ? "power.plug" : "power.unplug")[hour]++; } plugged = on;
            // 插着电却不再充，半小时都停在同一个位置，说明设了充电上限
            double now = p.BatteryLifePercent * 100; if (on != 1 || (p.BatteryChargeStatus & BatteryChargeStatus.Charging) != 0 || now < 40 || now > 95 || Math.Abs(now - capLevel) > 1) { capLevel = now; capSince = DateTime.UtcNow; } else if (record && (DateTime.UtcNow - capSince).TotalMinutes >= 30) { double[] c = day.Hourly("power.cap.max"); c[hour] = Math.Max(c[hour], Math.Round(now)); }
        }
        // 记到正在用的程序上
        void Hand(int what, double n) { if (sApps && key != null && key != Day.HiddenKey && !Category.SystemParts.Contains(key)) day.HandsOf(key)[what] += n; }

        void Network(bool record, double[] h)
        {
            try
            {
                var cur = new Dictionary<string, long[]>();
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (!RealAdapter(n)) continue;
                    var s = n.GetIPStatistics(); var v = new[] { s.BytesReceived, s.BytesSent }; long[] o; cur[n.Id] = v;
                    if (!record || !net.TryGetValue(n.Id, out o)) continue;
                    if (v[0] >= o[0]) h[Day.Down] += (v[0] - o[0]) / 1048576.0;
                    if (v[1] >= o[1]) h[Day.Up] += (v[1] - o[1]) / 1048576.0;
                }
                net = cur;
            }
            catch (NetworkInformationException) { }
        }
        public static bool RealAdapter(NetworkInterface n) { return n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel && n.NetworkInterfaceType != NetworkInterfaceType.Ppp && !IsVirtual(n.Description); }
        static bool IsVirtual(string d)
        {
            d = d.ToLowerInvariant(); return new[] { "virtual", "vmware", "hyper-v", "tap-", "wintun", "tunnel", "vpn", "wireguard", "filter", "qos", "wfp" }.Any(d.Contains);
        }

        // ---------- 定时报告 ----------
        void Reports(DateTime now)
        {
            if (job != null || jobs.Count > 0 || now < retryAfter) return;
            foreach (Period p in Period.Due(set, now)) jobs.Enqueue(p);
        }

        void FinishJob()
        {
            if (job != null)
            {
                if (!job.HasExited) return;
                int code = job.ExitCode; job.Dispose(); job = null;
                if (code == 1) { jobs.Clear(); retryAfter = DateTime.Now.AddMinutes(30); } // 失败稍后再试；3 表示该周期没有数据
                else if (code == 3) set.Set("done." + jobPeriod.Kind, jobPeriod.Key);
                else { string wait = set.Get("notify", ""); set.Set("done." + jobPeriod.Kind, jobPeriod.Key, "notify", wait == "" ? jobPeriod.Key : wait + "," + jobPeriod.Key); } // 待提醒的报告存盘，关机也不会丢
            }
            if (jobs.Count > 0)
            {
                jobPeriod = jobs.Dequeue();
                job = Process.Start(new ProcessStartInfo(Application.ExecutablePath, "report --period " + jobPeriod.Kind + " --date " + jobPeriod.Start.ToString("yyyy-MM-dd") + " --data \"" + store.Root + "\"") { UseShellExecute = false });
            }
        }

        // 锁屏、离开或全屏时顺延，等到正常使用电脑时再提醒
        void Notify(DateTime now)
        {
            string keys = set.Get("notify", ""); DateTime after; if (keys == "" || job != null || jobs.Count > 0 || locked || !Native.CanNotify() || DateTime.TryParse(set.Get("notify.after", ""), out after) && now < after && after < now.AddHours(2)) return;
            set.Set("notify", "", "notify.after", ""); Process.Start(new ProcessStartInfo(Application.ExecutablePath, "toast " + keys + " --data \"" + store.Root + "\"") { UseShellExecute = false });
        }

        public void SaveNow()
        {
            lastSave = DateTime.UtcNow;
            try { store.Save(day); if (plus != null) store.SavePlus(plus); } catch (IOException) { } catch (UnauthorizedAccessException) { } // 下一分钟重试
        }

        protected override void WndProc(ref Message m)
        {
            bool on = !paused && !locked;
            if (m.Msg == Native.WM_INPUT && (on || watch.Listening)) Input(m.LParam, on);
            else if (m.Msg == Native.WM_CLIPBOARDUPDATE && on && sInput)
            {
                DateTime t = DateTime.UtcNow; // 一次复制常触发多次通知
                if ((t - lastCopy).TotalMilliseconds > 500) { day.Hours[DateTime.Now.Hour][Day.Copies]++; Hand(2, 1); }
                lastCopy = t;
            }
            else if (m.Msg == 0x219 && (int)m.WParam == 0x8000 && m.LParam != IntPtr.Zero && Marshal.ReadInt32(m.LParam, 4) == 2 && on && sDevice) day.Hours[DateTime.Now.Hour][Day.Usb]++; // 插入可移动磁盘
            else if (m.Msg == Native.WM_WTSSESSION_CHANGE)
            {
                int e = (int)m.WParam;
                if (e == Native.WTS_SESSION_LOCK) { locked = true; runKey = null; SaveNow(); }
                if (e == Native.WTS_SESSION_UNLOCK) { locked = false; if (!paused && sDevice) day.Unlocks++; }
            }
            else if (m.Msg == Native.WM_ENDSESSION && m.WParam != IntPtr.Zero) SaveNow();
            base.WndProc(ref m);
        }

        void Input(IntPtr handle, bool on)
        {
            uint size = 256; uint got = Native.GetRawInputData(handle, 0x10000003, rawBuffer, ref size, (uint)headerSize);
            if (got == uint.MaxValue || got < headerSize + 16) return;
            if (Marshal.ReadInt32(rawBuffer) == 1) { if (on && plus != null) watch.OnKey(Marshal.ReadInt16(rawBuffer, headerSize + 6), (Marshal.ReadInt16(rawBuffer, headerSize + 2) & 1) != 0, plus, key == Day.HiddenKey || key != null && Category.SystemParts.Contains(key) ? null : key, hint == "game", DateTime.Now); return; }
            if (!on || got < headerSize + 24 || Marshal.ReadInt32(rawBuffer) != 0) return;
            int buttons = (ushort)Marshal.ReadInt16(rawBuffer, headerSize + 4);
            if (buttons != 0)
            {
                double[] h = day.Hours[DateTime.Now.Hour];
                if (sInput && (buttons & 0x15) != 0) { h[Day.Clicks]++; Hand(0, 1); } if (sInput) for (int i = 0; i < 5; i++) if ((buttons & new[] { 1, 4, 16, 64, 256 }[i]) != 0) day.Hourly(new[] { "mouse.left", "mouse.right", "mouse.middle", "mouse.back", "mouse.forward" }[i])[DateTime.Now.Hour]++; if (plus != null && (buttons & 1) != 0) { Native.POINT c; if (Native.GetCursorPos(out c)) watch.OnClick(new Point(c.X, c.Y), DateTime.UtcNow, key == Day.HiddenKey ? null : key, hint == "game", plus); }
                if (sInput && (buttons & 0x400) != 0) { double roll = Marshal.ReadInt16(rawBuffer, headerSize + 6) / 120.0; h[Day.Wheel] += Math.Abs(roll); day.Hourly(roll > 0 ? "wheel.up" : "wheel.down")[DateTime.Now.Hour] += Math.Abs(roll); Hand(1, Math.Abs(roll)); }
            }
            int now = Environment.TickCount; if (unchecked(now - cursorTick) < 15) return; // 高回报率鼠标也只取约 60 次/秒
            cursorTick = now; Native.POINT p; if (!Native.GetCursorPos(out p)) return;
            if (plus != null) watch.OnMove(new Point(p.X, p.Y), plus); if (!sInput) { cursor = p; return; }
            double dx = p.X - cursor.X, dy = p.Y - cursor.Y; cursor = p; // 只累加距离，不保存坐标
            if (dx != 0 || dy != 0) { double far = Math.Sqrt(dx * dx + dy * dy) * metersPerPixel; day.Hours[DateTime.Now.Hour][Day.Meters] += far; Hand(3, far); }
        }

        public void Dispose()
        {
            timer.Dispose(); stay.End(day, DateTime.Now.Hour); SaveNow(); tray.Visible = false; tray.Dispose(); sound.Release();
            Native.WTSUnRegisterSessionNotification(Handle); Native.RemoveClipboardFormatListener(Handle); DestroyHandle(); Marshal.FreeHGlobal(rawBuffer);
        }
    }

    static class Brand
    {
        // 标志：一圈 24 小时刻度，缺口是休息的时间
        public static Bitmap Draw(int size, Color c)
        {
            var b = new Bitmap(size, size);
            using (var g = Graphics.FromImage(b)) using (var p = new Pen(c, size * .15f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
            using (var f = new SolidBrush(c))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; float m = size * .14f;
                g.DrawArc(p, m, m, size - 2 * m, size - 2 * m, 20, 275); g.FillEllipse(f, size * .4f, size * .4f, size * .2f, size * .2f);
            }
            return b;
        }
        public static Icon Icon(bool grey)
        {
            using (var b = Draw(32, grey ? Color.Gray : Color.FromArgb(37, 125, 224))) { IntPtr h = b.GetHicon(); try { using (Icon t = System.Drawing.Icon.FromHandle(h)) return (Icon)t.Clone(); } finally { Native.DestroyIcon(h); } }
        }
    }
}
