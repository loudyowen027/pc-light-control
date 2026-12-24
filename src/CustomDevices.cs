// Devices the user adds by hand: either a command to run, or a raw packet for a USB (HID) device.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace PCLightControl
{
    public class CustomDevice
    {
        public string Id = Guid.NewGuid().ToString("N"), Name = "", Part = "Other lights", Program = "", Arguments = "", Usb = "", Packets = "";
        public bool IsUsb, Feature; public int Lights = 1;

        public Zone ToZone() { return new Zone { Key = "custom/" + Id, Label = Name, Leds = Lights, MinGap = IsUsb ? 50 : 500, Set = new ZoneSetting { Part = Part } }; }

        // Returns what is wrong with the entry, or null.
        public string Problem()
        {
            if (Name.Trim() == "") return "Give the device a name.";
            if (Lights < 1 || Lights > 1024) return "Lights must be between 1 and 1024.";
            if (!IsUsb) return Program.Trim() == "" ? "Choose the program to run." : null;
            if (Usb == "") return "Choose a USB device.";
            try { return Build(Packets, new[] { Color.Red }, 0).Count == 0 ? "Enter at least one packet." : null; } catch (FormatException ex) { return ex.Message; }
        }

        public static string FillText(string t, Color c)
        {
            var n = CultureInfo.InvariantCulture;
            return t.Replace("{r}", c.R.ToString(n)).Replace("{g}", c.G.ToString(n)).Replace("{b}", c.B.ToString(n)).Replace("{hex}", c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"));
        }

        // One packet per line, in hex. RR GG BB = color of the first light, LEDS = R,G,B of every light. The first byte is the report ID.
        public static List<byte[]> Build(string text, Color[] c, int size)
        {
            var res = new List<byte[]>();
            foreach (string line in text.Split('\n'))
            {
                var b = new List<byte>();
                foreach (string w in line.Split(new[] { ' ', '\t', '\r', ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    byte v; string u = w.ToUpperInvariant();
                    if (u == "RR") b.Add(c[0].R); else if (u == "GG") b.Add(c[0].G); else if (u == "BB" ) b.Add(c[0].B);
                    else if (u == "LEDS") foreach (var x in c) { b.Add(x.R); b.Add(x.G); b.Add(x.B); }
                    else if (byte.TryParse(u.StartsWith("0X") ? u.Substring(2) : u, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) b.Add(v);
                    else throw new FormatException("\"" + w + "\" is not a hex byte, RR, GG, BB or LEDS.");
                }
                if (b.Count == 0) continue;
                if (size > 0) { if (b.Count > size) throw new FormatException("A packet has " + b.Count + " bytes but the device accepts " + size + "."); while (b.Count < size) b.Add(0); }
                res.Add(b.ToArray());
            }
            return res;
        }
    }

    public static class CustomStore
    {
        static string FilePath { get { return Path.Combine(Store.Dir, "custom-devices.txt"); } }
        static string Esc(string s) { return Uri.EscapeDataString(s); }

        public static void Save(List<CustomDevice> all)
        {
            Directory.CreateDirectory(Store.Dir); var lines = new List<string>();
            foreach (var d in all) lines.Add(string.Join("|", new[] { d.Id, Esc(d.Name), Esc(d.Part), d.IsUsb ? "usb" : "command", d.Lights.ToString(CultureInfo.InvariantCulture), Esc(d.Program), Esc(d.Arguments), Esc(d.Usb), d.Feature ? "feature" : "output", Esc(d.Packets) }));
            File.WriteAllLines(FilePath, lines.ToArray());
        }

        public static List<CustomDevice> Load()
        {
            var res = new List<CustomDevice>(); if (!File.Exists(FilePath)) return res;
            foreach (string line in File.ReadAllLines(FilePath))
                try
                {
                    var f = line.Split('|'); Func<int, string> t = i => Uri.UnescapeDataString(f[i]);
                    var d = new CustomDevice { Id = f[0], Name = t(1), Part = t(2), IsUsb = f[3] == "usb", Lights = int.Parse(f[4], CultureInfo.InvariantCulture), Program = t(5), Arguments = t(6), Usb = t(7), Feature = f[8] == "feature", Packets = t(9) };
                    if (d.Problem() == null) res.Add(d);
                }
                catch (Exception) { } // skip a damaged line
            return res;
        }
    }

    public class CustomLink : IRemote
    {
        readonly CustomDevice dev; readonly UsbPort port; Process running; DateTime began;
        public CustomLink(CustomDevice d) { dev = d; if (d.IsUsb) port = new UsbPort(d.Usb, d.Feature); }
        public List<Zone> Read() { return new List<Zone> { dev.ToZone() }; }
        public void TakeControl(int device) { }
        public bool ListChanged() { return false; }

        public void Show(Zone z, Color[] c)
        {
            if (dev.IsUsb) { foreach (var p in CustomDevice.Build(dev.Packets, c, port.Size)) port.Write(p); return; }
            Finish(10000);
            running = Process.Start(new ProcessStartInfo(Environment.ExpandEnvironmentVariables(dev.Program.Trim().Trim('"')), CustomDevice.FillText(dev.Arguments, c[0])) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Store.Dir });
            began = DateTime.UtcNow;
        }

        // Never pile up commands: wait for the last one, and end it if it hangs.
        void Finish(int limit)
        {
            if (running == null) return;
            try { int left = Math.Max(0, limit - (int)(DateTime.UtcNow - began).TotalMilliseconds); if (!running.WaitForExit(left)) { running.Kill(); throw new IOException("The command took longer than 10 seconds."); } }
            catch (InvalidOperationException) { }
            finally { running.Dispose(); running = null; }
        }

        public void Dispose() { if (port != null) port.Dispose(); if (running != null) { running.Dispose(); running = null; } }
    }

    public class UsbInfo { public string Id, Path, Name; public int Output, Feature; public override string ToString() { return Name; } }

    // Minimal access to USB HID devices.
    public class UsbPort : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct Ifd { public int cb; public Guid g; public int f; public IntPtr r; }
        [StructLayout(LayoutKind.Sequential)] struct Attr { public int Size; public ushort Vid, Pid, Ver; }
        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] static extern bool HidD_GetAttributes(SafeFileHandle h, ref Attr a);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, [Out] ushort[] caps);
        [DllImport("hid.dll")] static extern bool HidD_GetProductString(SafeFileHandle h, byte[] b, int n);
        [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] b, int n);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr w, int f);
        [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid g, int i, ref Ifd o);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref Ifd d, IntPtr b, int n, out int need, IntPtr x);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string n, uint a, uint sh, IntPtr s, uint c, uint f, IntPtr t);

        public static List<string> Paths()
        {
            var res = new List<string>(); Guid g; HidD_GetHidGuid(out g); IntPtr s = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);
            for (int i = 0; ; i++)
            {
                var d = new Ifd(); d.cb = Marshal.SizeOf(typeof(Ifd)); if (!SetupDiEnumDeviceInterfaces(s, IntPtr.Zero, ref g, i, ref d)) break;
                int need, n2; SetupDiGetDeviceInterfaceDetail(s, ref d, IntPtr.Zero, 0, out need, IntPtr.Zero); if (need < 8 || need > 8192) continue;
                IntPtr b = Marshal.AllocHGlobal(need); Marshal.WriteInt32(b, IntPtr.Size == 8 ? 8 : 6);
                if (SetupDiGetDeviceInterfaceDetail(s, ref d, b, need, out n2, IntPtr.Zero)) res.Add(Marshal.PtrToStringUni(new IntPtr(b.ToInt64() + 4)));
                Marshal.FreeHGlobal(b);
            }
            SetupDiDestroyDeviceInfoList(s); return res;
        }

        // Only asks for descriptions (no read or write access). Devices that cannot receive anything are left out.
        public static List<UsbInfo> List()
        {
            var res = new List<UsbInfo>();
            foreach (string path in Paths())
                using (var h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                {
                    if (h.IsInvalid) continue; var a = new Attr(); a.Size = Marshal.SizeOf(typeof(Attr)); IntPtr pre; if (!HidD_GetAttributes(h, ref a) || !HidD_GetPreparsedData(h, out pre)) continue;
                    var caps = new ushort[32]; HidP_GetCaps(pre, caps); HidD_FreePreparsedData(pre); if (caps[3] == 0 && caps[4] == 0) continue; // usage, page, input, output, feature
                    if (a.Vid == 0x26CE && a.Pid == 0x01A2) continue; // the ASRock controller is already supported
                    var b = new byte[254]; string name = HidD_GetProductString(h, b, b.Length) ? Encoding.Unicode.GetString(b).Split('\0')[0].Trim() : "";
                    string id = string.Format("{0:X4}:{1:X4}:{2:X4}:{3:X4}", a.Vid, a.Pid, caps[1], caps[0]); if (res.Exists(x => x.Id == id)) continue;
                    res.Add(new UsbInfo { Id = id, Path = path, Output = caps[3], Feature = caps[4], Name = (name == "" ? "Unnamed device" : name) + "  [" + id + "]" });
                }
            return res;
        }

        readonly SafeFileHandle handle; readonly FileStream fs; readonly bool feature; public readonly int Size;
        public UsbPort(string id, bool useFeature)
        {
            var d = List().Find(x => x.Id == id); if (d == null) throw new IOException("The USB device is not plugged in.");
            feature = useFeature; Size = feature ? d.Feature : d.Output; if (Size == 0) throw new IOException("This device does not accept " + (feature ? "feature" : "output") + " reports. Try the other type.");
            handle = CreateFile(d.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero); if (handle.IsInvalid) throw new IOException("Windows does not allow access to this USB device (code " + Marshal.GetLastWin32Error() + ").");
            if (!feature) fs = new FileStream(handle, FileAccess.ReadWrite, 1, true);
        }

        public void Write(byte[] b)
        {
            if (feature) { if (!HidD_SetFeature(handle, b, b.Length)) throw new IOException("The device rejected the packet (code " + Marshal.GetLastWin32Error() + ")."); return; }
            var r = fs.BeginWrite(b, 0, b.Length, null, null); if (!r.AsyncWaitHandle.WaitOne(2000)) throw new IOException("The device did not accept the packet."); fs.EndWrite(r);
        }

        public void Dispose() { try { if (fs != null) fs.Dispose(); handle.Dispose(); } catch (Exception) { } }
    }
}
