using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MyDashboard.BatteriesApp
{
    /// <summary>Une batterie lue : appareil, pourcentage (-1 = inconnu), en charge, éteint.</summary>
    public class Reading
    {
        public string Id = "", Name = "", Kind = "";   // Kind : casque, manette, bluetooth, pc
        public int Percent = -1;
        public bool Charging, Off;
        public string Detail = "";
    }

    /// <summary>Lecteurs de batterie : casques SteelSeries Arctis Nova 3P/3X (HID), manettes Xbox (XInput), Bluetooth (propriété de Windows), PC portable.</summary>
    public static class Readers
    {
        public static List<Reading> ReadAll(StringBuilder log = null)
        {
            var l = new List<Reading>();
            try { l.AddRange(Arctis(log)); } catch (Exception ex) { if (log != null) log.AppendLine("Arctis : " + ex.Message); }
            try { l.AddRange(Xbox()); } catch (Exception ex) { if (log != null) log.AppendLine("XInput : " + ex.Message); }
            try { l.AddRange(Bluetooth(log)); } catch (Exception ex) { if (log != null) log.AppendLine("Bluetooth : " + ex.Message); }
            try { var p = Laptop(); if (p != null) l.Add(p); } catch { }
            return l;
        }

        // ================================================================ SteelSeries Arctis Nova 3P / 3X sans fil
        // Protocole repris de HeadsetControl (projet libre) : interface 3, page 0xFFC0 ; on envoie 0x00 0xB0,
        // la réponse donne l'état (0x02 = casque éteint), le pourcentage et la charge.

        static readonly Dictionary<string, string> ArctisIds = new Dictionary<string, string> { { "pid_2269", "Arctis Nova 3P" }, { "pid_226d", "Arctis Nova 3X" } };

        public static List<Reading> Arctis(StringBuilder log)
        {
            var res = new List<Reading>();
            foreach (var path in HidPaths())
            {
                var lp = path.ToLowerInvariant();
                if (!lp.Contains("vid_1038") || !lp.Contains("mi_03")) continue;
                var id = ArctisIds.Keys.FirstOrDefault(k => lp.Contains(k));
                if (id == null) continue;
                var r = new Reading { Id = "arctis:" + id, Name = "Casque " + ArctisIds[id], Kind = "casque" };
                byte[] resp = Exchange(path, new byte[] { 0x00, 0xB0 }, 0xB0, log);
                if (resp == null) { r.Off = true; r.Detail = "pas de réponse du récepteur"; res.Add(r); continue; }
                // octet 0 = numéro de rapport (0) ; ensuite les octets de HeadsetControl décalés de 1
                if (resp[2] == 0x02) { r.Off = true; }
                else { r.Percent = Math.Min(100, (int)resp[4]); r.Charging = resp[5] == 0x01; }
                res.Add(r);
            }
            return res;
        }

        /// <summary>Envoie un rapport et lit la réponse dont le 2e octet vaut « expect » (jusqu'à 1,5 s).</summary>
        static byte[] Exchange(string path, byte[] request, byte expect, StringBuilder log)
        {
            using (var h = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero))
            {
                if (h.IsInvalid) { if (log != null) log.AppendLine("ouverture impossible (" + Marshal.GetLastWin32Error() + ") " + path); return null; }
                IntPtr pre;
                int outLen = 64, inLen = 64;
                if (HidD_GetPreparsedData(h, out pre))
                {
                    var caps = new HIDP_CAPS();
                    if (HidP_GetCaps(pre, ref caps) == 0x110000) { outLen = caps.OutputReportByteLength; inLen = caps.InputReportByteLength; }
                    HidD_FreePreparsedData(pre);
                }
                if (log != null) log.AppendLine("HID " + path + " : sortie " + outLen + " o, entrée " + inLen + " o");
                if (outLen < request.Length || inLen < 6) return null;
                var buf = new byte[outLen];
                Array.Copy(request, buf, request.Length);
                using (var ev = new ManualResetEvent(false))
                {
                    if (!IoWithTimeout(h, buf, true, ev, 1000)) { if (log != null) log.AppendLine("écriture refusée (" + Marshal.GetLastWin32Error() + ")"); return null; }
                    var until = DateTime.Now.AddMilliseconds(1500);
                    while (DateTime.Now < until)
                    {
                        var rb = new byte[inLen];
                        if (!IoWithTimeout(h, rb, false, ev, (int)Math.Max(50, (until - DateTime.Now).TotalMilliseconds))) break;
                        if (log != null) log.AppendLine("reçu : " + BitConverter.ToString(rb, 0, Math.Min(12, rb.Length)));
                        if (rb[1] == expect) return rb;
                    }
                }
                return null;
            }
        }

        static bool IoWithTimeout(SafeFileHandle h, byte[] buf, bool write, ManualResetEvent ev, int ms)
        {
            ev.Reset();
            var ov = new NativeOverlapped { EventHandle = ev.SafeWaitHandle.DangerousGetHandle() };
            var pin = GCHandle.Alloc(buf, GCHandleType.Pinned);
            IntPtr pov = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NativeOverlapped)));
            try
            {
                Marshal.StructureToPtr(ov, pov, false);
                uint n;
                bool ok = write ? WriteFile(h, pin.AddrOfPinnedObject(), (uint)buf.Length, out n, pov) : ReadFile(h, pin.AddrOfPinnedObject(), (uint)buf.Length, out n, pov);
                if (!ok)
                {
                    if (Marshal.GetLastWin32Error() != 997) return false;   // ERROR_IO_PENDING
                    if (!ev.WaitOne(ms)) { CancelIoEx(h, pov); GetOverlappedResult(h, pov, out n, true); return false; }
                    if (!GetOverlappedResult(h, pov, out n, false)) return false;
                }
                return n > 0;
            }
            finally { pin.Free(); Marshal.FreeHGlobal(pov); }
        }

        static List<string> HidPaths()
        {
            var res = new List<string>();
            Guid g; HidD_GetHidGuid(out g);
            IntPtr set = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);   // PRESENT | DEVICEINTERFACE
            if (set == new IntPtr(-1)) return res;
            try
            {
                var did = new SP_DEVICE_INTERFACE_DATA(); did.cbSize = Marshal.SizeOf(did);
                for (uint i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref did); i++)
                {
                    uint need;
                    SetupDiGetDeviceInterfaceDetail(set, ref did, IntPtr.Zero, 0, out need, IntPtr.Zero);
                    if (need == 0) continue;
                    IntPtr det = Marshal.AllocHGlobal((int)need);
                    try
                    {
                        Marshal.WriteInt32(det, IntPtr.Size == 8 ? 8 : 6);
                        if (SetupDiGetDeviceInterfaceDetail(set, ref did, det, need, out need, IntPtr.Zero))
                            res.Add(Marshal.PtrToStringUni(new IntPtr(det.ToInt64() + 4)));
                    }
                    finally { Marshal.FreeHGlobal(det); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return res;
        }

        // ================================================================ manettes Xbox

        public static List<Reading> Xbox()
        {
            var res = new List<Reading>();
            for (int u = 0; u < 4; u++)
            {
                XINPUT_STATE st;
                if (XInputGetState(u, out st) != 0) continue;
                XINPUT_BATTERY_INFORMATION bi;
                if (XInputGetBatteryInformation(u, 0, out bi) != 0) continue;
                var r = new Reading { Id = "xinput:" + u, Name = "Manette " + (u + 1), Kind = "manette" };
                if (bi.Type == 1) { r.Charging = true; r.Detail = "branchée par câble"; r.Percent = -1; }
                else if (bi.Type == 0) continue;
                else r.Percent = bi.Level == 0 ? 5 : bi.Level == 1 ? 25 : bi.Level == 2 ? 60 : 100;
                if (bi.Type != 1) r.Detail = "niveau approximatif (la manette ne donne que 4 crans)";
                res.Add(r);
            }
            return res;
        }

        // ================================================================ Bluetooth (ce que Windows affiche dans Paramètres)

        static readonly DEVPROPKEY BtBattery = new DEVPROPKEY { fmtid = new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), pid = 2 };
        static readonly DEVPROPKEY FriendlyName = new DEVPROPKEY { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };
        static readonly DEVPROPKEY DeviceDesc = new DEVPROPKEY { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 2 };

        public static List<Reading> Bluetooth(StringBuilder log)
        {
            var res = new List<Reading>();
            IntPtr set = SetupDiGetClassDevs(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0x06);   // PRESENT | ALLCLASSES
            if (set == new IntPtr(-1)) return res;
            try
            {
                var dd = new SP_DEVINFO_DATA(); dd.cbSize = Marshal.SizeOf(dd);
                var buf = new byte[1024];
                for (uint i = 0; SetupDiEnumDeviceInfo(set, i, ref dd); i++)
                {
                    uint type, size;
                    var key = BtBattery;
                    if (!SetupDiGetDevicePropertyW(set, ref dd, ref key, out type, buf, (uint)buf.Length, out size, 0) || size < 1) continue;
                    int pct = buf[0];
                    string name = Str(set, ref dd, FriendlyName, buf) ?? Str(set, ref dd, DeviceDesc, buf) ?? "Appareil Bluetooth";
                    if (res.Any(x => x.Name == name)) continue;
                    var low = name.ToLowerInvariant();
                    res.Add(new Reading { Id = "bt:" + name, Name = name, Kind = low.Contains("mouse") || low.Contains("souris") ? "souris" : low.Contains("keyboard") || low.Contains("clavier") ? "clavier" : low.Contains("controller") || low.Contains("manette") ? "manette" : "bluetooth", Percent = Math.Min(100, pct), Detail = "Bluetooth" });
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return res;
        }

        static string Str(IntPtr set, ref SP_DEVINFO_DATA dd, DEVPROPKEY k, byte[] buf)
        {
            uint type, size;
            if (!SetupDiGetDevicePropertyW(set, ref dd, ref k, out type, buf, (uint)buf.Length, out size, 0) || size < 2) return null;
            var s = Encoding.Unicode.GetString(buf, 0, (int)size).TrimEnd('\0');
            return s.Length == 0 ? null : s;
        }

        // ================================================================ PC portable

        public static Reading Laptop()
        {
            var ps = System.Windows.Forms.SystemInformation.PowerStatus;
            if ((ps.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) != 0 || ps.BatteryChargeStatus == System.Windows.Forms.BatteryChargeStatus.Unknown) return null;
            return new Reading { Id = "pc", Name = "Batterie du PC", Kind = "pc", Percent = (int)Math.Round(ps.BatteryLifePercent * 100), Charging = ps.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online };
        }

        // ================================================================ Win32

        [StructLayout(LayoutKind.Sequential)] struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid InterfaceClassGuid; public int Flags; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)] struct SP_DEVINFO_DATA { public int cbSize; public Guid ClassGuid; public int DevInst; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)] struct DEVPROPKEY { public Guid fmtid; public uint pid; }
        [StructLayout(LayoutKind.Sequential)]
        struct HIDP_CAPS
        {
            public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes, NumberInputButtonCaps, NumberInputValueCaps, NumberInputDataIndices, NumberOutputButtonCaps, NumberOutputValueCaps, NumberOutputDataIndices, NumberFeatureButtonCaps, NumberFeatureValueCaps, NumberFeatureDataIndices;
        }
        [StructLayout(LayoutKind.Sequential)] struct XINPUT_STATE { public uint PacketNumber; public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
        [StructLayout(LayoutKind.Sequential)] struct XINPUT_BATTERY_INFORMATION { public byte Type; public byte Level; }

        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr data);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data, ref HIDP_CAPS caps);
        [DllImport("setupapi.dll", SetLastError = true)] static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr en, IntPtr hwnd, uint flags);
        [DllImport("setupapi.dll", SetLastError = true)] static extern IntPtr SetupDiGetClassDevs(IntPtr g, IntPtr en, IntPtr hwnd, uint flags);
        [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid g, uint i, ref SP_DEVICE_INTERFACE_DATA d);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA d, IntPtr det, uint size, out uint need, IntPtr info);
        [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint i, ref SP_DEVINFO_DATA d);
        [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiGetDevicePropertyW(IntPtr set, ref SP_DEVINFO_DATA d, ref DEVPROPKEY k, out uint type, byte[] buf, uint size, out uint req, uint flags);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tpl);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteFile(SafeFileHandle h, IntPtr buf, uint len, out uint n, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(SafeFileHandle h, IntPtr buf, uint len, out uint n, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetOverlappedResult(SafeFileHandle h, IntPtr ov, out uint n, bool wait);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool CancelIoEx(SafeFileHandle h, IntPtr ov);
        [DllImport("xinput1_4.dll")] static extern int XInputGetState(int user, out XINPUT_STATE st);
        [DllImport("xinput1_4.dll")] static extern int XInputGetBatteryInformation(int user, byte devType, out XINPUT_BATTERY_INFORMATION bi);
    }
}
