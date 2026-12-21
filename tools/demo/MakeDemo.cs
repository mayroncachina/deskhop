// Renders docs/demo.gif: a short, scripted animation of Deskhop in use.
// It draws the monitors and the apps popup with the same code the app uses (MonitorArt, AppsPopup),
// on a mock desktop, so the README always shows the real look.
// Build and run with tools\make-demo.ps1.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;

static class DemoMaker
{
    const int W = 1040, H = 460, Fps = 20;
    const float Scale = 1.5f;

    static int S(float v) { return (int)Math.Round(v * Scale); }

    [STAThread]
    static int Main(string[] args)
    {
        // README is in English: make the shared UI text (class T) pick English.
        Thread.CurrentThread.CurrentUICulture = new CultureInfo("en-US");
        string outPath = args.Length > 0 ? args[0] : "demo.gif";
        var scene = new Scene();
        var frames = new List<Bitmap>();
        int total = (int)(Script.Length * Fps);
        for (int i = 0; i < total; i++) frames.Add(scene.Render(i / (float)Fps));
        Gif.Write(outPath, frames, 100 / Fps);
        Console.WriteLine("Saved " + outPath + " (" + frames.Count + " frames, " + new FileInfo(outPath).Length / 1024 + " KB)");
        return 0;
    }

    // ---------- the script: what happens when ----------
    static class Script
    {
        public const float Length = 11.0f;

        // cursor keyframes: time, x, y
        public static readonly float[][] Cursor =
        {
            new float[] { 0.0f, 520, 200 },
            new float[] { 0.8f, 520, 200 },
            new float[] { 1.8f, 0, 0 },     // -> monitor 2 (filled in at runtime)
            new float[] { 4.9f, 0, 0 },     // stays
            new float[] { 5.6f, 0, 0 },     // -> calculator title bar
            new float[] { 5.9f, 0, 0 },     // press
            new float[] { 7.0f, 0, 0 },     // dragged onto monitor 3
            new float[] { 9.0f, 0, 0 },     // stays (Alt+3)
            new float[] { 9.6f, 0, 0 },     // -> monitor 3 hover
            new float[] { 11.0f, 0, 0 },
        };
    }

    class Win
    {
        public string Title, Exe; public RectangleF Rect; public string Kind;
        public Win(string title, string exe, RectangleF r, string kind) { Title = title; Exe = exe; Rect = r; Kind = kind; }
    }

    class Scene
    {
        // dark mode with Windows' default accent (its light shade, used on dark backgrounds)
        readonly Theme dark = Theme.Build(false, Color.FromArgb(76, 194, 255));
        readonly Font numberFont = new Font("Segoe UI Variable Small Semibol", S(11), GraphicsUnit.Pixel);
        readonly Font titleFont = new Font("Segoe UI Variable Small", S(8), GraphicsUnit.Pixel);
        readonly Font clockFont = new Font("Segoe UI Variable Small", S(8), GraphicsUnit.Pixel);
        readonly Font glyphFont = new Font("Segoe Fluent Icons", S(10), GraphicsUnit.Pixel);
        readonly Font keyFont = new Font("Segoe UI Variable Text Semibold", S(12), GraphicsUnit.Pixel);
        readonly AppsPopup popup = new AppsPopup(Scale);

        const string Explorer = @"C:\Windows\explorer.exe";
        const string Notepad = @"C:\Windows\System32\notepad.exe";
        const string Calc = @"C:\Windows\System32\calc.exe";
        static readonly string Edge = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) + @"\Microsoft\Edge\Application\msedge.exe";

        readonly int taskbarH = S(48);
        readonly List<Rectangle> cells = new List<Rectangle>();
        Rectangle bar;
        readonly Win explorer, notepad, edge, calc;
        readonly PointF calcGrab;

