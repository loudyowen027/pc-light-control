// Other RGB devices (RAM, graphics card, keyboard, mouse...) through a local OpenRGB server.
// PC Light Control never touches the memory bus itself: OpenRGB does that, PC Light Control only sends it colors over 127.0.0.1.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace PCLightControl
{
    public interface IRemote : IDisposable
    {
        List<Zone> Read();                  // every zone that accepts a color per light
        void TakeControl(int device);       // switch the device to its per-light mode
        void Show(Zone z, Color[] colors);
        bool ListChanged();
    }

    public class OpenRgbLink : IRemote
    {
        public const int DefaultPort = 6742;
        const uint Count = 0, Data = 1, Version = 40, ClientName = 50, Updated = 100, ZoneLeds = 1051, CustomMode = 1100, OurVersion = 3;
        const int MaxPacket = 8 * 1024 * 1024;
        static readonly string[] Types = { "Motherboard", "RAM", "GPU", "CPU fan", "LED strip", "Keyboard", "Mouse", "Mouse", "Headset", "Headset", "Other lights", "Other lights", "Other lights", "Other lights", "Storage", "Case", "Other lights", "Other lights", "Keyboard" };
        readonly TcpClient tcp = new TcpClient(); readonly NetworkStream net; uint version; bool changed;

        public static bool Available(int port = DefaultPort)
        {
            foreach (var e in IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners()) if (e.Port == port) return true;
            return false;
        }

        public OpenRgbLink(int port = DefaultPort)
        {
            try
            {
                tcp.NoDelay = true; tcp.ReceiveTimeout = tcp.SendTimeout = 3000; tcp.Connect(IPAddress.Loopback, port); net = tcp.GetStream();
                version = Math.Min(OurVersion, BitConverter.ToUInt32(Ask(0, Version, BitConverter.GetBytes(OurVersion)), 0));
                Send(0, ClientName, Encoding.ASCII.GetBytes("PC Light Control\0"));
            }
            catch (Exception) { tcp.Close(); throw; }
        }

        void Send(int device, uint id, byte[] body)
        {
            var b = new byte[16 + body.Length]; Encoding.ASCII.GetBytes("ORGB").CopyTo(b, 0);
            BitConverter.GetBytes(device).CopyTo(b, 4); BitConverter.GetBytes(id).CopyTo(b, 8); BitConverter.GetBytes(body.Length).CopyTo(b, 12); body.CopyTo(b, 16);
            net.Write(b, 0, b.Length);
        }

        byte[] Exactly(int n)
        {
            var b = new byte[n]; int at = 0;
            while (at < n) { int got = net.Read(b, at, n - at); if (got <= 0) throw new IOException("OpenRGB closed the connection."); at += got; }
            return b;
        }

        byte[] Receive(out uint id)
        {
            var h = Exactly(16); if (Encoding.ASCII.GetString(h, 0, 4) != "ORGB") throw new IOException("Unexpected reply from OpenRGB.");
            id = BitConverter.ToUInt32(h, 8); uint size = BitConverter.ToUInt32(h, 12); if (size > MaxPacket) throw new IOException("Reply from OpenRGB is too large.");
            if (id == Updated) changed = true;
            return Exactly((int)size);
        }

        // The server may send notifications between a question and its answer, so skip anything else.
        byte[] Ask(int device, uint id, byte[] body)
        {
            Send(device, id, body);
            for (int i = 0; i < 1000; i++) { uint got; var r = Receive(out got); if (got == id) return r; }
            throw new IOException("OpenRGB did not answer.");
        }

        // Also notices a server that went away, which matters when a still color means nothing else is being sent.
        public bool ListChanged()
        {
            if (tcp.Client.Poll(0, SelectMode.SelectRead) && tcp.Client.Available == 0) throw new IOException("OpenRGB closed the connection.");
            while (!changed && net.DataAvailable) { uint id; Receive(out id); }
            return changed;
        }

        public List<Zone> Read()
        {
            var res = new List<Zone>(); var seen = new Dictionary<string, int>(); uint n = BitConverter.ToUInt32(Ask(0, Count, new byte[0]), 0);
            for (int d = 0; d < n && d < 256; d++)
                try { Parse(Ask(d, Data, BitConverter.GetBytes(version)), d, version, seen, res); }
                catch (EndOfStreamException) { } // one unreadable device must not hide the others
            return res;
        }

        static string Str(BinaryReader r) { int n = r.ReadUInt16(); var b = r.ReadBytes(n); if (b.Length < n) throw new EndOfStreamException(); return Encoding.UTF8.GetString(b).TrimEnd('\0'); }
        static void Skip(BinaryReader r, int n) { if (r.ReadBytes(n).Length < n) throw new EndOfStreamException(); }

        public static void Parse(byte[] body, int device, uint version, Dictionary<string, int> seen, List<Zone> res)
        {
            var r = new BinaryReader(new MemoryStream(body)); r.ReadUInt32(); int type = r.ReadInt32(); string name = Str(r);
            if (version >= 1) Str(r);
            for (int i = 0; i < 4; i++) Str(r); // description, version, serial, location
            int modes = r.ReadUInt16(); r.ReadInt32(); bool live = false, still = false;
            for (int i = 0; i < modes; i++)
            {
                string m = Str(r); Skip(r, version >= 3 ? 44 : 32); uint colorMode = r.ReadUInt32(); Skip(r, r.ReadUInt16() * 4);
                if (colorMode == 1) { live |= m == "Direct" || m == "Custom"; still |= m == "Static"; }
            }
            int nth; seen.TryGetValue(name, out nth); seen[name] = nth + 1;
            int zones = r.ReadUInt16();
            for (int i = 0; i < zones; i++)
            {
                string zn = Str(r); Skip(r, 12); uint leds = r.ReadUInt32(); Skip(r, r.ReadUInt16());
                if (leds == 0 || leds > 4096 || !(live || still)) continue;
                string part = type >= 0 && type < Types.Length ? Types[type] : "Other lights";
                res.Add(new Zone
                {
                    Key = "rgb/" + Uri.EscapeDataString(name) + "/" + nth + "/" + i, Label = name + (nth > 0 ? " #" + (nth + 1) : "") + (zones > 1 ? " - " + zn : ""),
                    Device = device, DeviceZone = i, DeviceType = type, Leds = (int)leds, MinGap = type == 1 ? 100 : 0, Slow = !live, Set = new ZoneSetting { Part = part }
                });
            }
        }

        public void TakeControl(int device) { Send(device, CustomMode, new byte[0]); }

        public void Show(Zone z, Color[] c)
        {
            var b = new byte[10 + c.Length * 4]; BitConverter.GetBytes(b.Length).CopyTo(b, 0); BitConverter.GetBytes(z.DeviceZone).CopyTo(b, 4); BitConverter.GetBytes((ushort)c.Length).CopyTo(b, 8);
            for (int i = 0; i < c.Length; i++) { b[10 + i * 4] = c[i].R; b[11 + i * 4] = c[i].G; b[12 + i * 4] = c[i].B; }
            Send(z.Device, ZoneLeds, b);
        }

        public void Dispose() { tcp.Close(); }
    }

    public static class Remote
    {
        // The ASRock board is already driven directly. Two programs writing to it would make it flicker.
        public static List<Zone> Usable(List<Zone> found, bool haveBoard)
        {
            return found.FindAll(z => !(haveBoard && z.DeviceType == 0 && z.Label.IndexOf("ASRock", StringComparison.OrdinalIgnoreCase) >= 0));
        }

        public static Color[] Colors(Animator a, Zone z, double sec)
        {
            var c = new Color[z.Leds];
            for (int i = 0; i < c.Length; i++) { var p = a.Pixel(z.Set, i, sec); c[i] = z.Set.Flip ? Color.FromArgb(p.G, p.R, p.B) : p; }
            return c;
        }

        // Match zones to the server's current numbering, which can change when a device is plugged in.
        public static List<Zone> Match(List<Zone> wanted, List<Zone> now)
        {
            var res = new List<Zone>();
            foreach (var w in wanted) { var n = now.Find(x => x.Key == w.Key); if (n != null) { n.Set = w.Set; res.Add(n); } }
            return res;
        }

        public static void Once(Func<IRemote> open, List<Zone> zones, Func<Zone, Color> pick)
        {
            using (var l = open())
            {
                var taken = new HashSet<int>();
                foreach (var z in Match(zones, l.Read()))
                {
                    if (taken.Add(z.Device)) l.TakeControl(z.Device);
                    var c = new Color[z.Leds]; for (int i = 0; i < c.Length; i++) c[i] = pick(z); l.Show(z, c);
                }
            }
        }
    }
}
