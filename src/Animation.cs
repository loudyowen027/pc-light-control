// Animations computed on the PC and sent light by light. Runs only when something needs it.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;

namespace PCLightControl
{
    // Takes a tiny sample (96x54) of the chosen screen. The picture is never stored.
    public class ScreenSampler : IDisposable
    {
        const int W = 96, H = 54;
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int m);
        [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int sw, int sh, int op);
        readonly Bitmap bmp = new Bitmap(W, H, System.Drawing.Imaging.PixelFormat.Format32bppRgb); readonly byte[] px = new byte[W * H * 4];

        public bool Grab(Rectangle from)
        {
            IntPtr src = GetDC(IntPtr.Zero); if (src == IntPtr.Zero) return false;
            bool ok;
            using (var g = Graphics.FromImage(bmp))
            {
                IntPtr dst = g.GetHdc(); SetStretchBltMode(dst, 3);
                ok = StretchBlt(dst, 0, 0, W, H, src, from.X, from.Y, from.Width, from.Height, 0x00CC0020);
                g.ReleaseHdc(dst);
            }
            ReleaseDC(IntPtr.Zero, src); if (!ok) return false;
            var d = bmp.LockBits(new Rectangle(0, 0, W, H), System.Drawing.Imaging.ImageLockMode.ReadOnly, bmp.PixelFormat);
            Marshal.Copy(d.Scan0, px, 0, px.Length); bmp.UnlockBits(d); return true;
        }

        public double[] Column(int part, int parts) { return Dominant(px, W, H, part * W / parts, (part + 1) * W / parts); }

        // The hue comes from the colorful pixels, but the brightness comes from the whole area.
        // So a black screen with a little colorful text still counts as dark.
        public static double[] Dominant(byte[] px, int w, int h, int x0, int x1)
        {
            const int black = 28; double r = 0, g = 0, b = 0, sum = 0, light = 0; int count = 0;
            for (int y = 0; y < h; y++)
                for (int x = x0; x < x1; x++)
                {
                    int i = (y * w + x) * 4; int bb = px[i], gg = px[i + 1], rr = px[i + 2]; count++;
                    int max = Math.Max(rr, Math.Max(gg, bb)); if (max <= black) continue;
                    light += (max - black) / (255.0 - black);
                    double k = (max - black) * (0.15 + (max - Math.Min(rr, Math.Min(gg, bb))) / (double)max);
                    r += rr * k; g += gg * k; b += bb * k; sum += k;
                }
            double level = count == 0 ? 0 : (light / count - 0.07) / 0.93; if (level <= 0 || sum <= 0) return new double[3];
            level = Math.Pow(level, 1.1) * 255; double top = Math.Max(r, Math.Max(g, b));
            return new[] { Math.Pow(r / top, 1.8) * level, Math.Pow(g / top, 1.8) * level, Math.Pow(b / top, 1.8) * level };
        }