        public Scene()
        {
            // bar: 3 desktops + "+", like the app lays it out
            int sw = (int)Math.Round(MonitorArt.ScreenW * Scale);
            int x = S(2);
            for (int i = 0; i < 4; i++) { cells.Add(new Rectangle(x, 0, sw + S(14), S(MonitorArt.BarH))); x += sw + S(14); }
            int barW = x + S(2), barH = S(MonitorArt.BarH);
            int trayLeft = W - S(84) - S(3 * 32) - S(8);
            bar = new Rectangle(trayLeft - barW, H - taskbarH + (taskbarH - barH) / 2, barW, barH);

            explorer = new Win("File Explorer", Explorer, new RectangleF(S(24), S(22), S(330), S(200)), "explorer");
            notepad = new Win("Notepad", Notepad, new RectangleF(S(300), S(60), S(300), S(170)), "notepad");
            edge = new Win("Microsoft Edge", Edge, new RectangleF(S(36), S(16), S(400), S(215)), "browser");
            calc = new Win("Calculator", Calc, new RectangleF(S(458), S(34), S(170), S(214)), "calc");
            calcGrab = new PointF(calc.Rect.X + S(70), calc.Rect.Y + S(12));

            // cursor targets
            Script.Cursor[2][1] = CellCenter(1).X; Script.Cursor[2][2] = CellCenter(1).Y;
            Script.Cursor[3][1] = CellCenter(1).X; Script.Cursor[3][2] = CellCenter(1).Y;
            Script.Cursor[4][1] = calcGrab.X; Script.Cursor[4][2] = calcGrab.Y;
            Script.Cursor[5][1] = calcGrab.X; Script.Cursor[5][2] = calcGrab.Y;
            Script.Cursor[6][1] = CellCenter(2).X; Script.Cursor[6][2] = CellCenter(2).Y;
            Script.Cursor[7][1] = CellCenter(2).X; Script.Cursor[7][2] = CellCenter(2).Y;
            Script.Cursor[8][1] = CellCenter(2).X + 1; Script.Cursor[8][2] = CellCenter(2).Y;
            Script.Cursor[9][1] = CellCenter(2).X + 1; Script.Cursor[9][2] = CellCenter(2).Y;
        }

        PointF CellCenter(int i)
        {
            var c = cells[i];
            return new PointF(bar.X + c.X + c.Width / 2f, bar.Y + c.Height / 2f);
        }

        // ---------- state at time t ----------
        PointF CursorAt(float t)
        {
            var k = Script.Cursor;
            for (int i = 0; i < k.Length - 1; i++)
                if (t >= k[i][0] && t <= k[i + 1][0])
                {
                    float u = (t - k[i][0]) / Math.Max(0.0001f, k[i + 1][0] - k[i][0]);
                    u = Ease(u);
                    return new PointF(k[i][1] + (k[i + 1][1] - k[i][1]) * u, k[i][2] + (k[i + 1][2] - k[i][2]) * u);
                }
            var last = k[k.Length - 1];
            return new PointF(last[1], last[2]);
        }

        static float Ease(float u) { u = Math.Max(0, Math.Min(1, u)); return u < 0.5f ? 4 * u * u * u : 1 - (float)Math.Pow(-2 * u + 2, 3) / 2; }

