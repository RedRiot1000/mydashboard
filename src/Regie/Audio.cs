using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace MyDashboard.RegieApp
{
    // ===================== Interop Windows Core Audio =====================

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey { public Guid fmtid; public int pid; }

    [StructLayout(LayoutKind.Sequential)]
    struct PropVariant
    {
        public ushort vt; public ushort r1, r2, r3; public IntPtr p; public IntPtr p2;
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr guid, int flags, out IntPtr ctrl);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr guid, int flags, out IntPtr vol);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator e);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, out IAudioSessionControl2 session);
    }

    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        // IAudioSessionControl
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid ctx);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid ctx);
        [PreserveSig] int GetGroupingParam(out Guid g);
        [PreserveSig] int SetGroupingParam(ref Guid g, ref Guid ctx);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr n);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr n);
        // IAudioSessionControl2
        [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetProcessId(out uint pid);
        [PreserveSig] int IsSystemSoundsSession();
        [PreserveSig] int SetDuckingPreference(bool optOut);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid ctx);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute(bool mute, ref Guid ctx);
        [PreserveSig] int GetMute(out bool mute);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr n);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr n);
        [PreserveSig] int GetChannelCount(out int count);
        [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid ctx);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(int ch, float db, ref Guid ctx);
        [PreserveSig] int SetChannelVolumeLevelScalar(int ch, float level, ref Guid ctx);
        [PreserveSig] int GetChannelVolumeLevel(int ch, out float db);
        [PreserveSig] int GetChannelVolumeLevelScalar(int ch, out float level);
        [PreserveSig] int SetMute(bool mute, ref Guid ctx);
        [PreserveSig] int GetMute(out bool mute);
    }

    // ===================== Modèle =====================

    /// <summary>Une application qui fait du son (toutes ses sessions audio regroupées).</summary>
    public class AppAudio
    {
        public string Key;          // nom d'exe (ou "#system")
        public string Name;         // nom affiché
        public string ExePath;      // pour l'icône
        internal List<ISimpleAudioVolume> Volumes = new List<ISimpleAudioVolume>();
        internal List<IAudioMeterInformation> Meters = new List<IAudioMeterInformation>();

        public float Volume
        {
            get { float v = 1; if (Volumes.Count > 0) Volumes[0].GetMasterVolume(out v); return v; }
            set { Guid g = Guid.Empty; foreach (var s in Volumes) s.SetMasterVolume(Math.Max(0, Math.Min(1, value)), ref g); }
        }
        public bool Muted
        {
            get { bool m = false; if (Volumes.Count > 0) Volumes[0].GetMute(out m); return m; }
            set { Guid g = Guid.Empty; foreach (var s in Volumes) s.SetMute(value, ref g); }
        }
        public float Peak
        {
            get
            {
                float best = 0;
                foreach (var m in Meters) { float p; if (m.GetPeakValue(out p) == 0 && p > best) best = p; }
                return best;
            }
        }
    }

    /// <summary>Volume général du périphérique de sortie par défaut + sessions par appli.</summary>
    public class AudioMixer
    {
        static readonly Guid IID_SessionManager2 = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
        static readonly Guid IID_EndpointVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        static readonly Guid IID_Meter = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");
        const int CLSCTX_ALL = 23;

        IMMDeviceEnumerator enumerator;
        IAudioEndpointVolume master;
        IAudioMeterInformation masterMeter;
        public string DeviceId { get; private set; }
        public string DeviceName { get; private set; }

        public AudioMixer()
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        }

        IMMDevice DefaultDevice()
        {
            IMMDevice dev;
            if (enumerator.GetDefaultAudioEndpoint(0 /*eRender*/, 1 /*eMultimedia*/, out dev) != 0) return null;
            return dev;
        }

        /// <summary>Relit le périphérique par défaut et la liste des applis. Renvoie les applis triées.</summary>
        public List<AppAudio> Refresh()
        {
            var result = new List<AppAudio>();
            var dev = DefaultDevice();
            if (dev == null) { DeviceId = null; DeviceName = "Aucune sortie audio"; master = null; masterMeter = null; return result; }

            string id; dev.GetId(out id);
            if (id != DeviceId)
            {
                DeviceId = id;
                DeviceName = ReadFriendlyName(dev);
                object o; Guid g = IID_EndpointVolume;
                master = dev.Activate(ref g, CLSCTX_ALL, IntPtr.Zero, out o) == 0 ? (IAudioEndpointVolume)o : null;
                g = IID_Meter;
                masterMeter = dev.Activate(ref g, CLSCTX_ALL, IntPtr.Zero, out o) == 0 ? (IAudioMeterInformation)o : null;
            }

            object mgrObj; Guid gm = IID_SessionManager2;
            if (dev.Activate(ref gm, CLSCTX_ALL, IntPtr.Zero, out mgrObj) != 0) return result;
            var mgr = (IAudioSessionManager2)mgrObj;
            IAudioSessionEnumerator sessions;
            if (mgr.GetSessionEnumerator(out sessions) != 0) return result;
            int count; sessions.GetCount(out count);

            var byKey = new Dictionary<string, AppAudio>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < count; i++)
            {
                IAudioSessionControl2 s;
                if (sessions.GetSession(i, out s) != 0 || s == null) continue;
                int state; s.GetState(out state);
                if (state == 2 /*expirée*/) continue;

                string key, name, exe = null;
                if (s.IsSystemSoundsSession() == 0) { key = "#system"; name = "Sons système"; }
                else
                {
                    uint pid; s.GetProcessId(out pid);
                    exe = ProcessPath(pid);
                    if (exe == null) continue; // processus disparu
                    key = Path.GetFileNameWithoutExtension(exe);
                    name = FriendlyAppName(exe, key);
                }

                AppAudio app;
                if (!byKey.TryGetValue(key, out app))
                {
                    app = new AppAudio { Key = key, Name = name, ExePath = exe };
                    byKey[key] = app;
                }
                app.Volumes.Add((ISimpleAudioVolume)s);
                app.Meters.Add((IAudioMeterInformation)s);
            }

            result.AddRange(byKey.Values.Where(a => a.Key != "#system").OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase));
            AppAudio sys;
            if (byKey.TryGetValue("#system", out sys)) result.Add(sys);
            return result;
        }

        public float MasterVolume
        {
            get { float v = 0; if (master != null) master.GetMasterVolumeLevelScalar(out v); return v; }
            set { if (master == null) return; Guid g = Guid.Empty; master.SetMasterVolumeLevelScalar(Math.Max(0, Math.Min(1, value)), ref g); }
        }
        public bool MasterMuted
        {
            get { bool m = false; if (master != null) master.GetMute(out m); return m; }
            set { if (master == null) return; Guid g = Guid.Empty; master.SetMute(value, ref g); }
        }
        public float MasterPeak
        {
            get { float p = 0; if (masterMeter != null) masterMeter.GetPeakValue(out p); return p; }
        }

        // ---------- utilitaires ----------

        static string ReadFriendlyName(IMMDevice dev)
        {
            try
            {
                IPropertyStore store;
                if (dev.OpenPropertyStore(0, out store) != 0) return "Sortie audio";
                var key = new PropertyKey { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };
                PropVariant v;
                if (store.GetValue(ref key, out v) == 0 && v.vt == 31 /*VT_LPWSTR*/)
                {
                    string s = Marshal.PtrToStringUni(v.p);
                    PropVariantClear(ref v);
                    return s;
                }
            }
            catch { }
            return "Sortie audio";
        }

        static readonly Dictionary<string, string> nameCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        static string FriendlyAppName(string exe, string fallback)
        {
            string n;
            if (nameCache.TryGetValue(exe, out n)) return n;
            n = fallback;
            try
            {
                var fvi = FileVersionInfo.GetVersionInfo(exe);
                if (!string.IsNullOrWhiteSpace(fvi.FileDescription)) n = fvi.FileDescription.Trim();
                else if (!string.IsNullOrWhiteSpace(fvi.ProductName)) n = fvi.ProductName.Trim();
            }
            catch { }
            n = GameNames.Label(exe, n);
            if (n.Length > 40) n = n.Substring(0, 40);
            nameCache[exe] = n;
            return n;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(int access, bool inherit, uint pid);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr h);
        [DllImport("ole32.dll")]
        static extern int PropVariantClear(ref PropVariant v);

        static string ProcessPath(uint pid)
        {
            IntPtr h = OpenProcess(0x1000 /*QUERY_LIMITED_INFORMATION*/, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024); int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
            }
            finally { CloseHandle(h); }
        }
    }
}