        public void Dispose() { bmp.Dispose(); }
    }

    public class Animator
    {
        public const int Parts = 8, FrameMs = 50;
        readonly double[][] screen = new double[Parts + 1][];
        public Animator() { for (int i = 0; i <= Parts; i++) screen[i] = new double[3]; }

        static readonly Color[] Aurora = { Color.FromArgb(0, 255, 90), Color.FromArgb(0, 200, 200), Color.FromArgb(110, 0, 255), Color.FromArgb(0, 90, 160) };
        static readonly Color[] Sunset = { Color.FromArgb(255, 40, 0), Color.FromArgb(255, 110, 0), Color.FromArgb(255, 0, 90), Color.FromArgb(120, 0, 160) };
        static readonly Color[] Ocean = { Color.FromArgb(0, 20, 160), Color.FromArgb(0, 110, 255), Color.FromArgb(0, 230, 200), Color.FromArgb(0, 70, 220) };

        static double Frac(double v) { return v - Math.Floor(v); }
        static double Hash(int a, int b) { uint h = (uint)(a * 374761393) ^ (uint)(b * 668265263); h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xFFFF) / 65535.0; }

        public static Color Hue(double h)
        {
            h = Frac(h) * 6; int s = (int)h; int f = (int)((h - s) * 255);
            switch (s) { case 0: return Color.FromArgb(255, f, 0); case 1: return Color.FromArgb(255 - f, 255, 0); case 2: return Color.FromArgb(0, 255, f); case 3: return Color.FromArgb(0, 255 - f, 255); case 4: return Color.FromArgb(f, 0, 255); default: return Color.FromArgb(255, 0, 255 - f); }
        }

        static Color Blend(Color[] p, double pos)
        {
            pos = Frac(pos) * p.Length; int i = (int)pos % p.Length; double f = pos - Math.Floor(pos); Color a = p[i], b = p[(i + 1) % p.Length];
            return Color.FromArgb((int)(a.R + (b.R - a.R) * f), (int)(a.G + (b.G - a.G) * f), (int)(a.B + (b.B - a.B) * f));
        }

        static Color Dim(Color c, double k) { k = Math.Max(0, Math.Min(1, k)); return Color.FromArgb((int)(c.R * k), (int)(c.G * k), (int)(c.B * k)); }

        public void FeedScreen(ScreenSampler s)
        {
            for (int i = 0; i <= Parts; i++)
            {
                var c = i < Parts ? s.Column(i, Parts) : s.Column(0, 1);
                for (int k = 0; k < 3; k++) screen[i][k] += (c[k] - screen[i][k]) * 0.35; // smooth transition
            }
        }

        static Color ToColor(double[] v) { return Color.FromArgb((int)v[0], (int)v[1], (int)v[2]); }

        public Color Pixel(ZoneSetting s, int i, double sec)
        {
            double t = sec * (0.15 + s.Speed / 100.0 * 1.7), x = i / 24.0, k = s.Bright / 100.0; Color c = s.Color;
            switch (s.Mode)
            {
                case 0x00: return Color.Black;
                case 0x01: return Dim(c, k);
                case 0x02: return Dim(c, k * (0.5 - 0.5 * Math.Cos(t * 2.5)));
                case 0x03: return Frac(t * 1.5) < 0.5 ? Dim(c, k) : Color.Black;
                case 0x04: return Dim(Hue(t * 0.12), k);
                case 0x05: return Dim(Hue(Hash(3, (int)(t * 2))), k);
                case 0x08: return Frac(x) < 0.5 + 0.45 * Math.Sin(t * 3) ? Dim(Hue(t * 0.1), k) : Color.Black;
                case 0x09: return Frac(x) < Frac(t * 0.4) ? Dim(Hue(Math.Floor(t * 0.4) * 0.17), k) : Color.Black;
                case 0x0A: return Dim(Hue((Math.Floor(t * 0.4) + (Frac(x) < Frac(t * 0.4) ? 1 : 0)) * 0.17), k);
                case 0x0B: return Dim(Hue(t * 0.1), k * Math.Max(0, 1 - Math.Abs(Frac(x) - (0.5 + 0.45 * Math.Sin(t * 2))) * 6));
                case 0x0C: return Dim(Hue(x * 0.3 + t * 0.08), k);
                case 0x0D: return Dim(Blend(Ocean, x + t * 0.25), k);
                case 0x80: return Dim(ToColor(screen[Parts]), k);
                case 0x81: { double q = Frac(x) * 2; if (q > 1) q = 2 - q; return Dim(ToColor(screen[Math.Min(Parts - 1, (int)(q * Parts))]), k); }
                case 0x83: return Dim(Blend(Aurora, x * 0.6 + t * 0.15), k * (0.65 + 0.35 * Math.Sin(x * 5 - t * 1.3)));
                case 0x84: return Dim(Blend(Sunset, x * 0.6 + t * 0.2), k);
                case 0x85: return Dim(Blend(Ocean, x * 0.7 - t * 0.2), k * (0.7 + 0.3 * Math.Sin(x * 6 + t * 2)));
                case 0x86:
                    {
                        double q = t * 7; int n = (int)q; double f = q - n, h = Hash(i, n) * (1 - f) + Hash(i, n + 1) * f;
                        return Dim(Color.FromArgb(255, (int)(20 + 110 * h * h), 0), k * (0.25 + 0.75 * h));
                    }
                case 0x87: { double d = Frac(t * 0.6 - x); return Dim(c, k * Math.Pow(1 - d, 4)); }
                case 0x88:
                    {
                        double q = t * 0.8 + Hash(i, 7) * 10; int n = (int)q; double f = q - n;
                        return Dim(c, k * (0.05 + (Hash(i, n) > 0.65 ? Math.Sin(f * Math.PI) : 0)));
                    }
                case 0x89: { double w = 0.5 + 0.5 * Math.Sin((x - t * 0.5) * 2 * Math.PI); return Dim(c, k * (0.05 + 0.95 * w * w)); }
                case 0x8A: { double p = Frac(t * 0.8); return Dim(c, k * Math.Min(1, 0.08 + Math.Exp(-Math.Pow((p - 0.12) * 14, 2)) + 0.6 * Math.Exp(-Math.Pow((p - 0.38) * 12, 2)))); }
                default: return Dim(Hue(x - t * 0.3), k); // Flowing rainbow
            }
        }

        // One frame = 16 packets: 18 lights in the first, then 19 per packet, in zone order.
        public byte[][] Frame(List<Zone> zones, double sec)
        {
            var data = new byte[54 + 15 * 57]; int o = 0;
            foreach (var z in zones)
                for (int i = 0; i < z.Leds && o + 3 <= data.Length; i++)
                {
                    var c = Pixel(z.Set, i, sec); bool rFirst = z.Swap ^ z.Set.Flip;
                    data[o++] = rFirst ? c.R : c.G; data[o++] = rFirst ? c.G : c.R; data[o++] = c.B;
                }
            var res = new byte[16][]; int at = 0;
            for (int p = 0; p < 16; p++)
            {
                var b = new byte[65]; b[1] = 0x10; b[3] = 0xFF; int head = p == 0 ? 9 : 5, n = p == 0 ? 54 : 57;
                if (p == 0) { b[4] = 0xE3; b[7] = 0x2F; b[8] = 0x01; } else b[4] = 0xE4;
                Array.Copy(data, at, b, head, n); at += n; res[p] = b;
            }
            return res;
        }
    }

    // Sends animations in the background at low priority: one thread for the board, one for OpenRGB and one per device added by hand.
    public class Runner
    {
        class Job { public volatile bool Stop; public Animator Anim = new Animator(); public List<Zone> Zones; public string Monitor; public bool Sample; public Func<string> Rival; }
        Job job; readonly List<Thread> threads = new List<Thread>();
        public volatile int Frames, DeviceFrames; public volatile string Error; public volatile bool DevicesChanged; public volatile Animator Live;
        readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> problems = new System.Collections.Concurrent.ConcurrentDictionary<string, string>();
        public string DeviceError { get { foreach (var p in problems) return p.Key + ": " + p.Value; return null; } }
        public bool Running { get { return threads.Count > 0; } }

        public static bool Soft(Zone z) { return Mode.Find(z.Set.Mode).Soft; }
        static bool Screen(Zone z) { return z.Set.Mode == 0x80 || z.Set.Mode == 0x81; }

        public void Start(Func<ILink> open, Func<Zone, IRemote> devices, Func<string> rival, List<Zone> source, string monitor)
        {
            Stop(); Frames = DeviceFrames = 0; Error = null; problems.Clear(); job = new Job(); Live = job.Anim;
            var board = source.FindAll(z => !z.IsRemote).ConvertAll(z => z.Copy()); var other = source.FindAll(z => z.IsRemote).ConvertAll(z => z.Copy());
            bool boardRuns = board.Exists(Soft);
            if (boardRuns) Launch(new Job { Zones = board, Sample = source.Exists(Screen) }, monitor, rival, j => BoardLoop(j, open));
            bool sampled = boardRuns; var groups = new List<List<Zone>>(); var rgb = other.FindAll(z => z.IsOpenRgb); if (rgb.Count > 0) groups.Add(rgb);
            foreach (var z in other) if (z.IsCustom) groups.Add(new List<Zone> { z });
            foreach (var g in groups)
            {
                bool sample = !sampled && source.Exists(Screen); sampled = true; var first = g[0]; // one thread watches the screen for all of them
                Launch(new Job { Zones = g, Sample = sample }, monitor, rival, j => DeviceLoop(j, () => devices(first), first.IsCustom ? first.Label : "OpenRGB"));
            }
        }

        readonly List<Job> jobs = new List<Job>();
        void Launch(Job j, string monitor, Func<string> rival, Action<Job> loop)
        {
            j.Anim = job.Anim; j.Monitor = monitor; j.Rival = rival; jobs.Add(j);
            var th = new Thread(() => loop(j)); th.IsBackground = true; th.Priority = ThreadPriority.BelowNormal; threads.Add(th); th.Start();
        }

        public void Stop() { foreach (var j in jobs) j.Stop = true; foreach (var t in threads) t.Join(4000); jobs.Clear(); threads.Clear(); }
        static void Nap(Job j, int ms) { while (ms > 0 && !j.Stop) { Thread.Sleep(Math.Min(ms, 100)); ms -= 100; } }

        static bool Same(byte[][] a, byte[][] b)
        {
            if (a == null) return false;
            for (int p = 0; p < a.Length; p++) for (int i = 0; i < 65; i++) if (a[p][i] != b[p][i]) return false;
            return true;
        }

        // Repeats one step at the frame rate until stopped, and pauses while another lighting app is open.
        static void Every(Job j, Stopwatch clock, ScreenSampler s, Action<long> step)
        {
            long nextRival = clock.ElapsedMilliseconds + 5000, nextArea = 0; Rectangle area = Rectangle.Empty;
            while (!j.Stop)
            {
                long begin = clock.ElapsedMilliseconds;
                if (begin > nextRival) { if (j.Rival() != null) return; nextRival = begin + 5000; }
                if (j.Sample)
                {
                    if (area.IsEmpty || begin > nextArea) { area = Monitors.Area(j.Monitor); nextArea = begin + 2000; }
                    if (s.Grab(area)) j.Anim.FeedScreen(s);
                }
                step(begin); Thread.Sleep((int)Math.Max(5, Animator.FrameMs - (clock.ElapsedMilliseconds - begin)));
            }
        }

        void BoardLoop(Job j, Func<ILink> open)
        {
            var clock = Stopwatch.StartNew();
            using (var s = new ScreenSampler())
                while (!j.Stop)
                    try
                    {
                        if (j.Rival() != null) { Nap(j, 3000); continue; }
                        using (var link = open())
                        {
                            byte[][] last = null; long lastSent = 0;
                            Every(j, clock, s, now =>
                            {
                                var f = j.Anim.Frame(j.Zones, now / 1000.0);
                                if (!Same(last, f) || now - lastSent > 1000) { foreach (var p in f) link.Send(p); last = f; lastSent = now; }
                                Frames++; Error = null;
                            });
                        }
                    }
                    catch (Exception ex) { Error = ex.Message; Nap(j, 2000); } // for example right after the PC wakes up
        }

        void DeviceLoop(Job j, Func<IRemote> open, string name)
        {
            var clock = Stopwatch.StartNew();
            using (var s = new ScreenSampler())
                while (!j.Stop)
                    try
                    {
                        if (j.Rival() != null) { Nap(j, 3000); continue; }
                        using (var link = open())
                        {
                            var zones = Remote.Match(j.Zones, link.Read()); if (zones.Count == 0) throw new System.IO.IOException("the devices were not found yet.");
                            var taken = new HashSet<int>(); foreach (var z in zones) if (taken.Add(z.Device)) link.TakeControl(z.Device);
                            var last = new Color[zones.Count][]; var due = new long[zones.Count];
                            Every(j, clock, s, now =>
                            {
                                if (link.ListChanged()) { DevicesChanged = true; throw new System.IO.IOException("The device list changed."); }
                                for (int i = 0; i < zones.Count; i++)
                                {
                                    var z = zones[i]; if (now < due[i] || (z.Slow && last[i] != null)) continue; // no live mode: set once, spare its flash memory
                                    var c = Remote.Colors(j.Anim, z, now / 1000.0); bool same = last[i] != null; for (int k = 0; same && k < c.Length; k++) same = c[k] == last[i][k];
                                    if (same) continue;
                                    link.Show(z, c); last[i] = c; due[i] = now + z.MinGap; // RAM and commands are slow, so they get fewer frames
                                }
                                DeviceFrames++; if (problems.Count > 0) { string x; problems.TryRemove(name, out x); }
                            });
                        }
                    }
                    catch (Exception ex) { problems[name] = ex.Message; Nap(j, 2000); }
        }
    }
}
