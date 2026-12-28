using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace WinRecap
{
    // 用 Windows 自带的 WebView2 运行时显示报告。直接调用运行时，不附带额外的 DLL。
    class WebHost : HwndHost
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [ComImport, Guid("B96D755E-0319-4E92-A296-23436F46A1FC"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IEnvironment { void CreateController(IntPtr hwnd, IControllerReady ready); }
        [ComImport, Guid("4D00C0D1-9434-4EB6-8078-8697A560334F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IController
        {
            void a1(); void SetVisible(int v); void a3(); void SetBounds(RECT r); void a5(); void a6(); void a7(); void a8(); void a9(); void a10(); void a11(); void a12(); void a13(); void a14(); void a15(); void a16(); void a17(); void a18(); void a19(); void a20(); void a21(); void Close(); void GetWebView(out IWebView w);
        }
        [ComImport, Guid("76ECEACB-0462-4D94-AC83-423A6793775E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IWebView { void GetSettings(out ISettings s); void a2(); void Navigate([MarshalAs(UnmanagedType.LPWStr)] string uri); void a4(); void a5(); void a6(); void a7(); void a8(); void a9(); void a10(); void a11(); void a12(); void a13(); void a14(); void a15(); void a16(); void a17(); void a18(); void a19(); void a20(); void a21(); void a22(); void a23(); void a24(); void a25(); void a26(); void a27(); void a28(); void a29(); void a30(); void a31(); void AddMessage(IMessageReady h, out long token); }
        [ComImport, Guid("57213F19-00E6-49FA-8E07-898EA01ECBD2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMessageReady { [PreserveSig] int Invoke(IntPtr sender, IMessageArgs a); }
        [ComImport, Guid("0F99A40C-E962-4207-9E92-E3D542EFF849"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMessageArgs { void a1(); void a2(); [PreserveSig] int GetText([MarshalAs(UnmanagedType.LPWStr)] out string s); }
        [ComImport, Guid("E562E4F0-D7FA-43AC-8D71-C05150499F00"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface ISettings { void a1(); void a2(); void a3(); void SetWebMessage(int v); void a5(); void a6(); void a7(); void SetStatusBar(int v); void a9(); void SetDevTools(int v); void a11(); void SetContextMenus(int v); void a13(); void SetHostObjects(int v); }
        [ComImport, Guid("4E8A3389-C9D8-4BD2-B6B5-124FEE6CC14D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IEnvironmentReady { [PreserveSig] int Invoke(int hr, IEnvironment e); }
        [ComImport, Guid("6C4819F3-C9B7-4260-8127-C9F5BDE7F68C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IControllerReady { [PreserveSig] int Invoke(int hr, IController c); }

        [ComImport, Guid("9E6B0E8F-86AD-4E81-8147-A9B5EDB68650"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface ISettings8 { void a1(); void a2(); void a3(); void a4(); void a5(); void a6(); void a7(); void a8(); void a9(); void a10(); void a11(); void a12(); void a13(); void a14(); void a15(); void a16(); void a17(); void a18(); void a19(); void a20(); void a21(); void a22(); void a23(); void a24(); void a25(); void a26(); void a27(); void a28(); void a29(); void a30(); void a31(); void a32(); void a33(); void SetReputationCheck(int v); }

        class EnvironmentReady : IEnvironmentReady { readonly WebHost h; public EnvironmentReady(WebHost x) { h = x; } public int Invoke(int hr, IEnvironment e) { if (hr < 0 || e == null) h.Fail(); else try { e.CreateController(h.child, h.controllerReady = new ControllerReady(h)); } catch (COMException) { h.Fail(); } return 0; } }
        class ControllerReady : IControllerReady { readonly WebHost h; public ControllerReady(WebHost x) { h = x; } public int Invoke(int hr, IController c) { if (hr < 0 || c == null) h.Fail(); else h.Ready(c); return 0; } }

        class MessageReady : IMessageReady { readonly WebHost h; public MessageReady(WebHost x) { h = x; } public int Invoke(IntPtr s, IMessageArgs a) { string t; if (a.GetText(out t) >= 0 && t != null && h.Message != null) h.Dispatcher.BeginInvoke(new Action(() => h.Message(t))); return 0; } }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateEnvironment([MarshalAs(UnmanagedType.U1)] bool checkRunning, int runtime, [MarshalAs(UnmanagedType.LPWStr)] string data, IntPtr options, IEnvironmentReady ready);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryEx(string f, IntPtr r, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr m, string n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);

        [StructLayout(LayoutKind.Sequential, Size = 80)] struct PAINT { public IntPtr Dc; }
        [DllImport("user32.dll")] static extern IntPtr BeginPaint(IntPtr h, out PAINT p);
        [DllImport("user32.dll")] static extern bool EndPaint(IntPtr h, ref PAINT p);
        [DllImport("user32.dll")] static extern int FillRect(IntPtr dc, ref RECT r, IntPtr brush);
        [DllImport("gdi32.dll")] static extern IntPtr CreateSolidBrush(int color);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);

        IntPtr child; IController controller; IWebView view; IEnvironmentReady environmentReady; IControllerReady controllerReady; string page; readonly string data, query; readonly int back; bool closed;
        IMessageReady messageReady; public event Action Failed; public event Action<string> Message;
        // 底色和报告页面一致，加载期间不会闪白。look 是用户指定的外观，跟随系统时为空
        public WebHost(string dataDir, string file, bool dark, string look, string accent) { data = dataDir; page = file; back = dark ? 0x191919 : 0xFFFFFF; query = "?" + (look == "" ? "" : look + "&") + accent; }

        static string Runtime()
        {
            string arch = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") == "ARM64" ? "arm64" : IntPtr.Size == 8 ? "x64" : "x86";
            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser }) using (var b = RegistryKey.OpenBaseKey(hive, RegistryView.Registry32)) using (var k = b.OpenSubKey(@"SOFTWARE\Microsoft\EdgeUpdate\ClientState\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}"))
            {
                string d = k == null ? null : k.GetValue("EBWebView") as string; if (d == null) continue; string f = Path.Combine(d, "EBWebView", arch, "EmbeddedBrowserWebView.dll"); if (File.Exists(f)) return f;
            }
            return null;
        }

        protected override HandleRef BuildWindowCore(HandleRef parent)
        {
            child = CreateWindowEx(0, "static", "", 0x40000000 | 0x10000000 | 0x02000000, 0, 0, 10, 10, parent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            Dispatcher.BeginInvoke(new Action(Start)); return new HandleRef(this, child);
        }
        protected override IntPtr WndProc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x14) { handled = true; return (IntPtr)1; }
            if (msg == 0x0F) { PAINT p; RECT r; IntPtr dc = BeginPaint(h, out p), b = CreateSolidBrush(back); GetClientRect(h, out r); FillRect(dc, ref r, b); DeleteObject(b); EndPaint(h, ref p); handled = true; return IntPtr.Zero; }
            return base.WndProc(h, msg, w, l, ref handled);
        }
        void Start()
        {
            Environment.SetEnvironmentVariable("WEBVIEW2_DEFAULT_BACKGROUND_COLOR", "0xFF" + back.ToString("X6"));
            // 组件本身也断网：不走系统代理，域名一律不解析，并关掉后台联网功能
            Environment.SetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS", "--proxy-server=127.0.0.1:9 --proxy-bypass-list=<-loopback> --host-resolver-rules=\"MAP * ~NOTFOUND\" --disable-background-networking --disable-component-update --disable-domain-reliability --disable-sync --disable-default-apps --disable-breakpad --disable-crash-reporter --disable-client-side-phishing-detection --metrics-recording-only --no-first-run --no-pings --disable-features=msSmartScreenProtection");
            string dll = Runtime(); IntPtr m = dll == null ? IntPtr.Zero : LoadLibraryEx(dll, IntPtr.Zero, 0x1100), f = m == IntPtr.Zero ? IntPtr.Zero : GetProcAddress(m, "CreateWebViewEnvironmentWithOptionsInternal"); if (f == IntPtr.Zero) { Fail(); return; }
            var create = (CreateEnvironment)Marshal.GetDelegateForFunctionPointer(f, typeof(CreateEnvironment)); if (create(true, 0, data, IntPtr.Zero, environmentReady = new EnvironmentReady(this)) < 0) Fail();
        }
        void Fail() { if (!closed && Failed != null) Dispatcher.BeginInvoke(Failed); }
        void Ready(IController c)
        {
            if (closed) { c.Close(); return; } controller = c; c.GetWebView(out view); ISettings s; view.GetSettings(out s); s.SetWebMessage(1); long token; view.AddMessage(messageReady = new MessageReady(this), out token); // 只接受窗口按钮的几个固定指令
            s.SetHostObjects(0); s.SetStatusBar(0); s.SetDevTools(0); s.SetContextMenus(0); var s8 = s as ISettings8; if (s8 != null) s8.SetReputationCheck(0); // 关闭 SmartScreen 联网检查，报告是本机生成的
            Fit(); view.Navigate(Url(page));
        }
        public void Navigate(string file) { page = file; if (view != null) view.Navigate(Url(file)); }
        string Url(string file) { return new Uri(file).AbsoluteUri + query + "#" + Lang.Code; } // 报告里有两种语言，按软件的设置打开
        void Fit() { RECT r; if (controller != null && GetClientRect(child, out r)) controller.SetBounds(r); }
        protected override void OnWindowPositionChanged(Rect r) { base.OnWindowPositionChanged(r); Fit(); }
        protected override void DestroyWindowCore(HandleRef h) { closed = true; if (controller != null) try { controller.Close(); } catch (COMException) { } controller = null; view = null; DestroyWindow(h.Handle); }
    }
}
