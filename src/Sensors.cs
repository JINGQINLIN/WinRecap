using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace WinRecap
{
    // 扬声器电平：只读取“现在有多响”，这个接口拿不到声音内容
    class SoundMeter
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceEnumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDeviceEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr devices); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice device); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice { [PreserveSig] int Activate(ref Guid iid, int context, IntPtr param, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IManager { [PreserveSig] int a(IntPtr g, int f, IntPtr p); [PreserveSig] int b(IntPtr g, int f, IntPtr p); [PreserveSig] int GetSessionEnumerator(out ISessions s); }
        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISessions { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }
        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISession { [PreserveSig] int GetState(out int s); [PreserveSig] int b(IntPtr p); [PreserveSig] int c(IntPtr p, IntPtr g); [PreserveSig] int d(IntPtr p); [PreserveSig] int e(IntPtr p, IntPtr g); [PreserveSig] int f(IntPtr p); [PreserveSig] int g(IntPtr p, IntPtr g); [PreserveSig] int h(IntPtr p); [PreserveSig] int i(IntPtr p); [PreserveSig] int j(IntPtr p); [PreserveSig] int k(IntPtr p); [PreserveSig] int GetProcessId(out uint pid); }
        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMeter { [PreserveSig] int GetPeakValue(out float peak); }
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IVolume
        {
            [PreserveSig] int a(IntPtr p); [PreserveSig] int b(IntPtr p); [PreserveSig] int c(out uint n); [PreserveSig] int d(float f, IntPtr g); [PreserveSig] int e(float f, IntPtr g); [PreserveSig] int f(out float db);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        }

        IMeter meter; IVolume volume; IManager manager;
        // 默认输出设备会变，由调用方定期刷新
        public void Refresh()
        {
            Release(); object en = null; IDevice dev = null;
            try
            {
                en = new DeviceEnumerator(); if (((IDeviceEnumerator)en).GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null) return;
                object o; Guid m = typeof(IMeter).GUID, v = typeof(IVolume).GUID;
                if (dev.Activate(ref m, 23, IntPtr.Zero, out o) == 0) meter = (IMeter)o;
                if (dev.Activate(ref v, 23, IntPtr.Zero, out o) == 0) volume = (IVolume)o;
                Guid g = typeof(IManager).GUID; if (dev.Activate(ref g, 23, IntPtr.Zero, out o) == 0) manager = (IManager)o;
            }
            catch (COMException) { } catch (InvalidCastException) { }
            finally { if (dev != null) Marshal.ReleaseComObject(dev); if (en != null) Marshal.ReleaseComObject(en); }
        }
        public bool Playing(out double level)
        {
            float p = 0, l = 0; level = 0;
            if (meter == null || meter.GetPeakValue(out p) != 0 || p < 0.002f) return false;
            if (volume != null) volume.GetMasterVolumeLevelScalar(out l); level = l * 100; return true;
        }
        // 此刻正在出声的进程，只看各自有多响
        public System.Collections.Generic.List<uint> Sources()
        {
            var r = new System.Collections.Generic.List<uint>(); ISessions all; int n; if (manager == null || manager.GetSessionEnumerator(out all) != 0) return r;
            try
            {
                if (all.GetCount(out n) != 0) return r;
                for (int i = 0; i < n; i++) { object s; uint pid; float p; if (all.GetSession(i, out s) != 0 || s == null) continue; try { if (((IMeter)s).GetPeakValue(out p) == 0 && p >= .002f && ((ISession)s).GetProcessId(out pid) >= 0 && pid != 0) r.Add(pid); } catch (InvalidCastException) { } finally { Marshal.ReleaseComObject(s); } }
            }
            finally { Marshal.ReleaseComObject(all); }
            return r;
        }
        public void Release() { if (manager != null) Marshal.ReleaseComObject(manager); manager = null; if (meter != null) Marshal.ReleaseComObject(meter); if (volume != null) Marshal.ReleaseComObject(volume); meter = null; volume = null; }
    }

    // 麦克风和摄像头是否被占用：读 Windows 隐私设置里的状态，不会打开设备
    static class CaptureState
    {
        public static bool InUse(string device)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\" + device)) return k != null && Any(k, 0);
        }
        static bool Any(RegistryKey k, int depth)
        {
            object a = k.GetValue("LastUsedTimeStart"), b = k.GetValue("LastUsedTimeStop");
            if (a is long && b is long && (long)b == 0 && (long)a > 0)
                try { if (DateTime.FromFileTimeUtc((long)a) > DateTime.UtcNow.AddHours(-12)) return true; } catch (ArgumentOutOfRangeException) { } // 程序崩溃会留下过期状态
            if (depth < 2) foreach (string n in k.GetSubKeyNames()) using (var s = k.OpenSubKey(n)) if (s != null && Any(s, depth + 1)) return true;
            return false;
        }
    }
}
