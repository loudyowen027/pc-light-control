// PC Light Control: lightweight light control for ASRock Polychrome USB boards (26CE:01A2), OpenRGB devices, and devices added by hand.
// Chip effects are sent once and keep running without the app. Animations (Animation.cs) need the app to stay open.
// Only read commands (0x11, 0x14) and zone settings (0x10) are used. The chip configuration is never written.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

// Load Windows DLLs only from System32, never from the app or working folder.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
[assembly: System.Reflection.AssemblyTitle("PC Light Control")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace PCLightControl
{
    public class Mode
    {
        public string Name; public byte Id; public bool Color, Speed;
        public bool Soft { get { return Id >= 0x80; } }
        public Mode(string n, byte id, bool c, bool s) { Name = n; Id = id; Color = c; Speed = s; }
        public override string ToString() { return Name; }
        public static readonly Mode[] All = {
            new Mode("Solid color", 0x01, true, false),
            new Mode("Breathing", 0x02, true, true),
            new Mode("Blink", 0x03, true, true),
            new Mode("Color cycle", 0x04, false, true),
            new Mode("Rainbow", 0x0E, false, true),
            new Mode("Wave", 0x07, false, true),
            new Mode("Water", 0x0D, false, true),
            new Mode("Random", 0x05, false, true),
            new Mode("Spring", 0x08, false, true),
            new Mode("Stack", 0x09, false, true),
            new Mode("Fill", 0x0A, false, true),
            new Mode("Back and forth", 0x0B, false, true),
            new Mode("Neon", 0x0C, false, false),
            new Mode("Match screen: one color", 0x80, false, false),
            new Mode("Match screen: left to right", 0x81, false, false),
            new Mode("Flowing rainbow", 0x82, false, true),
            new Mode("Aurora", 0x83, false, true),
            new Mode("Sunset", 0x84, false, true),
            new Mode("Ocean", 0x85, false, true),
            new Mode("Fire", 0x86, false, true),
            new Mode("Comet", 0x87, true, true),
            new Mode("Stars", 0x88, true, true),
            new Mode("Pulse wave", 0x89, true, true),
            new Mode("Heartbeat", 0x8A, true, true),
            new Mode("Off", 0x00, false, false)
        };
        public static Mode Find(byte id) { foreach (var m in All) if (m.Id == id) return m; return All[0]; }
    }

    public class ZoneSetting
    {
        public byte Mode = 1, Last = 1; public Color Color = Color.White; public int Speed = 50, Bright = 100; public bool Flip; public string Part;
        // Turning off remembers the effect, so turning on brings back the same one.
        public void Switch(bool on) { if (on) { if (Mode == 0) Mode = Last; } else if (Mode != 0) { Last = Mode; Mode = 0; } }
        public ZoneSetting Copy() { return (ZoneSetting)MemberwiseClone(); }
    }

    public class Zone
    {
        public byte Index; public int Leds; public bool Swap; public ZoneSetting Set = new ZoneSetting();
        // Filled in only for OpenRGB devices and devices added by hand.
        public string Key, Label; public int MinGap, Device, DeviceZone, DeviceType; public bool Slow;
        static readonly string[] Names = { "RGB 12V 1", "RGB 12V 2", "ARGB 1", "ARGB 2", "Chipset", "IO cover", "Motherboard", "ARGB 3" };
        public bool IsRemote { get { return Key != null; } }
        public bool IsCustom { get { return IsRemote && Key.StartsWith("custom/"); } }
        public bool IsOpenRgb { get { return IsRemote && !IsCustom; } }
        // Headers report the most lights they can drive, not how many are plugged in.
        public string Size { get { return (IsHeader && Leds > 1 ? "up to " : "") + Leds + (Leds == 1 ? " light" : " lights"); } }
        public string Id { get { return Key ?? Index.ToString(CultureInfo.InvariantCulture); } }
        public string Name { get { return IsRemote ? Label : IsHeader ? Names[Index] + " header" : Names[Index]; } }
        public bool IsHeader { get { return !IsRemote && (Index <= 3 || Index == 7); } }
        public string Part { get { return Parts.Known(Set.Part) ? Set.Part : IsHeader ? Parts.Unassigned : IsRemote ? "Other lights" : "Motherboard"; } }
        public Zone Copy() { var z = (Zone)MemberwiseClone(); z.Set = Set.Copy(); return z; }
        public override string ToString() { return Name; }
    }

    // The parts of the PC shown on the home screen, in this order.
    public static class Parts
    {
        public const string None = "Not connected", Unassigned = "Unassigned";
        public static readonly string[] All = { "Case fans", "CPU fan", "RAM", "Motherboard", "GPU", "LED strip", "Case", "Keyboard", "Mouse", "Headset", "Storage", "Other lights", Unassigned, None };
        public static bool Known(string p) { return Array.IndexOf(All, p) >= 0; }
    }

    public interface ILink : IDisposable { byte[] Ask(byte cmd, byte index, byte[] packet); void Send(byte[] packet); }

    public static class Protocol
    {
        public static byte[] Query(byte cmd, byte index) { var b = new byte[65]; b[1] = cmd; b[3] = index; return b; }

        public static byte SpeedByte(int percent) { return (byte)(255 - Math.Max(0, Math.Min(100, percent)) * 255 / 100); }

        public static byte[] SetZone(Zone z, ZoneSetting s)
        {
            var b = Query(0x10, z.Index);
            int p = Math.Max(0, Math.Min(100, s.Bright));
            byte r = (byte)(s.Color.R * p / 100), g = (byte)(s.Color.G * p / 100), bl = (byte)(s.Color.B * p / 100);
            bool rFirst = z.Swap ^ s.Flip;
            b[4] = s.Mode; b[5] = rFirst ? r : g; b[6] = rFirst ? g : r; b[7] = bl;
            b[8] = SpeedByte(s.Speed); b[9] = 0xFF;
            return b;
        }

        // Reply: [4] = the index asked for, [5..] = data.
        public static List<Zone> ReadZones(ILink l)
        {
            var have = l.Ask(0x14, 1, Query(0x14, 1)); var leds = l.Ask(0x14, 2, Query(0x14, 2)); var swap = l.Ask(0x14, 3, Query(0x14, 3));
            if (have == null || leds == null || swap == null) throw new IOException("The light controller did not answer.");
            var res = new List<Zone>();
            for (byte i = 0; i < 8; i++)
            {
                int n = leds[5 + i];
                if (n == 0x1E || n == 0 || ((have[5] >> i) & 1) == 0) continue;
                res.Add(new Zone { Index = i, Leds = n, Swap = ((swap[5] >> i) & 1) == 1 });
            }
            return res;
        }
    }

    public class HidLink : ILink
    {
        [StructLayout(LayoutKind.Sequential)] struct Ifd { public int cb; public Guid g; public int f; public IntPtr r; }
        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr w, int f);
        [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid g, int i, ref Ifd o);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref Ifd d, IntPtr b, int n, out int need, IntPtr x);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string n, uint a, uint sh, IntPtr s, uint c, uint f, IntPtr t);

        FileStream fs; Thread reader; volatile bool stop;
        readonly object gate = new object(); readonly Queue<byte[]> got = new Queue<byte[]>();

        static string FindPath()
        {
            Guid g; HidD_GetHidGuid(out g); string res = null;
            IntPtr s = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);
            for (int i = 0; res == null; i++)
            {
                var d = new Ifd(); d.cb = Marshal.SizeOf(typeof(Ifd));
                if (!SetupDiEnumDeviceInterfaces(s, IntPtr.Zero, ref g, i, ref d)) break;
                int need, n2; SetupDiGetDeviceInterfaceDetail(s, ref d, IntPtr.Zero, 0, out need, IntPtr.Zero);
                if (need < 8 || need > 8192) continue;
                IntPtr b = Marshal.AllocHGlobal(need); Marshal.WriteInt32(b, IntPtr.Size == 8 ? 8 : 6);
                if (SetupDiGetDeviceInterfaceDetail(s, ref d, b, need, out n2, IntPtr.Zero))
                {
                    string p = Marshal.PtrToStringUni(new IntPtr(b.ToInt64() + 4));
                    if (p.ToLowerInvariant().Contains("vid_26ce&pid_01a2")) res = p;
                }
                Marshal.FreeHGlobal(b);
            }
            SetupDiDestroyDeviceInfoList(s); return res;
        }

        public HidLink()
        {
            string p = FindPath(); if (p == null) throw new IOException("No ASRock light controller found.");
            var h = CreateFile(p, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            if (h.IsInvalid) throw new IOException("The light controller could not be opened (code " + Marshal.GetLastWin32Error() + ").");
            fs = new FileStream(h, FileAccess.ReadWrite, 1, true);
        }

        void ReadLoop()
        {
            try
            {
                while (!stop)
                {
                    var b = new byte[65]; fs.EndRead(fs.BeginRead(b, 0, 65, null, null));
                    lock (gate) { if (got.Count > 500) got.Dequeue(); got.Enqueue(b); Monitor.PulseAll(gate); }
                }
            }
            catch (Exception) { }
        }

        static bool Empty(byte[] r) { for (int i = 5; i < r.Length; i++) if (r[i] != 0) return false; return true; }

        public void Send(byte[] packet) { fs.EndWrite(fs.BeginWrite(packet, 0, 65, null, null)); }

        // Other lighting apps can trigger replies too, so an empty reply is used only if nothing better arrives.
        public byte[] Ask(byte cmd, byte index, byte[] packet)
        {
            if (reader == null) { reader = new Thread(ReadLoop); reader.IsBackground = true; reader.Start(); }
            lock (gate) got.Clear();
            Send(packet);
            byte[] fallback = null; var sw = Stopwatch.StartNew(); int limit = cmd == 0x10 ? 60 : 400;
            lock (gate)
            {
                while (sw.ElapsedMilliseconds < limit)
                {
                    while (got.Count > 0)
                    {
                        var r = got.Dequeue(); if (r[4] != index) continue;
                        if (cmd == 0x10 || !Empty(r)) return r;
                        fallback = r;
                    }
                    Monitor.Wait(gate, 20);
                }
            }
            return fallback;
        }

        public void Dispose() { stop = true; try { fs.Dispose(); } catch (Exception) { } }
    }

    public static class Store
    {
        public static string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PC Light Control");
        public static string Monitor = "primary"; // "primary", "all", or a device name such as \\.\DISPLAY2
        static string FilePath { get { return Path.Combine(Dir, "settings.txt"); } }

        // Settings of devices that are not here right now, so a missing device does not lose its setup.
        static readonly Dictionary<string, string> absent = new Dictionary<string, string>();
        public static bool ExpectsDevices { get { foreach (string k in absent.Keys) if (k.StartsWith("rgb/")) return true; return false; } }

        static string Line(ZoneSetting s, string part)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0},{1:X2}{2:X2}{3:X2},{4},{5},{6},{7},{8}", s.Mode, s.Color.R, s.Color.G, s.Color.B, s.Speed, s.Bright, s.Flip ? 1 : 0, part, s.Mode != 0 ? s.Mode : s.Last);
        }

        public static void Remember(Zone z) { absent[z.Id] = Line(z.Set, z.Part); }

        public static void Save(IEnumerable<Zone> zones)
        {
            Directory.CreateDirectory(Dir); var lines = new List<string>();
            foreach (var z in zones) { lines.Add(z.Id + "=" + Line(z.Set, z.Part)); absent.Remove(z.Id); }
            foreach (var a in absent) lines.Add(a.Key + "=" + a.Value);
            lines.Add("screen=" + Monitor);
            File.WriteAllLines(FilePath, lines.ToArray());
        }

        static int Clamp(string v) { return Math.Max(0, Math.Min(100, int.Parse(v, CultureInfo.InvariantCulture))); }

        public static bool Load(IEnumerable<Zone> zones)
        {
            absent.Clear(); if (!File.Exists(FilePath)) return false;
            if (new FileInfo(FilePath).Length > 65536) return false; // a normal file is a few KB
            foreach (string line in File.ReadAllLines(FilePath))
            {
                int eq = line.IndexOf('='); if (eq < 1) continue; string key = line.Substring(0, eq), val = line.Substring(eq + 1);
                if (key == "screen") Monitor = val;
                else if (Read(val) != null) absent[key] = val;
            }
            foreach (var z in zones) Restore(z);
            return true;
        }

        // Give a device its saved settings back. False if it has never been set up.
        public static bool Restore(Zone z)
        {
            string val; if (!absent.TryGetValue(z.Id, out val)) return false;
            z.Set = Read(val); absent.Remove(z.Id); return true;
        }

        static ZoneSetting Read(string val)
        {
            try
            {
                var f = val.Split(','); int rgb = int.Parse(f[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                byte last = PCLightControl.Mode.Find(byte.Parse(f[6])).Id; if (last == 0) last = 1;
                return new ZoneSetting { Last = last, Mode = PCLightControl.Mode.Find(byte.Parse(f[0])).Id, Color = Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255), Speed = Clamp(f[2]), Bright = Clamp(f[3]), Flip = f[4] == "1", Part = f[5] };
            }
            catch (Exception) { return null; } // damaged line: keep the defaults
        }
    }

    public static class Monitors
    {
        // A monitor that was unplugged falls back to the main one.
        public static Rectangle Area(string name)
        {
            if (name == "all") return SystemInformation.VirtualScreen;
            foreach (var s in Screen.AllScreens) if (s.DeviceName == name) return s.Bounds;
            return Screen.PrimaryScreen.Bounds;
        }
    }

    public static class Rival
    {
        public static string Running()
        {
            foreach (string n in new[] { "SignalRgb", "AsrPolychromeRGB" })
                if (Process.GetProcessesByName(n).Length > 0) return n == "AsrPolychromeRGB" ? "ASRock Polychrome" : n;
            return null;
        }
    }

    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            bool boot = args.Length > 0 && args[0] == "--startup", first;
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\PCLightControl.Open", out first))
            {
                if (!first) { if (!boot) show.Set(); return; }
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                var f = new MainForm { StartHidden = boot };
                if (boot)
                {
                    f.Start();
                    if (!Store.ExpectsDevices && !f.Zones.Exists(z => z.IsRemote || Mode.Find(z.Set.Mode).Soft)) // chip effects only: send once and exit
                    {
                        if (f.Zones.Count > 0 && Rival.Running() == null && File.Exists(Path.Combine(Store.Dir, "settings.txt"))) try { MainForm.Send(f.Open, f.Zones); } catch (IOException) { }
                        f.Tray.Dispose(); return;
                    }
                }
                var wait = ThreadPool.RegisterWaitForSingleObject(show, (o, late) => { try { f.BeginInvoke((Action)f.ShowMe); } catch (InvalidOperationException) { } }, null, -1, false);
                f.FormClosed += (s, e) => Application.ExitThread();
                if (boot) { IntPtr h = f.Handle; Application.Run(); } else Application.Run(f);
                wait.Unregister(null);
            }
        }
    }
}
