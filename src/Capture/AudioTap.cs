using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using MyDashboard.RegieApp;

namespace MyDashboard.CaptureApp
{
    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint padding);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long def, out long min);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr h);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out int frames, out int flags, out long devicePos, out long qpcPos);
        [PreserveSig] int ReleaseBuffer(int frames);
        [PreserveSig] int GetNextPacketSize(out int frames);
    }

    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivateAudioInterfaceCompletionHandler
    {
        [PreserveSig] int ActivateCompleted(IActivateAudioInterfaceAsyncOperation op);
    }

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivateAudioInterfaceAsyncOperation
    {
        [PreserveSig] int GetActivateResult(out int hr, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
    }

    [ComImport, Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAgileObject { }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    class ActivateHandler : IActivateAudioInterfaceCompletionHandler, IAgileObject
    {
        public readonly ManualResetEvent Done = new ManualResetEvent(false);
        public int Hr = -1;
        public object Client;
        public int ActivateCompleted(IActivateAudioInterfaceAsyncOperation op)
        {
            try { int hr; object o; op.GetActivateResult(out hr, out o); Hr = hr; Client = o; }
            catch (Exception) { Hr = -1; }
            Done.Set();
            return 0;
        }
    }

    /// <summary>Capture le son du PC (ce qui sort des haut-parleurs, « loopback ») ou du micro, via WASAPI,
    /// et l'écrit en PCM brut dans un flux (le tuyau lu par ffmpeg). Les silences du son du PC sont comblés
    /// (Windows n'envoie rien quand rien ne joue) pour que le son reste calé sur l'image.</summary>
    public class AudioTap : IDisposable
    {
        public readonly bool Loopback;
        public readonly int ProcessId;           // capture du son d'un seul programme (et de ses enfants), 0 sinon
        public readonly bool Include;            // ProcessId : ce programme seulement (vrai) ou tout sauf lui (faux)
        /// <summary>Micro « appuyer pour parler » : faux = on écrit du silence.</summary>
        public Func<bool> Gate;
        public int Rate { get; private set; }
        public int Channels { get; private set; }
        public int Bits { get; private set; }
        public bool Float { get; private set; }
        public string DeviceName { get; private set; }
        public float Peak;                       // niveau récent (0 à 1), pour un petit vumètre
        public long Frames;                      // échantillons écrits depuis Attach
        public string Error;

        int block;
        Thread thread;
        volatile bool stop;
        Stream sink;
        DateTime t0;
        readonly object gate = new object();

        /// <summary>Format pour ffmpeg (-f …).</summary>
        public string FfmpegFormat { get { return Float ? "f32le" : Bits == 16 ? "s16le" : Bits == 24 ? "s24le" : "s32le"; } }

        AudioTap(bool loopback, int pid = 0, bool include = true) { Loopback = loopback; ProcessId = pid; Include = include; }

        [DllImport("Mmdevapi.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern int ActivateAudioInterfaceAsync(string path, ref Guid iid, IntPtr activationParams, IActivateAudioInterfaceCompletionHandler handler, out IActivateAudioInterfaceAsyncOperation op);

        /// <summary>Le son d'un programme et de ses enfants (include) ou de tout le PC sauf lui (exclude). Windows 10 2004 / 11.</summary>
        public static AudioTap OpenProcess(int pid, bool include)
        {
            var t = new AudioTap(true, pid, include);
            var ready = new ManualResetEvent(false);
            t.thread = new Thread(() => t.Run(ready)) { IsBackground = true, Name = include ? "son d'un programme" : "son sauf un programme", Priority = ThreadPriority.AboveNormal };
            t.thread.SetApartmentState(ApartmentState.MTA);
            t.thread.Start();
            if (!ready.WaitOne(5000)) { t.Dispose(); throw new Exception("la capture du programme ne répond pas"); }
            if (t.Error != null) { var e = t.Error; t.Dispose(); throw new Exception(e); }
            return t;
        }

        IAudioClient ActivateProcess(out IntPtr fmt)
        {
            fmt = IntPtr.Zero;
            var prm = Marshal.AllocHGlobal(12);
            var pv = Marshal.AllocHGlobal(24);
            try
            {
                Marshal.WriteInt32(prm, 0, 1);                       // AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK
                Marshal.WriteInt32(prm, 4, ProcessId);
                Marshal.WriteInt32(prm, 8, Include ? 0 : 1);         // inclure / exclure l'arbre du programme
                for (int i = 0; i < 24; i++) Marshal.WriteByte(pv, i, 0);
                Marshal.WriteInt16(pv, 0, 65);                       // VT_BLOB
                Marshal.WriteInt32(pv, 8, 12);
                Marshal.WriteIntPtr(pv, IntPtr.Size == 8 ? 16 : 12, prm);
                var iid = typeof(IAudioClient).GUID;
                var h = new ActivateHandler();
                IActivateAudioInterfaceAsyncOperation op;
                int hr = ActivateAudioInterfaceAsync("VAD\\Process_Loopback", ref iid, pv, h, out op);
                if (hr != 0) throw new Exception("capture par programme indisponible sur ce Windows (0x" + hr.ToString("X8") + ")");
                if (!h.Done.WaitOne(5000)) throw new Exception("la capture par programme ne répond pas");
                if (h.Hr != 0 || h.Client == null) throw new Exception("capture par programme refusée (0x" + h.Hr.ToString("X8") + ")");
                // format imposé : flottant 32 bits, stéréo, 48 kHz
                fmt = Marshal.AllocCoTaskMem(18);
                Marshal.WriteInt16(fmt, 0, 3); Marshal.WriteInt16(fmt, 2, 2); Marshal.WriteInt32(fmt, 4, 48000);
                Marshal.WriteInt32(fmt, 8, 48000 * 8); Marshal.WriteInt16(fmt, 12, 8); Marshal.WriteInt16(fmt, 14, 32); Marshal.WriteInt16(fmt, 16, 0);
                return (IAudioClient)h.Client;
            }
            finally { Marshal.FreeHGlobal(prm); Marshal.FreeHGlobal(pv); }
        }

        /// <summary>Ouvre le périphérique par défaut (sortie pour le son du PC, entrée pour le micro). Lève une exception si impossible.</summary>
        public static AudioTap Open(bool loopback)
        {
            var t = new AudioTap(loopback);
            var ready = new ManualResetEvent(false);
            t.thread = new Thread(() => t.Run(ready)) { IsBackground = true, Name = loopback ? "son du PC" : "micro", Priority = ThreadPriority.AboveNormal };
            t.thread.SetApartmentState(ApartmentState.MTA);
            t.thread.Start();
            if (!ready.WaitOne(5000)) { t.Dispose(); throw new Exception("le périphérique audio ne répond pas"); }
            if (t.Error != null) { var e = t.Error; t.Dispose(); throw new Exception(e); }
            return t;
        }

        /// <summary>Nom du périphérique par défaut, sans l'ouvrir (null s'il n'y en a pas).</summary>
        public static string DefaultName(bool loopback)
        {
            try
            {
                var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                IMMDevice dev;
                if (en.GetDefaultAudioEndpoint(loopback ? 0 : 1, 0, out dev) != 0 || dev == null) return null;
                return FriendlyName(dev) ?? (loopback ? "Sortie audio" : "Micro");
            }
            catch { return null; }
        }

        /// <summary>Commence à écrire dans le flux (le temps zéro est maintenant).</summary>
        public void Attach(Stream s)
        {
            lock (gate) { sink = s; Frames = 0; t0 = DateTime.UtcNow; }
        }

        public void Detach() { lock (gate) sink = null; }

        public void Dispose()
        {
            stop = true;
            if (thread != null && thread != Thread.CurrentThread) thread.Join(1500);
            thread = null;
        }

        static string FriendlyName(IMMDevice dev)
        {
            try
            {
                IPropertyStore ps;
                if (dev.OpenPropertyStore(0, out ps) != 0) return null;
                var key = new PropertyKey { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };
                PropVariant v;
                if (ps.GetValue(ref key, out v) != 0) return null;
                return v.vt == 31 ? Marshal.PtrToStringUni(v.p) : null;
            }
            catch { return null; }
        }

        void Run(ManualResetEvent ready)
        {
            IAudioClient client = null;
            IAudioCaptureClient cap = null;
            IntPtr fmt = IntPtr.Zero;
            try
            {
                int hr;
                if (ProcessId != 0)
                {
                    client = ActivateProcess(out fmt);
                    DeviceName = Include ? "programme " + ProcessId : "tout sauf le programme " + ProcessId;
                }
                else
                {
                    var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                    IMMDevice dev;
                    hr = en.GetDefaultAudioEndpoint(Loopback ? 0 : 1, 0, out dev);
                    if (hr != 0 || dev == null) throw new Exception(Loopback ? "aucune sortie audio" : "aucun micro branché");
                    DeviceName = FriendlyName(dev) ?? (Loopback ? "Sortie audio" : "Micro");
                    var iid = typeof(IAudioClient).GUID;
                    object o;
                    hr = dev.Activate(ref iid, 23, IntPtr.Zero, out o);
                    if (hr != 0) throw new Exception("périphérique audio inaccessible (0x" + hr.ToString("X8") + ")");
                    client = (IAudioClient)o;
                    hr = client.GetMixFormat(out fmt);
                    if (hr != 0) throw new Exception("format audio illisible");
                }
                int tag = Marshal.ReadInt16(fmt, 0);
                Channels = Marshal.ReadInt16(fmt, 2);
                Rate = Marshal.ReadInt32(fmt, 4);
                block = Marshal.ReadInt16(fmt, 12);
                Bits = Marshal.ReadInt16(fmt, 14);
                Float = tag == 3 || (tag == unchecked((short)0xFFFE) && new Guid(ReadBytes(fmt, 24, 16)) == new Guid("00000003-0000-0010-8000-00aa00389b71"));
                int flags0 = Loopback ? 0x20000 : 0;
                if (ProcessId != 0) flags0 |= unchecked((int)0x80000000) | 0x08000000;   // conversion automatique vers notre format
                hr = client.Initialize(0, flags0, 10000000, 0, fmt, IntPtr.Zero);   // partagé, 1 s de tampon
                if (hr != 0) throw new Exception("le son ne peut pas être capturé (0x" + hr.ToString("X8") + ")");
                var ciid = typeof(IAudioCaptureClient).GUID;
                object c;
                hr = client.GetService(ref ciid, out c);
                if (hr != 0) throw new Exception("capture audio indisponible");
                cap = (IAudioCaptureClient)c;
                hr = client.Start();
                if (hr != 0) throw new Exception("la capture audio ne démarre pas");
            }
            catch (Exception ex)
            {
                Error = ex.Message;
                ready.Set();
                Release(client, cap, fmt);
                return;
            }
            ready.Set();

            var buf = new byte[Rate * block];          // une seconde
            var zeros = new byte[Rate * block / 10];   // 100 ms de silence
            try
            {
                while (!stop)
                {
                    int n;
                    while (!stop && cap.GetNextPacketSize(out n) == 0 && n > 0)
                    {
                        IntPtr data; int frames, flags; long dp, qp;
                        if (cap.GetBuffer(out data, out frames, out flags, out dp, out qp) != 0) break;
                        int bytes = frames * block;
                        if (bytes > buf.Length) buf = new byte[bytes];
                        bool silent = (flags & 2) != 0;
                        var open = Gate;
                        if (!silent && open != null && !open()) silent = true;
                        if (silent) Array.Clear(buf, 0, bytes); else Marshal.Copy(data, buf, 0, bytes);
                        cap.ReleaseBuffer(frames);
                        Meter(buf, bytes, silent);
                        lock (gate)
                        {
                            if (sink == null) continue;
                            // en avance (rare) : on saute un paquet de silence plutôt que de décaler le son
                            if (silent && (flags & 2) != 0 && Frames > Expected() + Rate / 5) continue;
                            Write(buf, bytes);
                        }
                    }
                    if (Loopback)
                        lock (gate)
                        {
                            if (sink != null)
                            {
                                long missing = Expected() - Frames;
                                if (missing > Rate / 20)        // plus de 50 ms sans rien : rien ne joue, on écrit du silence
                                    while (missing > 0)
                                    {
                                        int f = (int)Math.Min(missing, zeros.Length / block);
                                        Write(zeros, f * block);
                                        missing -= f;
                                    }
                            }
                        }
                    if (Peak > 0) Peak *= 0.9f;
                    Thread.Sleep(10);
                }
            }
            catch (Exception ex) { Error = ex.Message; }
            finally
            {
                try { client.Stop(); } catch { }
                Release(client, cap, fmt);
            }
        }

        long Expected() { return (long)((DateTime.UtcNow - t0).TotalSeconds * Rate); }

        void Write(byte[] b, int n)
        {
            try { sink.Write(b, 0, n); Frames += n / block; }
            catch (Exception ex) { Error = "le son n'arrive plus jusqu'à l'enregistrement (" + ex.Message + ")"; sink = null; }
        }

        void Meter(byte[] b, int n, bool silent)
        {
            if (silent || n == 0) return;
            float p = 0;
            if (Float) for (int i = 0; i + 3 < n; i += 4 * Math.Max(1, Channels)) { var v = Math.Abs(BitConverter.ToSingle(b, i)); if (v > p) p = v; }
            else if (Bits == 16) for (int i = 0; i + 1 < n; i += 2 * Math.Max(1, Channels)) { var v = Math.Abs(BitConverter.ToInt16(b, i) / 32768f); if (v > p) p = v; }
            if (p > Peak) Peak = Math.Min(1, p);
        }

        static byte[] ReadBytes(IntPtr p, int offset, int n) { var b = new byte[n]; Marshal.Copy(IntPtr.Add(p, offset), b, 0, n); return b; }

        static void Release(IAudioClient client, IAudioCaptureClient cap, IntPtr fmt)
        {
            if (fmt != IntPtr.Zero) Marshal.FreeCoTaskMem(fmt);
            if (cap != null) try { Marshal.ReleaseComObject(cap); } catch { }
            if (client != null) try { Marshal.ReleaseComObject(client); } catch { }
        }
    }
}
