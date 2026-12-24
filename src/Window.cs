// PC Light Control window: click an effect or a color and it is applied right away.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCLightControl
{
    static class Theme
    {
        // All neutral: the lights are the only colorful thing in this window.
        public static readonly Color Back = Color.FromArgb(28, 28, 28), Side = Color.FromArgb(21, 21, 21), Hover = Color.FromArgb(42, 42, 42), Pick = Color.FromArgb(58, 58, 58), Line = Color.FromArgb(64, 64, 64), Text = Color.FromArgb(232, 232, 232), Muted = Color.FromArgb(158, 158, 158);
        static readonly bool modern = Exists("Segoe UI Variable Text");
        static bool Exists(string n) { using (var f = new Font(n, 9f)) return f.Name == n; }
        public static Font Font(float size, bool strong = false) { return new Font(modern ? (strong ? "Segoe UI Variable Display Semib" : "Segoe UI Variable Text") : strong ? "Segoe UI Semibold" : "Segoe UI", size); }
    }

    public enum Look { Button, Row, Tab }

    // Still a real Button, so Tab, Space and screen readers keep working.
    public class FlatBtn : Button
    {
        protected bool Hot; bool on; public Look Style; public bool On { get { return on; } set { if (on != value) { on = value; Invalidate(); } } }
        public FlatBtn() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
        protected override void OnMouseEnter(EventArgs e) { Hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Color under = Parent == null ? Theme.Back : Parent.BackColor; int u = Math.Max(1, Font.Height / 16);
            g.Clear(Style == Look.Tab ? under : On ? Theme.Pick : Hot ? Theme.Hover : under);
            if (Style == Look.Button) using (var p = new Pen(On ? Theme.Text : Theme.Line, u)) g.DrawRectangle(p, u / 2, u / 2, Width - u, Height - u);
            if (Style == Look.Tab && (On || Hot)) using (var b = new SolidBrush(On ? Theme.Text : Theme.Line)) g.FillRectangle(b, 0, Height - 2 * u, Width, 2 * u);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -3 * u, -3 * u), Theme.Text, under);
            var r = ClientRectangle; if (Style == Look.Row) { r.X += Font.Height; r.Width -= Font.Height; }
            TextRenderer.DrawText(g, Text, Font, r, On || Hot || Style == Look.Button ? Theme.Text : Color.FromArgb(200, 200, 200), (Style == Look.Row ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    // Color chips side by side, like a paint card.
    public class Swatch : FlatBtn
    {
        public Color Pick;
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Pick); int u = Math.Max(2, Width / 14);
            if (!On && !Hot && !(Focused && ShowFocusCues)) return;
            using (var p = new Pen(Pick.GetBrightness() > 0.55f || Pick.G > 180 ? Color.Black : Color.White, On ? u : 1)) e.Graphics.DrawRectangle(p, u, u, Width - 2 * u - 1, Height - 2 * u - 1);
        }
    }

    public class PartItem { public string Name, Detail, Info; public Func<int, Color> Light; public int Sticks = 2; }

    // Draws the parts of the PC with their live colors. Several parts = home screen, one part = close-up.
    public class PartView : Control
    {
        struct Dot { public int Item, Led; public RectangleF Box; public float From, Sweep; }
        public event Action<string> Picked; public double PaintMs;
        List<PartItem> items = new List<PartItem>(); readonly List<Dot> dots = new List<Dot>(); readonly List<RectangleF> cells = new List<RectangleF>();
        Bitmap still; Color[] shown = new Color[0]; int hot = -1; readonly Stopwatch watch = new Stopwatch();
        public PartView() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); TabStop = false; AccessibleName = "Light preview"; }
        public void Fill(List<PartItem> list) { items = list; hot = -1; if (still != null) still.Dispose(); still = null; Invalidate(); }

        Color[] Now() { var c = new Color[dots.Count]; for (int i = 0; i < c.Length; i++) c[i] = items[dots[i].Item].Light(dots[i].Led); return c; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; if (items.Count == 0 || Width < 50 || Height < 40) { g.Clear(Parent.BackColor); return; }
            watch.Restart(); if (still == null || still.Size != ClientSize) DrawStill(); shown = Now();
            g.CompositingMode = CompositingMode.SourceCopy; g.DrawImageUnscaled(still, 0, 0); g.CompositingMode = CompositingMode.SourceOver; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(Color.Black)) using (var b = new SolidBrush(Color.Black))
                for (int i = 0; i < dots.Count; i++)
                {
                    var d = dots[i]; Color c = Color.FromArgb(Math.Max(shown[i].R, (byte)40), Math.Max(shown[i].G, (byte)40), Math.Max(shown[i].B, (byte)40));
                    if (d.Sweep > 0) { p.Color = c; p.Width = d.Box.Width * 0.0625f; g.DrawArc(p, d.Box.X, d.Box.Y, d.Box.Width, d.Box.Height, d.From, d.Sweep); } else { b.Color = c; g.FillRectangle(b, d.Box); }
                }
            if (hot >= 0 && hot < cells.Count) using (var p = new Pen(Theme.Muted)) { var c = cells[hot]; g.DrawRectangle(p, c.X, c.Y, c.Width - 1, c.Height - 1); }
            PaintMs = watch.Elapsed.TotalMilliseconds;
        }

        // Repaint only when a color really changed.
        public void Tick() { if (items.Count == 0 || still == null) return; var n = Now(); for (int i = 0; i < n.Length; i++) if (i >= shown.Length || n[i] != shown[i]) { Invalidate(); Update(); return; } }

        int At(Point p) { return items.Count < 2 ? -1 : cells.FindIndex(c => c.Contains(p)); }
        protected override void OnMouseMove(MouseEventArgs e) { int n = At(e.Location); if (n != hot) { hot = n; Cursor = n >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { if (hot >= 0) { hot = -1; Invalidate(); } base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e) { int n = At(e.Location); if (n >= 0 && Picked != null) Picked(items[n].Name); base.OnMouseClick(e); }

        // Outlines never change, so they are drawn once per window size.
        void DrawStill()
        {
            if (still != null) still.Dispose(); still = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); dots.Clear(); cells.Clear();
            int n = items.Count, cols = n <= 3 ? n : n == 4 ? 2 : n <= 9 ? 3 : 4, rows = (n + cols - 1) / cols; float gap = n == 1 ? 0 : Font.Height * 0.6f, w = (Width - gap * (cols - 1)) / cols, h = (Height - gap * (rows - 1)) / rows;
            using (var g = Graphics.FromImage(still)) using (var small = Theme.Font(9f))
            {
                g.Clear(Parent.BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
                for (int i = 0; i < n; i++)
                {
                    var cell = new RectangleF(i % cols * (w + gap), i / cols * (h + gap), w, h); cells.Add(cell); var art = cell;
                    if (n > 1)
                    {
                        using (var b = new SolidBrush(Theme.Side)) g.FillRectangle(b, cell);
                        int pad = Font.Height / 2, line = Font.Height + 4; var text = new Rectangle((int)cell.X + pad, (int)cell.Y + pad / 2, (int)w - 2 * pad, line);
                        TextRenderer.DrawText(g, items[i].Name, Font, text, Theme.Text, Theme.Side, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                        int used = TextRenderer.MeasureText(items[i].Name, Font).Width; text.X += used; text.Width -= used;
                        if (text.Width > 40) TextRenderer.DrawText(g, items[i].Detail, small, text, Theme.Muted, Theme.Side, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                        int low = small.Height + 2; var foot = new Rectangle((int)cell.X + pad, (int)(cell.Y + h) - low - pad / 2, (int)w - 2 * pad, low);
                        TextRenderer.DrawText(g, items[i].Info, small, foot, Theme.Muted, Theme.Side, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                        art = new RectangleF(cell.X + pad, cell.Y + line + pad / 2, w - 2 * pad, h - line - low - 1.5f * pad);
                    }
                    if (art.Width > 10 && art.Height > 10) Art(g, i, art);
                }
            }
        }

        static RectangleF Fit(RectangleF a, float ratio) { float w = Math.Min(a.Width, a.Height * ratio), h = w / ratio; return new RectangleF(a.X + (a.Width - w) / 2, a.Y + (a.Height - h) / 2, w, h); }
        void Add(int item, int led, float x, float y, float w, float h) { dots.Add(new Dot { Item = item, Led = led, Box = new RectangleF(x, y, w, h) }); }

        void Art(Graphics g, int item, RectangleF a)
        {
            using (var line = new Pen(Theme.Line)) using (var dark = new SolidBrush(Color.FromArgb(46, 46, 46)))
                switch (items[item].Name)
                {
                    case "Case fans": { var r = Fit(a, 5.3f); float s = r.Height; for (int f = 0; f < 5; f++) Fan(g, item, r.X + f * (r.Width - s) / 4, r.Y, s, f * 20); break; }
                    case "CPU fan": { var r = Fit(a, 1); Fan(g, item, r.X, r.Y, r.Width, 0); break; }
                    case "RAM":
                        {
                            int sticks = items[item].Sticks; var r = Fit(a, 7f / (1.5f * sticks)); float step = r.Height / sticks, h = step * 0.72f;
                            for (int k = 0; k < sticks; k++)
                            {
                                float y = r.Y + k * step; g.FillRectangle(dark, r.X, y + h * 0.3f, r.Width, h * 0.7f); g.DrawRectangle(line, r.X, y, r.Width - 1, h);
                                for (int i = 0; i < 8; i++) Add(item, i, r.X + i * r.Width / 8 + 1, y + 1, r.Width / 8 - 2, h * 0.3f);
                            }
                            break;
                        }
                    case "Motherboard":
                        {
                            var r = Fit(a, 0.9f); float u = r.Width / 20; g.DrawRectangle(line, r.X, r.Y, r.Width - 1, r.Height - 1);
                            g.DrawRectangle(line, r.X + 6 * u, r.Y + 4 * u, 5 * u, 5 * u); for (int i = 0; i < 4; i++) g.FillRectangle(dark, r.X + (13 + i) * u, r.Y + 3 * u, 0.6f * u, 8 * u);
                            for (int i = 0; i < 2; i++) g.FillRectangle(dark, r.X + 2 * u, r.Y + (13.5f + 3 * i) * u, 9 * u, u); g.FillRectangle(dark, r.X + 13 * u, r.Y + 14 * u, 4 * u, 4 * u);
                            for (int i = 0; i < 8; i++) Add(item, i, r.X + 1.2f * u, r.Y + (1.5f + i * 1.2f) * u, 2 * u, u);
                            for (int i = 0; i < 6; i++) Add(item, 8 + i, r.X + r.Width - 1.6f * u, r.Y + (12.5f + i * 1.2f) * u, 0.8f * u, u);
                            break;
                        }
                    case "GPU":
                        {
                            var r = Fit(a, 2.5f); g.FillRectangle(dark, r); g.DrawRectangle(line, r.X, r.Y, r.Width - 1, r.Height - 1);
                            for (int f = 0; f < 2; f++) { float s = r.Height * 0.62f; g.DrawEllipse(line, r.X + r.Width * (0.27f + 0.46f * f) - s / 2, r.Y + r.Height * 0.56f - s / 2, s, s); }
                            for (int i = 0; i < 14; i++) Add(item, i, r.X + r.Width * 0.03f + i * r.Width * 0.94f / 14, r.Y + r.Height * 0.06f, r.Width * 0.94f / 14 - 1, r.Height * 0.09f);
                            break;
                        }
                    case "Keyboard": { var r = Fit(a, 3); float c = r.Width / 15; g.DrawRectangle(line, r.X, r.Y, r.Width - 1, r.Height - 1); for (int i = 0; i < 56; i++) Add(item, i % 14, r.X + (0.6f + i % 14) * c, r.Y + (0.6f + i / 14) * c, c * 0.8f, c * 0.8f); break; }
                    default: { var r = Fit(a, 9); g.FillRectangle(dark, r); for (int i = 0; i < 24; i++) Add(item, i, r.X + i * r.Width / 24 + 1, r.Y + r.Height * 0.3f, r.Width / 24 - 2, r.Height * 0.4f); break; }
                }
        }

        void Fan(Graphics g, int item, float x, float y, float s, int first)
        {
            float cx = x + s / 2, cy = y + s / 2, r = s * 0.40f, hub = s * 0.13f, hole = s * 0.035f;
            using (var p = new Pen(Theme.Line, Math.Max(1, s / 150))) { g.DrawRectangle(p, x + 1, y + 1, s - 2, s - 2); foreach (float a in new[] { 0.07f, 0.93f }) foreach (float c in new[] { 0.07f, 0.93f }) g.DrawEllipse(p, x + s * a - hole / 2, y + s * c - hole / 2, hole, hole); }
            using (var p = new Pen(Color.FromArgb(46, 46, 46), s * 0.022f)) for (int i = 0; i < 7; i++)
                { double a = i * 2 * Math.PI / 7; g.DrawBezier(p, P(cx, cy, hub, a), P(cx, cy, r * 0.55f, a + 0.15), P(cx, cy, r * 0.75f, a + 0.4), P(cx, cy, r * 0.84f, a + 0.75)); }
            using (var b = new SolidBrush(Color.FromArgb(46, 46, 46))) g.FillEllipse(b, cx - hub, cy - hub, 2 * hub, 2 * hub);
            for (int i = 0; i < 20; i++) dots.Add(new Dot { Item = item, Led = first + i, Box = new RectangleF(cx - r, cy - r, 2 * r, 2 * r), From = i * 18f - 90, Sweep = 15.5f });
        }

        protected override void Dispose(bool all) { if (all && still != null) still.Dispose(); base.Dispose(all); }
        static PointF P(float x, float y, float r, double a) { return new PointF(x + r * (float)Math.Cos(a), y + r * (float)Math.Sin(a)); }
    }

    public class Slider : Control
    {
        int v = 50; public event EventHandler Changed;
        public int Value { get { return v; } set { value = Math.Max(0, Math.Min(100, value)); if (v != value) { v = value; Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); } } }
        public Slider() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true); TabStop = true; Cursor = Cursors.Hand; AccessibleRole = AccessibleRole.Slider; }
        void At(int x) { float r = Height / 2f; Value = (int)Math.Round((x - r) * 100 / (Width - 2 * r)); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); At(e.X); base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (e.Button == MouseButtons.Left) At(e.X); base.OnMouseMove(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Left) Value -= 5; if (e.KeyCode == Keys.Right) Value += 5; base.OnKeyDown(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Parent.BackColor); int u = Math.Max(1, Height / 28), r = Height / 2, x = r + (int)((Width - 2 * r) * v / 100f);
            using (var b = new SolidBrush(Theme.Line)) g.FillRectangle(b, r, r - u, Width - 2 * r, 2 * u);
            using (var b = new SolidBrush(Theme.Text)) { g.FillRectangle(b, r, r - u, x - r, 2 * u); g.FillRectangle(b, x - 4 * u, r - 9 * u, 8 * u, 18 * u); }
            if (Focused) using (var p = new Pen(Theme.Muted, u)) g.DrawRectangle(p, x - 7 * u, r - 12 * u, 14 * u, 24 * u);
        }
    }

    public class Pane : Panel { public Pane() { DoubleBuffered = true; } }

    public class MainForm : Form
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string a, string b);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);
        static readonly int[] Palette = {
            0xFFFFFF, 0xFFD6A0, 0xFFB050, 0xFF8000, 0xFF5A00, 0xFF2800, 0xFF0000, 0xFF0040, 0xFF0078, 0xFF00B4, 0xFF64C8, 0xFF00FF, 0xDC00FF, 0xB400FF, 0x8C00FF,
            0xFFFF00, 0xC8FF00, 0x80FF00, 0x00FF00, 0x00FF50, 0x00FF96, 0x00FFC8, 0x00FFFF, 0x00C8FF, 0x0096FF, 0xA0C8FF, 0x0050FF, 0x0000FF, 0x3C00FF, 0x6400FF };

        public Func<ILink> Open = () => new HidLink();
        public Func<string> RivalCheck = Rival.Running;
        public Func<IRemote> OpenDevices = () => new OpenRgbLink();
        public Func<bool> DevicesReady = () => OpenRgbLink.Available();
        public List<CustomDevice> Custom = new List<CustomDevice>(); readonly ToolTip tip = new ToolTip();
        IRemote Link(Zone z) { if (!z.IsCustom) return OpenDevices(); var d = Custom.Find(c => "custom/" + c.Id == z.Key); if (d == null) throw new System.IO.IOException("The device was removed."); return new CustomLink(d); }
        public List<Zone> Zones = new List<Zone>();
        public Runner Anim = new Runner(); public NotifyIcon Tray = new NotifyIcon(); public bool StartHidden;
        public Label Status = new Label(); public Slider Speed = new Slider(), Bright = new Slider(); public CheckBox Auto = new CheckBox(), Flip = new CheckBox();
        public Pane List = new Pane(), ZoneBar = new Pane(), Colors = new Pane(), Displays = new Pane(); public PartView View = new PartView();
        FlatBtn more = new FlatBtn(), find = new FlatBtn(), off = new FlatBtn(); Label name = new Label(), note = new Label(), info = new Label(), speedText = new Label(), brightText = new Label(), speedName = new Label(), brightName = new Label();
        float k = 1;
        System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer(), draw = new System.Windows.Forms.Timer(), delay = new System.Windows.Forms.Timer(), rescan = new System.Windows.Forms.Timer();
        readonly Stopwatch clock = Stopwatch.StartNew(); readonly Animator look = new Animator(); readonly ZoneSetting sample = new ZoneSetting();
        string part; SetupForm setup; string deviceProblem; bool scanning; Mode mode = Mode.All[0]; Color color = Color.White; bool loading, started, quitting, wasRival, paused;

        public MainForm()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
            Text = "PC Light Control"; Font = Theme.Font(10f); AutoScaleMode = AutoScaleMode.None; StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Back; ForeColor = Theme.Text; DoubleBuffered = true; ClientSize = new Size(S(1080), S(700)); MinimumSize = new Size(S(900), S(600));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { Icon = SystemIcons.Application; }

            List.BackColor = Theme.Side; List.AutoScroll = true; Controls.Add(List);
            Group("Match screen", m => m.Id == 0x80 || m.Id == 0x81); Group("Animations", m => m.Soft && m.Id > 0x81); Group("Runs without the app", m => !m.Soft && m.Id != 0);
            Controls.Add(ZoneBar); View.Picked += p => SelectPart(p); Controls.Add(View);
            name.Font = Theme.Font(17f, true); name.UseMnemonic = false; Controls.Add(name); note.ForeColor = Theme.Muted; Controls.Add(note); info.ForeColor = Theme.Muted; info.AutoEllipsis = true; info.UseMnemonic = false; Controls.Add(info);
            Status.TextAlign = ContentAlignment.MiddleRight; Controls.Add(Status);
            foreach (int rgb in Palette)
            {
                var s = new Swatch { Pick = Color.FromArgb(rgb >> 16, (rgb >> 8) & 255, rgb & 255), AccessibleName = "Color " + rgb.ToString("X6") };
                Color own = s.Pick; s.Click += (o, e) => PickColor(own); Colors.Controls.Add(s);
            }
            more.Text = "More colors"; Colors.Controls.Add(more); Controls.Add(Colors); Controls.Add(Displays);
            more.Click += (o, e) => { using (var d = new ColorDialog { Color = color, FullOpen = true }) if (d.ShowDialog(this) == DialogResult.OK) PickColor(d.Color); };
            Row("Bright", brightName, Bright, brightText); Row("Speed", speedName, Speed, speedText); Bright.Value = 100;
            Speed.Changed += (o, e) => Later(); Bright.Changed += (o, e) => Later();
            Check(Auto, "Start with Windows"); Check(Flip, "Red and green are swapped"); Auto.Click += (o, e) => SetAuto(Auto.Checked); Flip.Click += (o, e) => Apply();
            find.Text = "Set up parts"; find.Click += (o, e) => SetUp(); Controls.Add(find);
            off.Click += (o, e) => Toggle(); Controls.Add(off);
            FillDisplays(); EventHandler changed = (o, e) => FillDisplays(); SystemEvents.DisplaySettingsChanged += changed; FormClosed += (o, e) => SystemEvents.DisplaySettingsChanged -= changed;

            var menu = new ContextMenuStrip(); menu.Items.Add("Open PC Light Control", null, (o, e) => ShowMe()); menu.Items.Add("Stop animations and exit", null, (o, e) => Quit());
            Tray.Icon = Icon; Tray.Text = "PC Light Control"; Tray.ContextMenuStrip = menu; Tray.DoubleClick += (o, e) => ShowMe();
            Load += (o, e) => Start();
            timer.Interval = 2000; timer.Tick += (o, e) => RivalStatus();
            draw.Interval = 60; draw.Tick += (o, e) => { draw.Stop(); View.Tick(); draw.Interval = (int)Math.Max(60, Math.Min(500, View.PaintMs * 4)); draw.Start(); };
            rescan.Interval = 5000; rescan.Tick += (o, e) => Scan(false);
            delay.Interval = 350; delay.Tick += (o, e) => { delay.Stop(); Apply(); };
            Activated += (o, e) => draw.Start(); Deactivate += (o, e) => draw.Stop(); // the preview stops while the window is not in use
            FormClosed += (o, e) => { Anim.Stop(); Tray.Dispose(); timer.Dispose(); draw.Dispose(); delay.Dispose(); rescan.Dispose(); };
            Sync(); Arrange();
        }

        int S(float v) { return (int)Math.Round(v * k); }
        void Check(CheckBox c, string t) { c.Text = t; c.AutoSize = true; Controls.Add(c); }
        void Row(string t, Label name, Slider s, Label val) { name.Text = s.AccessibleName = t; val.ForeColor = Theme.Muted; val.TextAlign = ContentAlignment.TopRight; Controls.Add(name); Controls.Add(s); Controls.Add(val); }

        void Group(string title, Predicate<Mode> want)
        {
            List.Controls.Add(new Label { Text = title, ForeColor = Theme.Muted, Font = Theme.Font(9f), TextAlign = ContentAlignment.BottomLeft });
            foreach (var m in Mode.All) if (want(m)) { var pick = m; var b = new FlatBtn { Style = Look.Row, Text = m.Name, Tag = m, Font = Font }; b.Click += (o, e) => PickMode(pick); List.Controls.Add(b); }
        }

        // Monitor map, arranged the same way as in Windows.
        void FillDisplays()
        {
            Clear(Displays); var all = Screen.AllScreens;
            Displays.Controls.Add(new Label { Text = "Screen to match", ForeColor = Theme.Muted, AutoSize = false });
            foreach (var s in all)
            {
                string id = s.Primary ? "primary" : s.DeviceName, no = s.DeviceName.Substring(s.DeviceName.LastIndexOf('Y') + 1);
                var b = new FlatBtn { Text = s.Primary ? no + " (main)" : no, Tag = s.Bounds, Name = id, Font = Font, AccessibleName = "Monitor " + no }; b.Click += (o, e) => PickDisplay(id); Displays.Controls.Add(b);
            }
            if (all.Length > 1) { var b = new FlatBtn { Text = "All monitors", Name = "all", Font = Font }; b.Click += (o, e) => PickDisplay("all"); Displays.Controls.Add(b); }
            Sync(); Arrange();
        }

        public void PickDisplay(string id) { Store.Monitor = id; Sync(); Apply(); }
        public static void Clear(Control c) { var old = new List<Control>(); foreach (Control x in c.Controls) old.Add(x); c.Controls.Clear(); foreach (var x in old) x.Dispose(); }

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (WindowState != FormWindowState.Minimized) Arrange(); }

        // Every position follows the window size, so the content grows when maximized.
        void Arrange()
        {
            if (off.Parent == null || ClientSize.Width < 100) return;
            SuspendLayout(); int w = ClientSize.Width, h = ClientSize.Height, side = S(216), pad = S(28), x = side + pad, iw = w - x - pad;
            List.SetBounds(0, 0, side, h); int y = S(6) + List.AutoScrollPosition.Y, lw = List.ClientSize.Width;
            foreach (Control c in List.Controls) { int ch = c is Label ? S(30) : S(28); c.SetBounds(c is Label ? S(14) : 0, y, c is Label ? lw - S(14) : lw, ch); y += ch + (c is Label ? S(4) : 0); }

            int zx = 0, sum = 0, tabs = ZoneBar.Controls.Count; foreach (Control c in ZoneBar.Controls) sum += TextRenderer.MeasureText(c.Text, c.Font).Width + S(8);
            int space = tabs < 2 ? 0 : Math.Max(0, Math.Min(S(18), (iw - sum) / (tabs - 1))); float fit = Math.Min(1f, iw / (float)Math.Max(1, sum));
            foreach (Control c in ZoneBar.Controls) { int cw = (int)((TextRenderer.MeasureText(c.Text, c.Font).Width + S(8)) * fit); c.SetBounds(zx, 0, cw, S(34)); zx += cw + space; }
            ZoneBar.SetBounds(x, S(16), iw, S(34));

            int bar = h - S(52), sliders = bar - S(50), block = sliders - S(92), title = block - S(74), top = S(88);
            info.SetBounds(x, S(56), iw, S(24)); View.SetBounds(x, top, iw, title - top - S(10)); name.SetBounds(x - S(3), title, iw / 2, S(34)); note.SetBounds(x, title + S(34), iw, S(24)); Status.SetBounds(x + iw / 2, title, iw - iw / 2, S(34));

            int cell = Math.Min(S(38), (iw - S(130)) / 15); Colors.SetBounds(x, block, iw, S(80));
            foreach (Control c in Colors.Controls) { int i = Colors.Controls.IndexOf(c); if (c is Swatch) c.SetBounds(i % 15 * cell, i / 15 * cell, cell, cell); else c.SetBounds(15 * cell + S(14), 0, S(110), S(36)); }

            Displays.SetBounds(x, block, iw, S(84)); var v = SystemInformation.VirtualScreen; float z = Math.Min(S(80) / (float)v.Height, iw * 0.55f / v.Width); int ml = S(140), mr = ml + (int)(v.Width * z);
            foreach (Control c in Displays.Controls)
                if (c is Label) c.SetBounds(0, S(4), ml - S(8), S(24));
                else if (c.Tag is Rectangle) { var r = (Rectangle)c.Tag; c.SetBounds(ml + (int)((r.X - v.X) * z), (int)((r.Y - v.Y) * z), (int)(r.Width * z) - S(4), (int)(r.Height * z)); }
                else c.SetBounds(mr + S(12), 0, S(130), S(36));

            int half = (iw - S(28)) / 2; Slide(brightName, Bright, brightText, x, sliders, half); Slide(speedName, Speed, speedText, Bright.Visible || !IsHandleCreated ? x + half + S(28) : x, sliders, half);
            off.SetBounds(w - pad - S(124), bar, S(124), S(34)); find.SetBounds(w - pad - S(124) - S(134), bar, S(126), S(34)); Auto.Location = new Point(x, bar + S(6)); Flip.Location = new Point(x + S(190), bar + S(6));
            ResumeLayout(); View.Invalidate();
        }

        void Slide(Label name, Slider s, Label val, int x, int y, int w) { name.SetBounds(x, y + S(4), S(54), S(24)); s.SetBounds(x + S(54), y, w - S(104), S(28)); val.SetBounds(x + w - S(48), y + S(4), S(48), S(24)); }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); DarkFrame(Handle, List.Handle); }
        public static void DarkFrame(IntPtr window, IntPtr list) { int on = 1; try { DwmSetWindowAttribute(window, 20, ref on, 4); SetWindowTheme(list, "DarkMode_Explorer", null); } catch (Exception) { } }

        // "Match screen" previews use the colors that are really being sent to the lights.
        Color Preview(ZoneSetting s, int i)
        {
            var live = Anim.Live; return ((s.Mode == 0x80 || s.Mode == 0x81) && Anim.Running && live != null ? live : look).Pixel(s, i, clock.Elapsed.TotalSeconds);
        }

        Color Edited(int i) { sample.Mode = mode.Id; sample.Color = color; sample.Speed = Speed.Value; sample.Bright = Bright.Value; return Preview(sample, i); }

        // Home shows every part with its own settings. A single part shows what is being edited.
        void FillView()
        {
            var items = new List<PartItem>();
            foreach (string p in Present())
            {
                if (part != null && p != part) continue;
                var own = Zones.FindAll(z => z.Part == p); var first = own[0];
                items.Add(new PartItem { Name = p, Info = Describe(p), Detail = Mode.Find(first.Set.Mode).Name, Sticks = Math.Max(1, Math.Min(4, own.Count)), Light = part != null ? (Func<int, Color>)Edited : i => Preview(first.Set, i) });
            }
            View.Fill(items);
        }

        // Says in plain words what a part is made of.
        string Describe(string p)
        {
            var own = Zones.FindAll(z => z.Part == p); var names = new List<string>(); foreach (var z in own) names.Add(p == Parts.Unassigned ? z.Name.Replace(" header", "") : z.Name + " (" + z.Size + ")");
            return (p == Parts.Unassigned ? "Headers: " : "") + string.Join(", ", names.ToArray());
        }

        List<string> Present() { var res = new List<string>(); foreach (string p in Parts.All) if (p != Parts.None && Zones.Exists(z => z.Part == p)) res.Add(p); return res; }
        bool Chosen(Zone z) { return part == null || z.Part == part; }

        void Later() { Sync(); if (!loading) { delay.Stop(); delay.Start(); } }
        public void PickColor(Color c) { color = c; if (!mode.Color) mode = Mode.All[0]; Sync(); Apply(); }
        bool AllOff { get { return Zones.Count > 0 && !Zones.Exists(z => Chosen(z) && z.Set.Mode != 0); } }

        // Off if anything in the current selection is on, otherwise everything goes back to its own last effect.
        public void Toggle()
        {
            if (Zones.Count == 0 || RivalStatus()) return; if (delay.Enabled) Apply();
            bool on = AllOff; foreach (var z in Zones) if (Chosen(z)) z.Set.Switch(on);
            SelectPart(part);
            try { Store.Save(Zones); Activate2(); Say(on ? "Lights on" : "Lights off", false); } catch (Exception ex) { Say("Failed: " + ex.Message, true); }
        }

        public void PickMode(Mode m) { mode = m; Sync(); Apply(); }

        void Sync()
        {
            foreach (Control c in List.Controls) if (c is FlatBtn) ((FlatBtn)c).On = c.Tag == mode;
            foreach (Control c in Colors.Controls) if (c is Swatch) { Color own = ((Swatch)c).Pick; ((Swatch)c).On = own.ToArgb() == color.ToArgb(); }
            bool screen = mode.Id == 0x80 || mode.Id == 0x81, known = false; foreach (Control c in Displays.Controls) known |= c.Name == Store.Monitor && c is FlatBtn;
            foreach (Control c in Displays.Controls) if (c is FlatBtn) ((FlatBtn)c).On = c.Name == (known ? Store.Monitor : "primary");
            Colors.Visible = mode.Color; Displays.Visible = screen; bool b = mode.Color || mode.Soft, move = Bright.Visible != b;
            brightName.Visible = Bright.Visible = brightText.Visible = b; speedName.Visible = Speed.Visible = speedText.Visible = mode.Speed; Flip.Visible = part != null && b;
            string about = part != null ? Describe(part) + (part == Parts.Unassigned ? ". Use Set up parts to say what is plugged in here." : "") : "Click a part to change only that part"; info.Text = about; tip.SetToolTip(info, about);
            off.Text = off.AccessibleName = mode.Id == 0 && AllOff ? "Turn lights on" : "Turn lights off"; off.On = mode.Id == 0 && AllOff;
            speedText.Text = Speed.Value + "%"; brightText.Text = Bright.Value + "%"; name.Text = mode.Id == 0 ? "Lights off" : mode.Name;
            note.Text = mode.Soft || Zones.Exists(z => z.IsRemote && Chosen(z)) ? "Needs PC Light Control running" : "Works without the app";
            if (mode.Id == 0x80) note.Text = "All lights show one color: the main color of the whole screen"; if (mode.Id == 0x81) note.Text = "Along each device, the lights follow the screen from left to right and back"; if (move) Arrange(); View.Invalidate();
        }

        void Say(string t, bool bad) { Status.Text = t; Status.ForeColor = bad ? Color.FromArgb(255, 176, 96) : Theme.Muted; }

        bool RivalStatus()
        {
            string r = RivalCheck();
            if (r != null) Say(r + " is also controlling the lights. Please exit " + r + " first.", true);
            else if (wasRival) Say("", false);
            else if (Anim.Running && (Anim.Error ?? Anim.DeviceError) != null) { Say("Animation paused: " + (Anim.Error ?? Anim.DeviceError), true); paused = true; }
            else if (paused) { paused = false; Say("", false); }
            wasRival = r != null; return wasRival;
        }

        public void Start()
        {
            if (started) return; started = true;
            for (int i = StartHidden ? 10 : 1; i > 0 && Zones.Count == 0; i--)
                try { using (var l = Open()) Zones = Protocol.ReadZones(l); }
                catch (Exception ex) { Say(ex.Message, true); if (i > 1) System.Threading.Thread.Sleep(1000); }
            bool boardMissing = Zones.Count == 0; string boardProblem = Status.Text;
            Custom = CustomStore.Load(); foreach (var d in Custom) Zones.Add(d.ToZone());
            Store.Load(Zones); rescan.Start(); SelectPart(null);
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) Auto.Checked = k != null && k.GetValue("PC Light Control") != null;
            Scan(false); if (Zones.Count == 0) return;
            Say(boardMissing ? boardProblem : "", boardMissing); if (Zones.Exists(z => z.IsRemote || Runner.Soft(z))) Activate2(); RivalStatus(); if (!StartHidden) timer.Start();
        }

        void FillTabs()
        {
            ZoneBar.SuspendLayout(); Clear(ZoneBar); Chip("All lights", part == null, () => SelectPart(null));
            foreach (string p in Present()) { string pick = p; Chip(p, p == part, () => SelectPart(pick)); }
            ZoneBar.ResumeLayout(); Arrange();
        }

        void Chip(string t, bool on, Action a)
        {
            var b = new FlatBtn { Style = Look.Tab, Text = t, On = on, Font = Font };
            b.Click += (o, e) => BeginInvoke(a); ZoneBar.Controls.Add(b);
        }

        public void SelectPart(string p)
        {
            if (delay.Enabled) { delay.Stop(); Apply(); } // the last slider move must not land on another part
            loading = true; part = p != null && Present().Contains(p) ? p : null;
            var s = (Zones.Find(z => part != null ? z.Part == part : z.Part == "Case fans") ?? (Zones.Count > 0 ? Zones[0] : new Zone())).Set;
            color = s.Color; Speed.Value = s.Speed; Bright.Value = s.Bright; Flip.Checked = s.Flip; mode = Mode.Find(s.Mode);
            loading = false; FillTabs(); Sync(); FillView();
        }

        // Look for OpenRGB devices in the background. Automatic scans only run when there is something new to find.
        public void Scan(bool asked)
        {
            if (scanning || !IsHandleCreated || (setup != null && !asked)) return;
            if (!asked && !Anim.DevicesChanged && Zones.Exists(z => z.IsOpenRgb)) return;
            scanning = true; Anim.DevicesChanged = false; bool board = Zones.Exists(z => !z.IsRemote);
            System.Threading.ThreadPool.QueueUserWorkItem(x =>
            {
                List<Zone> found = null; string bad = null;
                try { if (DevicesReady()) using (var l = OpenDevices()) found = Remote.Usable(l.Read(), board); }
                catch (Exception ex) { bad = ex.Message; }
                try { BeginInvoke((Action)(() => { scanning = false; deviceProblem = bad; if (found != null) Merge(found); if (setup != null) setup.Fill(); })); } catch (InvalidOperationException) { }
            });
        }

        // New devices get their saved settings back, or start out matching the rest of the PC.
        void Merge(List<Zone> found)
        {
            var old = Zones.FindAll(z => z.IsOpenRgb); bool same = old.Count == found.Count && found.TrueForAll(f => old.Exists(o => o.Key == f.Key && o.Leds == f.Leds)); if (same) return;
            if (delay.Enabled) Apply();
            var model = (Zones.Find(z => z.Part == "Case fans") ?? Zones.Find(z => !z.IsRemote) ?? new Zone()).Set;
            foreach (var f in found)
            {
                var was = old.Find(o => o.Key == f.Key); if (was != null) { f.Set = was.Set; continue; }
                string p = f.Set.Part; if (!Store.Restore(f)) { f.Set = model.Copy(); f.Set.Part = p; f.Set.Flip = false; }
            }
            foreach (var o in old) if (!found.Exists(f => f.Key == o.Key)) Store.Remember(o);
            Zones.RemoveAll(z => z.IsOpenRgb); Zones.AddRange(found);
            if (Visible) timer.Start(); SelectPart(part); if (setup != null || RivalStatus()) return;
            try { Activate2(); if (found.Count > 0) Say("Found " + found.Count + (found.Count == 1 ? " device light" : " device lights"), false); } catch (Exception ex) { Say("Failed: " + ex.Message, true); }
        }

        public string DeviceInfo()
        {
            int n = Zones.FindAll(z => z.IsOpenRgb).Count; if (deviceProblem != null) return "OpenRGB: " + deviceProblem;
            return n > 0 ? "OpenRGB is connected (" + n + (n == 1 ? " output)." : " outputs).") : "RAM, graphics card, keyboard and other brands need OpenRGB running with its SDK server started. For anything it does not find, use Add device.";
        }

        void SetUp()
        {
            if (Zones.Count > 0 && RivalStatus()) return; if (delay.Enabled) Apply();
            using (setup = new SetupForm(this, k)) setup.ShowDialog(this);
            setup = null; if (Zones.Count == 0) { SelectPart(null); return; }
            SelectPart(part); if (RivalStatus()) return;
            try { CustomStore.Save(Custom); Store.Save(Zones); Activate2(); } catch (Exception ex) { Say("Failed: " + ex.Message, true); }
        }

        // OpenRGB devices share one connection, devices added by hand have their own.
        void Others(List<Zone> zones, Func<Zone, Color> pick)
        {
            Exception bad = null; var rgb = zones.FindAll(z => z.IsOpenRgb);
            if (rgb.Count > 0) try { Remote.Once(OpenDevices, rgb, pick); } catch (Exception ex) { bad = ex; }
            foreach (var z in zones) if (z.IsCustom) { var one = z; try { Remote.Once(() => Link(one), new List<Zone> { one }, pick); } catch (Exception ex) { bad = new System.IO.IOException(one.Label + ": " + ex.Message); } }
            if (bad != null) throw bad;
        }

        // Add, replace or remove a device the user entered.
        public void PutCustom(CustomDevice d, bool remove)
        {
            string key = "custom/" + d.Id; var was = Zones.Find(z => z.Key == key); Custom.RemoveAll(c => c.Id == d.Id); Zones.RemoveAll(z => z.Key == key);
            if (!remove)
            {
                var z = d.ToZone(); z.Set = (was ?? Zones.Find(x => x.Part == "Case fans") ?? (Zones.Count > 0 ? Zones[0] : new Zone())).Set.Copy(); z.Set.Part = d.Part; if (was == null) z.Set.Flip = false;
                Custom.Add(d); Zones.Add(z);
            }
            CustomStore.Save(Custom);
        }

        // Light one output in white and turn the others off. Returns the problem, or null.
        public string Flash(Zone t)
        {
            string r = RivalCheck(); if (r != null) return "Please exit " + r + " first."; Anim.Stop();
            try
            {
                var board = Zones.FindAll(z => !z.IsRemote).ConvertAll(z => { var c = z.Copy(); c.Set = new ZoneSetting { Mode = (byte)(z == t ? 1 : 0) }; return c; });
                if (board.Count > 0) Send(Open, board);
                var other = Zones.FindAll(z => z.IsRemote); Others(other, z => z.Key == t.Key ? Color.White : Color.Black);
                return null;
            }
            catch (Exception ex) { return "Failed: " + ex.Message; }
        }

        public bool Apply()
        {
            delay.Stop(); if (Zones.Count == 0 || RivalStatus()) return false;
            foreach (var z in Zones)
            {
                if (!Chosen(z)) continue;
                z.Set.Mode = mode.Id; if (mode.Id != 0) z.Set.Last = mode.Id; z.Set.Color = color; z.Set.Speed = Speed.Value; z.Set.Bright = Bright.Value; if (part != null) z.Set.Flip = Flip.Checked;
            }
            if (part == null) FillView();
            try { Store.Save(Zones); Activate2(); Sync(); return true; }
            catch (Exception ex) { Say("Failed: " + ex.Message, true); return false; }
        }

        public static void Send(Func<ILink> open, IEnumerable<Zone> zones)
        {
            using (var l = open()) foreach (var z in zones) if (!z.IsRemote) l.Ask(0x10, z.Index, Protocol.SetZone(z, z.Set));
        }

        // Use chip effects where possible, animations where an effect or a device needs them.
        void Activate2()
        {
            Anim.Stop(); var board = Zones.FindAll(z => !z.IsRemote);
            if (board.Count > 0 && !board.Exists(Runner.Soft)) Send(Open, board);
            Anim.Start(Open, Link, RivalCheck, Zones, Store.Monitor);
            Tray.Visible = Anim.Running; Say("Applied", false);
        }

        protected override void SetVisibleCore(bool v)
        {
            if (StartHidden) { if (!IsHandleCreated) CreateHandle(); v = false; }
            base.SetVisibleCore(v);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (delay.Enabled) Apply();
            // Animations need the app, so the X button only hides the window.
            if (e.CloseReason == CloseReason.UserClosing && Anim.Running && !quitting)
            {
                e.Cancel = true; Hide(); timer.Stop(); draw.Stop();
                Tray.ShowBalloonTip(4000, "PC Light Control is still running", "Your lights need it. Right-click the icon to exit.", ToolTipIcon.Info);
            }
            base.OnFormClosing(e);
        }

        public void ShowMe() { StartHidden = false; Show(); WindowState = FormWindowState.Normal; Activate(); timer.Start(); if (Zones.Count > 0) RivalStatus(); }

        void Quit()
        {
            Anim.Stop();
            try
            {
                // Leave a similar chip effect, or a still color, so the lights do not freeze mid-animation.
                if (RivalCheck() == null)
                {
                    var board = Zones.FindAll(z => !z.IsRemote).ConvertAll(z => { var c = z.Copy(); var m = Mode.Find(c.Set.Mode); if (m.Soft) c.Set.Mode = (byte)(m.Color ? 1 : 0x0E); return c; });
                    if (board.Count > 0) Send(Open, board);
                    var other = Zones.FindAll(z => z.IsRemote); Others(other, z => { var s = z.Set.Copy(); if (s.Mode != 0) s.Mode = 1; var o = z.Copy(); o.Set = s; return Remote.Colors(look, o, 0)[0]; });
                }
            }
            catch (Exception) { }
            quitting = true; Close(); Application.ExitThread();
        }

        static void SetAuto(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                if (on) k.SetValue("PC Light Control", "\"" + Application.ExecutablePath + "\" --startup"); else k.DeleteValue("PC Light Control", false);
        }
    }

    // Lists every light output and lets the user say which part of the PC it is.
    public class SetupForm : Form
    {
        readonly MainForm main; readonly float k; readonly Pane rows = new Pane(); readonly Label help = new Label(), devices = new Label(); readonly FlatBtn scan = new FlatBtn(), add = new FlatBtn(), done = new FlatBtn();
        public SetupForm(MainForm owner, float scale)
        {
            main = owner; k = scale; Text = "Set up parts"; Font = owner.Font; BackColor = Theme.Back; ForeColor = Theme.Text; AutoScaleMode = AutoScaleMode.None; ShowInTaskbar = MinimizeBox = MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent; ClientSize = new Size(S(680), S(520));
            help.Text = "Press Flash to light one output in white, look at which part lights up, then pick that part. Outputs marked \"" + Parts.None + "\" are left off the home screen."; help.SetBounds(S(20), S(14), S(640), S(44)); Controls.Add(help);
            rows.AutoScroll = true; rows.BackColor = Theme.Side; rows.SetBounds(S(20), S(64), S(640), S(330)); Controls.Add(rows);
            devices.ForeColor = Theme.Muted; devices.SetBounds(S(20), S(404), S(640), S(60)); Controls.Add(devices);
            scan.Text = "Scan devices"; scan.SetBounds(S(20), S(472), S(130), S(34)); scan.Click += (o, e) => { devices.Text = "Scanning..."; main.Scan(true); }; Controls.Add(scan);
            add.Text = "Add device"; add.SetBounds(S(160), S(472), S(130), S(34)); add.Click += (o, e) => Edit(null); Controls.Add(add);
            done.Text = "Done"; done.SetBounds(S(550), S(472), S(110), S(34)); done.Click += (o, e) => Close(); Controls.Add(done);
            Fill();
        }

        int S(float v) { return (int)Math.Round(v * k); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); MainForm.DarkFrame(Handle, rows.Handle); }

        void Edit(CustomDevice d)
        {
            using (var f = new DeviceForm(d, k, Font))
            {
                f.ShowDialog(this);
                try { if (f.Removed) main.PutCustom(d, true); else if (f.Result != null) main.PutCustom(f.Result, false); else return; Fill(); } catch (Exception ex) { devices.Text = "Failed: " + ex.Message; }
            }
        }

        public void Fill()
        {
            MainForm.Clear(rows); int y = S(8);
            foreach (var z in main.Zones)
            {
                var zone = z; rows.Controls.Add(new Label { Text = z.Name + "  (" + z.Size + ")", UseMnemonic = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Bounds = new Rectangle(S(12), y, S(320), S(30)) });
                var pick = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Theme.Pick, ForeColor = Theme.Text, Bounds = new Rectangle(S(340), y + S(2), S(160), S(28)), MaxDropDownItems = 13, AccessibleName = "Part for " + z.Name };
                pick.Items.AddRange(Parts.All); pick.SelectedItem = z.Part; pick.SelectedIndexChanged += (o, e) => { zone.Set.Part = (string)pick.SelectedItem; var c = main.Custom.Find(x => "custom/" + x.Id == zone.Key); if (c != null) c.Part = zone.Set.Part; }; rows.Controls.Add(pick);
                if (z.IsCustom) { var edit = new FlatBtn { Text = "Edit", Bounds = new Rectangle(S(562), y, S(50), S(30)), AccessibleName = "Edit " + z.Name }; edit.Click += (o, e) => BeginInvoke((Action)(() => Edit(main.Custom.Find(c => "custom/" + c.Id == zone.Key)))); rows.Controls.Add(edit); }
                var flash = new FlatBtn { Text = "Flash", Bounds = new Rectangle(S(508), y, S(z.IsCustom ? 50 : 104), S(30)), AccessibleName = "Flash " + z.Name }; flash.Click += (o, e) => { string bad = main.Flash(zone); if (bad != null) devices.Text = bad; }; rows.Controls.Add(flash);
                y += S(38);
            }
            devices.Text = main.DeviceInfo();
        }
    }

    // Add or edit a device that is not detected automatically.
    public class DeviceForm : Form
    {
        public CustomDevice Result; public bool Removed; readonly CustomDevice dev; readonly float k; readonly List<Control> usb = new List<Control>(), cmd = new List<Control>();
        public TextBox DeviceName = new TextBox(), Program = new TextBox(), Arguments = new TextBox(), Packets = new TextBox(); public ComboBox Kind = new ComboBox(), Part = new ComboBox(), Port = new ComboBox(), Report = new ComboBox();
        readonly NumericUpDown lights = new NumericUpDown(); readonly Label status = new Label();

        public DeviceForm(CustomDevice old, float scale, Font font)
        {
            dev = old ?? new CustomDevice(); k = scale; Text = old == null ? "Add device" : "Edit device"; Font = font; BackColor = Theme.Back; ForeColor = Theme.Text; AutoScaleMode = AutoScaleMode.None; ShowInTaskbar = MinimizeBox = MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent; ClientSize = new Size(S(600), S(500));
            Field(null, "Name", DeviceName, 0); Field(null, "Part", Part, 1); Field(null, "How to control it", Kind, 2);
            Pick(Part, Parts.All); Part.Items.Remove(Parts.None); Part.Items.Remove(Parts.Unassigned); Pick(Kind, new[] { "Run a command", "Send a USB packet" });
            Field(cmd, "Program", Program, 3); Field(cmd, "Arguments", Arguments, 4); var browse = new FlatBtn { Text = "Browse", Bounds = new Rectangle(S(500), S(18 + 3 * 40), S(80), S(28)) }; Program.Width = S(320); cmd.Add(browse); Controls.Add(browse);
            browse.Click += (o, e) => { using (var d = new OpenFileDialog { Filter = "Programs|*.exe;*.cmd;*.bat|All files|*.*" }) if (d.ShowDialog(this) == DialogResult.OK) Program.Text = d.FileName; };
            Help(cmd, "The command runs whenever the color changes, at most twice a second. These are replaced in the arguments:\n{r} {g} {b} = 0 to 255,  {hex} = for example FF8000", 5);
            Field(usb, "USB device", Port, 3); Field(usb, "Report type", Report, 4); Field(usb, "Number of lights", lights, 5); Field(usb, "Packets (hex)", Packets, 6); Pick(Report, new[] { "Output", "Feature" }); Port.DropDownStyle = ComboBoxStyle.DropDownList; Dark(Port);
            lights.Minimum = 1; lights.Maximum = 1024; lights.Width = S(80); Packets.Multiline = true; Packets.Height = S(66); Packets.ScrollBars = ScrollBars.Vertical;
            Help(usb, "One packet per line, starting with the report ID. RR GG BB = the color, LEDS = every light. Example: 00 10 01 RR GG BB. Only send packets you know are right for this device: a wrong one can change its settings.", 8.3f);
            foreach (var u in UsbPort.List()) Port.Items.Add(u); if (dev.Usb != "" && !Has(dev.Usb)) Port.Items.Add(new UsbInfo { Id = dev.Usb, Name = "Not plugged in  [" + dev.Usb + "]" });
            foreach (UsbInfo u in Port.Items) if (u.Id == dev.Usb) Port.SelectedItem = u;
            DeviceName.Text = dev.Name; Program.Text = dev.Program; Arguments.Text = dev.Arguments; Packets.Text = dev.Packets.Replace("\r", "").Replace("\n", "\r\n"); lights.Value = dev.Lights; Part.SelectedItem = dev.Part; if (Part.SelectedIndex < 0) Part.SelectedItem = "Other lights"; Report.SelectedIndex = dev.Feature ? 1 : 0;
            Kind.SelectedIndexChanged += (o, e) => Swap(); Kind.SelectedIndex = dev.IsUsb ? 1 : 0; Swap();
            status.ForeColor = Theme.Muted; status.SetBounds(S(20), S(418), S(560), S(24)); status.AutoEllipsis = true; Controls.Add(status);
            Btn("Test in red", 20, 110, () => Test()); if (old != null) Btn("Remove", 140, 90, () => { Removed = true; Close(); });
            Btn("Cancel", 390, 90, Close); Btn("Save", 490, 90, () => { var d = Gather(); string bad = d.Problem(); if (bad != null) { status.Text = bad; return; } Result = d; Close(); });
        }

        int S(float v) { return (int)Math.Round(v * k); }
        bool Has(string id) { foreach (UsbInfo u in Port.Items) if (u.Id == id) return true; return false; }
        void Dark(Control c) { c.BackColor = Theme.Pick; c.ForeColor = Theme.Text; if (c is ComboBox) ((ComboBox)c).FlatStyle = FlatStyle.Flat; if (c is TextBox) ((TextBox)c).BorderStyle = BorderStyle.FixedSingle; }
        void Pick(ComboBox c, string[] all) { c.DropDownStyle = ComboBoxStyle.DropDownList; c.MaxDropDownItems = 14; c.Items.AddRange(all); }
        void Btn(string t, int x, int w, Action a) { var b = new FlatBtn { Text = t, Bounds = new Rectangle(S(x), S(450), S(w), S(34)) }; b.Click += (o, e) => a(); Controls.Add(b); }
        void Field(List<Control> group, string t, Control c, float row)
        {
            var l = new Label { Text = t, Bounds = new Rectangle(S(20), S(21 + row * 40), S(140), S(26)) }; c.SetBounds(S(170), S(18 + row * 40), S(410), S(28)); c.AccessibleName = t; Dark(c); Controls.Add(l); Controls.Add(c);
            if (group != null) { group.Add(l); group.Add(c); }
        }
        void Help(List<Control> group, string t, float row) { var l = new Label { Text = t, ForeColor = Theme.Muted, UseMnemonic = false, Bounds = new Rectangle(S(20), S(18 + row * 40), S(560), S(64)) }; Controls.Add(l); group.Add(l); }
        void Swap() { foreach (var c in usb) c.Visible = Kind.SelectedIndex == 1; foreach (var c in cmd) c.Visible = Kind.SelectedIndex != 1; }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); MainForm.DarkFrame(Handle, Packets.Handle); }

        public CustomDevice Gather()
        {
            bool u = Kind.SelectedIndex == 1; var port = Port.SelectedItem as UsbInfo;
            return new CustomDevice { Id = dev.Id, Name = DeviceName.Text.Trim(), Part = (string)Part.SelectedItem, IsUsb = u, Program = Program.Text, Arguments = Arguments.Text, Usb = port == null ? "" : port.Id, Feature = Report.SelectedIndex == 1, Packets = Packets.Text, Lights = u ? (int)lights.Value : 1 };
        }

        void Test()
        {
            var d = Gather(); string bad = d.Problem(); if (bad != null) { status.Text = bad; return; }
            try { Remote.Once(() => new CustomLink(d), new List<Zone> { d.ToZone() }, z => Color.Red); status.Text = "Sent red. Did the device change?"; } catch (Exception ex) { status.Text = "Failed: " + ex.Message; }
        }
    }
}