        public Bitmap Render(float t)
        {
            var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;

                // which desktop is shown, and the slide between desktops
                int from = 0, to = 0; float slide = 0;
                if (t < 3.5f) { from = to = 0; }
                else if (t < 4.1f) { from = 0; to = 1; slide = Ease((t - 3.5f) / 0.6f); }
                else if (t < 8.6f) { from = to = 1; }
                else if (t < 9.2f) { from = 1; to = 2; slide = Ease((t - 8.6f) / 0.6f); }
                else { from = to = 2; }

                bool calcMoved = t >= 7.15f;
                bool dragging = t >= 5.9f && t < 7.15f;

                // wallpaper
                using (var b = new SolidBrush(Color.FromArgb(24, 33, 48))) g.FillRectangle(b, 0, 0, W, H);
                using (var b = new SolidBrush(Color.FromArgb(31, 44, 64))) g.FillEllipse(b, W * 0.45f, -H * 0.6f, W * 0.9f, H * 1.4f);

                // desktops sliding: old one leaves to the left, new one comes from the right
                if (from == to) DrawDesktop(g, from, 0, calcMoved, dragging, t);
                else
                {
                    DrawDesktop(g, from, -slide * W, calcMoved, false, t);
                    DrawDesktop(g, to, (1 - slide) * W, calcMoved, false, t);
                }

                var cur = CursorAt(t);
                DrawTaskbar(g);

                // The window being dragged follows the cursor. Windows would slide it under the taskbar;
                // here it stays on top (under the monitors) so the drop is easy to follow.
                // It also shrinks toward the cursor as it nears the bar, as if going into the monitor.
                if (dragging)
                {
                    float p = Ease((t - 5.9f) / (7.0f - 5.9f));
                    float sc = 1f - 0.7f * p;
                    DrawWindowScaled(g, calc, cur, sc, 1f - 0.2f * p);
                }

                // bar state
                int current = (t < 3.5f) ? 0 : (t < 8.6f ? 1 : 2);
                int hover = -1, drop = -1;
                if (t >= 1.8f && t < 3.4f) hover = 1;
                if (dragging && Hit(cur) == 2) drop = 2;
                if (t >= 9.6f) hover = 2;
                bool[] lit = { true, true, calcMoved };

                var barImg = new Bitmap(bar.Width, bar.Height, PixelFormat.Format32bppArgb);
                using (var bg = Graphics.FromImage(barImg))
                {
                    bg.SmoothingMode = SmoothingMode.AntiAlias;
                    bg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    bg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    for (int i = 0; i < cells.Count; i++)
                    {
                        if (i == hover) MonitorArt.DrawHover(bg, cells[i], dark, Scale);
                        MonitorState st = i == 3 ? MonitorState.Plus
                            : i == current ? MonitorState.Current
                            : i == drop ? MonitorState.Drop
                            : lit[i] ? MonitorState.Lit : MonitorState.Dark;
                        MonitorArt.Draw(bg, cells[i], (float)Math.Round(MonitorArt.ScreenW * Scale), i == 3 ? "+" : (i + 1).ToString(), st, dark, Scale, numberFont);
                    }
                }
                g.DrawImage(barImg, bar.X, bar.Y);
                barImg.Dispose();

                // apps popup, 300 ms after the hover starts (like the app)
                if (t >= 2.1f && t < 3.4f) DrawPopup(g, 1, new List<Win> { edge, calc });
                if (t >= 9.9f) DrawPopup(g, 2, new List<Win> { calc });

                // keyboard shortcut caption
                if (t >= 7.8f && t < 9.0f)
                {
                    float a = Math.Min(1, (t - 7.8f) / 0.15f) * Math.Min(1, (9.0f - t) / 0.2f);
                    DrawKeys(g, new[] { "Alt", "3" }, a);
                }

                // click feedback
                if (t >= 3.3f && t < 3.6f) DrawClick(g, CellCenter(1), (t - 3.3f) / 0.3f);
                if (t >= 5.75f && t < 6.05f) DrawClick(g, calcGrab, (t - 5.75f) / 0.3f);

                DrawCursor(g, cur);
            }
            return bmp;
        }

        int Hit(PointF p)
        {
            for (int i = 0; i < cells.Count; i++)
            {
                var c = cells[i];
                if (new RectangleF(bar.X + c.X, bar.Y + c.Y, c.Width, c.Height).Contains(p)) return i;
            }
            return -1;
        }

        void DrawDesktop(Graphics g, int d, float dx, bool calcMoved, bool dragging, float t)
        {
            var list = new List<Win>();
            if (d == 0) { list.Add(explorer); list.Add(notepad); }
            if (d == 1) { list.Add(edge); if (!calcMoved && !dragging) list.Add(calc); }
            if (d == 2 && calcMoved) list.Add(calc);
            foreach (var w in list)
            {
                var r = w.Rect; r.Offset(dx, 0);
                DrawWindow(g, w, r, 1f);
            }
        }

        Bitmap calcImage;

        // Draws a window shrunk by `sc` around the grab point, which stays under the cursor.
        void DrawWindowScaled(Graphics g, Win w, PointF cursor, float sc, float opacity)
        {
            int m = S(12); // room for the shadow
            var r = w.Rect;
            if (calcImage == null)
            {
                calcImage = new Bitmap((int)r.Width + 2 * m, (int)r.Height + 2 * m, PixelFormat.Format32bppArgb);
                using (var ig = Graphics.FromImage(calcImage))
                {
                    ig.SmoothingMode = SmoothingMode.AntiAlias;
                    ig.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    DrawWindow(ig, w, new RectangleF(m, m, r.Width, r.Height), 1f);
                }
            }
            float gx = calcGrab.X - r.X + m, gy = calcGrab.Y - r.Y + m;
            var dest = new RectangleF(cursor.X - gx * sc, cursor.Y - gy * sc, calcImage.Width * sc, calcImage.Height * sc);
            var cm = new ColorMatrix { Matrix33 = opacity };
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(cm);
                g.DrawImage(calcImage, Rectangle.Round(dest), 0, 0, calcImage.Width, calcImage.Height, GraphicsUnit.Pixel, ia);
            }
        }

        // ---------- mock windows (Windows 11 dark style) ----------
        void DrawWindow(Graphics g, Win w, RectangleF r, float alpha)
        {
            int rad = S(5);
            // shadow
            for (int i = 1; i <= 6; i++)
                using (var p = AppsPopup.RoundedRectF(new RectangleF(r.X - i, r.Y - i + S(3), r.Width + 2 * i, r.Height + 2 * i), rad + i))
                using (var b = new SolidBrush(Color.FromArgb(12, 0, 0, 0))) g.FillPath(b, p);

            var body = Color.FromArgb(32, 32, 32);
            var chrome = Color.FromArgb(43, 43, 43);
            var line = Color.FromArgb(58, 58, 58);
            var soft = Color.FromArgb(70, 70, 70);
            using (var p = AppsPopup.RoundedRectF(r, rad))
            {
                using (var b = new SolidBrush(body)) g.FillPath(b, p);
                var old = g.Clip; g.SetClip(p, CombineMode.Intersect);

                float th = S(22);
                using (var b = new SolidBrush(chrome)) g.FillRectangle(b, r.X, r.Y, r.Width, th);
                var icon = Apps.IconFor(w.Exe, S(16));
                if (icon != null) g.DrawImage(icon, r.X + S(8), r.Y + (th - S(11)) / 2, S(11), S(11));
                TextRenderer.DrawText(g, w.Title, titleFont, new Rectangle((int)(r.X + S(24)), (int)r.Y, (int)(r.Width - S(90)), (int)th),
                    Color.FromArgb(230, 230, 230), TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                // caption buttons
                string[] caps = { "\uE921", "\uE922", "\uE8BB" };
                using (var cf = new Font("Segoe Fluent Icons", S(6), GraphicsUnit.Pixel))
                    for (int i = 0; i < 3; i++)
                        TextRenderer.DrawText(g, caps[i], cf, new Rectangle((int)(r.Right - S(30) * (3 - i)), (int)r.Y, S(30), (int)th),
                            Color.FromArgb(200, 200, 200), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                float y = r.Y + th;
                using (var lb = new SolidBrush(line))
                using (var sb = new SolidBrush(soft))
                {
                    if (w.Kind == "explorer")
                    {
                        g.FillRectangle(lb, r.X, y, S(80), r.Height);
                        for (int i = 0; i < 5; i++) g.FillRectangle(sb, r.X + S(10), y + S(12) + i * S(16), S(50), S(5));
                        for (int i = 0; i < 6; i++)
                        {
                            using (var fb = new SolidBrush(Color.FromArgb(232, 183, 66))) g.FillRectangle(fb, r.X + S(94), y + S(12) + i * S(22), S(12), S(9));
                            g.FillRectangle(sb, r.X + S(114), y + S(14) + i * S(22), S(90 + (i * 23) % 60), S(5));
                        }
                    }
                    else if (w.Kind == "notepad")
                    {
                        for (int i = 0; i < 7; i++) g.FillRectangle(sb, r.X + S(12), y + S(12) + i * S(16), S(120 + (i * 47) % 140), S(5));
                    }
                    else if (w.Kind == "browser")
                    {
                        using (var ab = new SolidBrush(Color.FromArgb(50, 50, 50)))
                        using (var ap = AppsPopup.RoundedRectF(new RectangleF(r.X + S(10), y + S(6), r.Width - S(20), S(14)), S(7)))
                            g.FillPath(ab, ap);
                        using (var hb = new SolidBrush(Color.FromArgb(48, 84, 130)))
                            g.FillRectangle(hb, r.X + S(10), y + S(30), r.Width - S(20), S(56));
                        for (int i = 0; i < 4; i++) g.FillRectangle(sb, r.X + S(10), y + S(98) + i * S(16), S(200 + (i * 61) % 150), S(5));
                    }
                    else if (w.Kind == "calc")
                    {
                        TextRenderer.DrawText(g, "1,024", new Font("Segoe UI Variable Display Semib", S(24), GraphicsUnit.Pixel),
                            new Rectangle((int)r.X, (int)(y + S(6)), (int)(r.Width - S(12)), S(36)), Color.White,
                            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        float kw = (r.Width - S(10)) / 4f, kh = S(26);
                        for (int row = 0; row < 5; row++)
                            for (int col = 0; col < 4; col++)
                            {
                                var kr = new RectangleF(r.X + S(5) + col * kw + S(1), y + S(48) + row * (kh + S(2)), kw - S(2), kh);
                                bool eq = row == 4 && col == 3;
                                using (var kb = new SolidBrush(eq ? Color.FromArgb(76, 194, 255) : Color.FromArgb(row == 0 || col == 3 ? 50 : 59, row == 0 || col == 3 ? 50 : 59, row == 0 || col == 3 ? 50 : 59)))
                                using (var kp = AppsPopup.RoundedRectF(kr, S(3)))
                                    g.FillPath(kb, kp);
                            }
                    }
                }
                g.Clip = old;
                using (var pen = new Pen(Color.FromArgb(70, 70, 70))) g.DrawPath(pen, p);
            }
        }

        void DrawTaskbar(Graphics g)
        {
            int top = H - taskbarH;
            using (var b = new SolidBrush(Color.FromArgb(242, 28, 30, 36))) g.FillRectangle(b, 0, top, W, taskbarH);
            using (var p = new Pen(Color.FromArgb(50, 255, 255, 255))) g.DrawLine(p, 0, top, W, top);

            // pinned apps, left aligned
            string[] pinned = { Explorer, Edge, Notepad, Calc };
            for (int i = 0; i < pinned.Length; i++)
            {
                var icon = Apps.IconFor(pinned[i], S(24));
                int x = S(12) + i * S(40);
                if (icon != null) g.DrawImage(icon, x + S(8), top + (taskbarH - S(24)) / 2, S(24), S(24));
            }

            // tray: chevron, wifi, volume, then the clock
            string[] glyphs = { "\uE70E", "\uE701", "\uE767" };
            int gx = W - S(84) - S(3 * 32);
            for (int i = 0; i < glyphs.Length; i++)
                TextRenderer.DrawText(g, glyphs[i], glyphFont, new Rectangle(gx + i * S(32), top, S(32), taskbarH), Color.FromArgb(235, 235, 235),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            var clock = new Rectangle(W - S(84), top + S(9), S(76), S(15));
            TextRenderer.DrawText(g, "10:24", clockFont, clock, Color.FromArgb(235, 235, 235), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            clock.Offset(0, S(15));
            TextRenderer.DrawText(g, "3/14/2027", clockFont, clock, Color.FromArgb(235, 235, 235), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        void DrawPopup(Graphics g, int desktop, List<Win> wins)
        {
            var apps = new List<AppEntry>();
            foreach (var w in wins) apps.Add(new AppEntry { Name = Apps.NameFor(w.Exe, w.Title), Icon = Apps.IconFor(w.Exe, S(32)), Count = 1 });
            popup.SetContent(dark, T.Desktop(desktop + 1), "Alt+" + (desktop + 1), apps, T.EmptyDesktop);

            var c = CellCenter(desktop);
            int x = (int)(c.X - popup.Width / 2f);
            x = Math.Max(S(8), Math.Min(x, W - popup.Width - S(8)));
            int y = bar.Y - popup.Height - S(10);
            var r = new Rectangle(x, y, popup.Width, popup.Height);

            using (var img = new Bitmap(popup.Width, popup.Height, PixelFormat.Format32bppArgb))
            {
                using (var pg = Graphics.FromImage(img))
                {
                    // grayscale anti-aliasing: ClearType's colored fringes would show up in the GIF
                    pg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    popup.Render(pg);
                }
                int rad = S(8);
                for (int i = 1; i <= 8; i++)
                    using (var p = AppsPopup.RoundedRect(new Rectangle(r.X - i, r.Y - i + S(4), r.Width + 2 * i, r.Height + 2 * i), rad + i))
                    using (var b = new SolidBrush(Color.FromArgb(10, 0, 0, 0))) g.FillPath(b, p);
                using (var p = AppsPopup.RoundedRect(r, rad))
                {
                    var old = g.Clip; g.SetClip(p, CombineMode.Intersect);
                    g.DrawImage(img, r.X, r.Y);
                    g.Clip = old;
                    using (var pen = new Pen(dark.PopBorder)) g.DrawPath(pen, p);
                }
            }
        }

        void DrawKeys(Graphics g, string[] keys, float alpha)
        {
            int a = (int)(alpha * 255);
            int kh = S(30), gap = S(8), plusW = S(14);
            var widths = new List<int>();
            int total = 0;
            foreach (var k in keys) { int w = Math.Max(kh, TextRenderer.MeasureText(k, keyFont).Width + S(14)); widths.Add(w); total += w; }
            total += (keys.Length - 1) * (plusW + gap * 2);
            int x = (W - total) / 2, y = H - taskbarH - kh - S(26);
            for (int i = 0; i < keys.Length; i++)
            {
                var r = new Rectangle(x, y, widths[i], kh);
                using (var p = AppsPopup.RoundedRect(new Rectangle(r.X, r.Y + S(2), r.Width, r.Height), S(6)))
                using (var b = new SolidBrush(Color.FromArgb(a * 160 / 255, 0, 0, 0))) g.FillPath(b, p);
                using (var p = AppsPopup.RoundedRect(r, S(6)))
                {
                    using (var b = new SolidBrush(Color.FromArgb(a, 52, 52, 52))) g.FillPath(b, p);
                    using (var pen = new Pen(Color.FromArgb(a, 90, 90, 90))) g.DrawPath(pen, p);
                }
                using (var tb = new SolidBrush(Color.FromArgb(a, 255, 255, 255)))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(keys[i], keyFont, tb, r, sf);
                x += widths[i];
                if (i < keys.Length - 1)
                {
                    using (var tb = new SolidBrush(Color.FromArgb(a, 200, 200, 200)))
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString("+", keyFont, tb, new Rectangle(x + gap, y, plusW, kh), sf);
                    x += plusW + gap * 2;
                }
            }
        }

        void DrawClick(Graphics g, PointF p, float u)
        {
            float rad = S(6) + u * S(14);
            int a = (int)((1 - u) * 160);
            using (var pen = new Pen(Color.FromArgb(a, 255, 255, 255), S(1.5f)))
                g.DrawEllipse(pen, p.X - rad, p.Y - rad, rad * 2, rad * 2);
        }

        // the standard Windows arrow pointer
        void DrawCursor(Graphics g, PointF p)
        {
            float k = Scale * 1.05f;
            float[,] pts = { { 0, 0 }, { 0, 17 }, { 4.2f, 13.2f }, { 7, 19.5f }, { 9.6f, 18.4f }, { 6.9f, 12.3f }, { 12.3f, 12.3f } };
            var path = new GraphicsPath();
            var arr = new PointF[pts.GetLength(0)];
            for (int i = 0; i < arr.Length; i++) arr[i] = new PointF(p.X + pts[i, 0] * k, p.Y + pts[i, 1] * k);
            path.AddPolygon(arr);
            using (var sh = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
            {
                var m = new Matrix(); m.Translate(S(1), S(1.5f));
                var shadow = (GraphicsPath)path.Clone(); shadow.Transform(m);
                g.FillPath(sh, shadow);
            }
            g.FillPath(Brushes.White, path);
            using (var pen = new Pen(Color.Black, 1.2f * Scale) { LineJoin = LineJoin.Round }) g.DrawPath(pen, path);
        }
    }

    // ---------- GIF writer: one global palette (median cut), frame differencing, LZW ----------
    static class Gif
    {
        public static void Write(string path, List<Bitmap> frames, int delayCs)
        {
            // pixels as 5-5-5 keys
            int w = frames[0].Width, h = frames[0].Height;
            var keys = new List<ushort[]>();
            var hist = new int[32768];
            var sums = new long[32768, 3];
            foreach (var f in frames)
            {
                var k = new ushort[w * h];
                var data = f.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                var px = new byte[data.Stride * h];
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0, px, 0, px.Length);
                f.UnlockBits(data);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int o = y * data.Stride + x * 4;
                        int b = px[o], g = px[o + 1], r = px[o + 2];
                        int key = ((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3);
                        k[y * w + x] = (ushort)key;
                        hist[key]++; sums[key, 0] += r; sums[key, 1] += g; sums[key, 2] += b;
                    }
                keys.Add(k);
            }

            Color[] palette = MedianCut(hist, sums, 255);
            var map = new byte[32768];
            for (int key = 0; key < 32768; key++)
            {
                if (hist[key] == 0) continue;
                int r = (int)(sums[key, 0] / hist[key]), g = (int)(sums[key, 1] / hist[key]), b = (int)(sums[key, 2] / hist[key]);
                int best = 0, bestD = int.MaxValue;
                for (int i = 0; i < palette.Length; i++)
                {
                    int dr = r - palette[i].R, dg = g - palette[i].G, db = b - palette[i].B;
                    int d = dr * dr * 3 + dg * dg * 4 + db * db * 2;
                    if (d < bestD) { bestD = d; best = i; }
                }
                map[key] = (byte)best;
            }
            const byte Transparent = 255;

            using (var fs = new FileStream(path, FileMode.Create))
            using (var bw = new BinaryWriter(fs))
            {
                bw.Write(new[] { (byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'9', (byte)'a' });
                bw.Write((ushort)w); bw.Write((ushort)h);
                bw.Write((byte)0xF7); bw.Write((byte)0); bw.Write((byte)0); // global table, 256 entries
                for (int i = 0; i < 256; i++)
                {
                    var c = i < palette.Length ? palette[i] : Color.Black;
                    bw.Write(c.R); bw.Write(c.G); bw.Write(c.B);
                }
                // loop forever
                bw.Write((byte)0x21); bw.Write((byte)0xFF); bw.Write((byte)11);
                bw.Write(System.Text.Encoding.ASCII.GetBytes("NETSCAPE2.0"));
                bw.Write((byte)3); bw.Write((byte)1); bw.Write((ushort)0); bw.Write((byte)0);

                byte[] prev = null;
                var pending = new List<KeyValuePair<Rectangle, byte[]>>();
                var delays = new List<int>();
                for (int fi = 0; fi < frames.Count; fi++)
                {
                    var idx = new byte[w * h];
                    var k = keys[fi];
                    for (int i = 0; i < idx.Length; i++) idx[i] = map[k[i]];

                    Rectangle rect;
                    if (prev == null) rect = new Rectangle(0, 0, w, h);
                    else
                    {
                        int x0 = w, y0 = h, x1 = -1, y1 = -1;
                        for (int y = 0; y < h; y++)
                            for (int x = 0; x < w; x++)
                                if (idx[y * w + x] != prev[y * w + x]) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
                        if (x1 < 0) { delays[delays.Count - 1] += delayCs; continue; } // identical: just hold the last frame longer
                        rect = new Rectangle(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
                    }
                    var sub = new byte[rect.Width * rect.Height];
                    for (int y = 0; y < rect.Height; y++)
                        for (int x = 0; x < rect.Width; x++)
                        {
                            int o = (rect.Y + y) * w + rect.X + x;
                            sub[y * rect.Width + x] = (prev != null && idx[o] == prev[o]) ? Transparent : idx[o];
                        }
                    pending.Add(new KeyValuePair<Rectangle, byte[]>(rect, sub));
                    delays.Add(delayCs);
                    prev = idx;
                }

                for (int i = 0; i < pending.Count; i++)
                {
                    var rect = pending[i].Key;
                    // graphic control: disposal 1 (keep), transparent index on
                    bw.Write((byte)0x21); bw.Write((byte)0xF9); bw.Write((byte)4);
                    bw.Write((byte)((1 << 2) | 1)); bw.Write((ushort)delays[i]); bw.Write(Transparent); bw.Write((byte)0);
                    bw.Write((byte)0x2C);
                    bw.Write((ushort)rect.X); bw.Write((ushort)rect.Y); bw.Write((ushort)rect.Width); bw.Write((ushort)rect.Height);
                    bw.Write((byte)0);
                    Lzw(bw, pending[i].Value);
                }
                bw.Write((byte)0x3B);
            }
        }

        class Box { public List<int> Keys; }

        static Color[] MedianCut(int[] hist, long[,] sums, int count)
        {
            var all = new List<int>();
            for (int k = 0; k < 32768; k++) if (hist[k] > 0) all.Add(k);
            var boxes = new List<Box> { new Box { Keys = all } };
            while (boxes.Count < count)
            {
                // split the box with the most pixels times its widest range
                Box best = null; long bestScore = -1; int bestAxis = 0;
                foreach (var b in boxes)
                {
                    if (b.Keys.Count < 2) continue;
                    int[] mn = { 31, 31, 31 }, mx = { 0, 0, 0 }; long n = 0;
                    foreach (var k in b.Keys)
                    {
                        int[] c = { k >> 10, (k >> 5) & 31, k & 31 };
                        for (int a = 0; a < 3; a++) { if (c[a] < mn[a]) mn[a] = c[a]; if (c[a] > mx[a]) mx[a] = c[a]; }
                        n += hist[k];
                    }
                    int axis = 0; int range = -1;
                    for (int a = 0; a < 3; a++) if (mx[a] - mn[a] > range) { range = mx[a] - mn[a]; axis = a; }
                    if (range == 0) continue;
                    long score = (long)Math.Sqrt(n) * range;
                    if (score > bestScore) { bestScore = score; best = b; bestAxis = axis; }
                }
                if (best == null) break;
                int ax = bestAxis;
                best.Keys.Sort((p, q) => Comp(p, ax).CompareTo(Comp(q, ax)));
                long half = 0, tot = 0;
                foreach (var k in best.Keys) tot += hist[k];
                int split = 0;
                for (; split < best.Keys.Count - 1; split++) { half += hist[best.Keys[split]]; if (half * 2 >= tot) break; }
                var right = best.Keys.GetRange(split + 1, best.Keys.Count - split - 1);
                best.Keys = best.Keys.GetRange(0, split + 1);
                boxes.Add(new Box { Keys = right });
            }
            var pal = new Color[boxes.Count];
            for (int i = 0; i < boxes.Count; i++)
            {
                long n = 0, r = 0, g = 0, b = 0;
                foreach (var k in boxes[i].Keys) { n += hist[k]; r += sums[k, 0]; g += sums[k, 1]; b += sums[k, 2]; }
                pal[i] = n == 0 ? Color.Black : Color.FromArgb((int)(r / n), (int)(g / n), (int)(b / n));
            }
            return pal;
        }

        static int Comp(int k, int axis) { return axis == 0 ? k >> 10 : axis == 1 ? (k >> 5) & 31 : k & 31; }

        static void Lzw(BinaryWriter bw, byte[] data)
        {
            const int minCode = 8;
            bw.Write((byte)minCode);
            int clear = 1 << minCode, eoi = clear + 1;
            var dict = new Dictionary<int, int>();
            int next = eoi + 1, size = minCode + 1;
            var outBytes = new List<byte>();
            int bitBuf = 0, bitCount = 0;
            Action<int> emit = code =>
            {
                bitBuf |= code << bitCount; bitCount += size;
                while (bitCount >= 8) { outBytes.Add((byte)(bitBuf & 0xFF)); bitBuf >>= 8; bitCount -= 8; }
            };
            emit(clear);
            int prefix = data[0];
            for (int i = 1; i < data.Length; i++)
            {
                int c = data[i];
                int key = (prefix << 8) | c;
                int code;
                if (dict.TryGetValue(key, out code)) { prefix = code; continue; }
                emit(prefix);
                if (next < 4096)
                {
                    dict[key] = next++;
                    if (next > (1 << size) && size < 12) size++;
                }
                else
                {
                    emit(clear);
                    dict.Clear(); next = eoi + 1; size = minCode + 1;
                }
                prefix = c;
            }
            emit(prefix);
            emit(eoi);
            if (bitCount > 0) outBytes.Add((byte)(bitBuf & 0xFF));
            for (int i = 0; i < outBytes.Count; i += 255)
            {
                int n = Math.Min(255, outBytes.Count - i);
                bw.Write((byte)n);
                bw.Write(outBytes.GetRange(i, n).ToArray());
            }
            bw.Write((byte)0);
        }
    }
}
