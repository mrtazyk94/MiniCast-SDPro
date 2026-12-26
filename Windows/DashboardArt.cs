using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

// One layout definition serves the editor hit targets, local preview and LCD frames.
internal static class DashboardArt
{
    public static Rectangle[] Areas(int style)
    {
        var a = new Rectangle[6];
        switch (style)
        {
            case 1: // tiles
                for (int i = 0; i < 6; ++i)
                    a[i] = new Rectangle(5 + (i % 2) * 118, 5 + (i / 2) * 78, 112, 74);
                break;
            case 2: // focus
                a[0] = new Rectangle(5, 5, 230, 98);
                a[1] = new Rectangle(5, 108, 112, 60);
                a[2] = new Rectangle(123, 108, 112, 60);
                for (int i = 3; i < 6; ++i)
                    a[i] = new Rectangle(5 + (i - 3) * 78, 173, 74, 62);
                break;
            case 3: // orbit
                for (int i = 0; i < 6; ++i)
                    a[i] = new Rectangle(3 + (i % 3) * 78, 4 + (i / 3) * 118, 78, 114);
                break;
            case 4: // game
                a[0] = new Rectangle(6, 5, 228, 71);
                for (int i = 1; i <= 2; ++i)
                    a[i] = new Rectangle(6 + (i - 1) * 117, 81, 111, 59);
                for (int i = 3; i < 6; ++i)
                    a[i] = new Rectangle(6, 144 + (i - 3) * 31, 228, 30);
                break;
            default: // pulse
                a[0] = new Rectangle(5, 2, 230, 37);
                a[1] = new Rectangle(5, 40, 114, 63);
                a[2] = new Rectangle(121, 40, 114, 63);
                for (int i = 3; i < 6; ++i)
                    a[i] = new Rectangle(5, 104 + (i - 3) * 44, 230, 44);
                break;
        }
        return a;
    }

    static Color Rgb(int hex) { return Color.FromArgb(hex | unchecked((int)0xff000000)); }
    static Color Mix(Color a, Color b, int percent)
    {
        return Color.FromArgb(a.R + (b.R - a.R) * percent / 100,
            a.G + (b.G - a.G) * percent / 100, a.B + (b.B - a.B) * percent / 100);
    }

    static double Linear(byte c)
    {
        return c < 11 ? c / 3294.6 : Math.Pow((c / 255.0 + .055) / 1.055, 2.4);
    }

    static double Luma(Color c)
    {
        return .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B);
    }

    static Color Ink(Color surface) { return Luma(surface) < .179 ? Color.White : Color.Black; }

    // Preserve the user's hue, lifting near-black labels on dark screens (and vice versa).
    static Color Accent(Color surface, Color chosen)
    {
        double baseLevel = Luma(surface) + .05;
        Color ink = Ink(surface);
        for (int i = 0; i < 100; i += 5)
        {
            Color c = Mix(chosen, ink, i);
            double level = Luma(c) + .05;
            if (Math.Max(level, baseLevel) / Math.Min(level, baseLevel) >= 4.4) return c;
        }
        return ink;
    }

    public static Bitmap Render(DeskDesign design, Dictionary<string,object> values, DateTime local)
    {
        var bmp = new Bitmap(240, 240, PixelFormat.Format32bppArgb);
        try
        {
            using (var g = Graphics.FromImage(bmp))
            {
                Color bg = Rgb(design.Background);
                g.Clear(bg);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                Rectangle[] a = Areas(design.Style);
                // Keep the temperature attached to the first GPU load reading.
                // A dedicated GPU temperature slot takes precedence over this inset.
                int gpuInset = Array.IndexOf(design.Keys, "gpuTemp") < 0
                    ? Array.IndexOf(design.Keys, "gpu") : -1;
                for (int i = 0; i < 6; ++i)
                {
                    string key = design.Keys[i];
                    if (key == "off") continue;
                    var value = DeskMetrics.Read(key, values, local);
                    GraphicsState restore = g.Save();
                    g.TranslateTransform(a[i].Left, a[i].Top);
                    g.SetClip(new Rectangle(Point.Empty, a[i].Size));
                    var cell = new Cell(g, a[i].Width, a[i].Height, bg, Rgb(design.Colors[i]), value, design.TintValues);
                    var heat = i == gpuInset ? DeskMetrics.Read("gpuTemp", values, local) : null;
                    string degrees = heat != null && heat.Value != "—" ? heat.Value + heat.Unit : null;
                    switch (design.Style)
                    {
                        case 1: cell.Tile(key, degrees); break;
                        case 2: cell.Focus(i, degrees); break;
                        case 3: cell.Orbit(degrees); break;
                        case 4: cell.Game(i, key, local, degrees); break;
                        default: cell.Pulse(i, degrees); break;
                    }
                    g.Restore(restore);
                }
            }
            return bmp;
        }
        catch { bmp.Dispose(); throw; }
    }

    sealed class Cell
    {
        readonly Graphics g;
        readonly int w, h;
        readonly Color bg, raw, ink, accent;
        readonly bool tint;
        readonly DeskReading v;
        readonly float level;

        public Cell(Graphics graphics, int width, int height, Color background, Color chosen, DeskReading reading, bool tintValues)
        {
            g = graphics; w = width; h = height;
            bg = background; raw = chosen;
            ink = Ink(bg); accent = Accent(bg, raw);
            v = reading;
            tint = tintValues;
            level = v.Fraction >= 0 ? (float)Math.Min(1, v.Fraction) : -1;
        }

        // Each run is fitted to its own safe width, even for HH:mm:ss in a small gauge.
        void Text(string text, Color color, int size, int x, int centerY, int width,
                  StringAlignment align = StringAlignment.Center)
        {
            using (var format = StringFormat.GenericTypographic)
            using (var brush = new SolidBrush(color))
            {
                format.Alignment = align;
                format.LineAlignment = StringAlignment.Center;
                format.FormatFlags |= StringFormatFlags.NoWrap;
                while (true)
                {
                    using (var font = new Font("Segoe UI", size, FontStyle.Bold, GraphicsUnit.Pixel))
                    {
                        float natural = g.MeasureString(text, font, 1000, format).Width;
                        if (size > 7 && natural > width)
                        {
                            size = Math.Max(7, (int)(size * width / natural));
                            continue;
                        }
                        g.DrawString(text, font, brush, x, centerY - 1, format);
                        break;
                    }
                }
            }
        }

        void Round(Color color, float x, float y, float width, float height, float radius)
        {
            if (width <= 0 || height <= 0) return;
            float d = Math.Min(Math.Min(width, height), radius * 2);
            using (var p = new GraphicsPath())
            using (var brush = new SolidBrush(color))
            {
                p.AddArc(x, y, d, d, 180, 90);
                p.AddArc(x + width - d, y, d, d, 270, 90);
                p.AddArc(x + width - d, y + height - d, d, d, 0, 90);
                p.AddArc(x, y + height - d, d, d, 90, 90);
                p.CloseFigure();
                g.FillPath(brush, p);
            }
        }

        void Track(int x, int y, int height, Color surface, Color fill)
        {
            if (level < 0) return;
            int size = w - x * 2;
            Round(Mix(surface, Ink(surface), 19), x, y, size, height, height / 2f);
            // Subpixel widths can round to zero inside GDI+ AddArc.
            if (level > 0) Round(fill, x, y, Math.Max(1f, size * level), height, height / 2f);
        }

        string Heading(string degrees)
        {
            return degrees == null ? v.Label : v.Label + " " + degrees;
        }

        public void Pulse(int slot, string degrees)
        {
            Color rule = Mix(bg, ink, 19);
            if (slot == 0)
            {
                string title = v.Unit.Length == 0 && v.Value.Contains(":") ? UiLang.T("МІЙ ПК") : Heading(degrees);
                Text(v.Value + v.Unit, accent, 28, 6, 16, 121, StringAlignment.Near);
                Text(title, ink, 13, w - 6, 18, 62, StringAlignment.Far);
                using (var p = new Pen(accent, 2) { LineJoin = LineJoin.Round })
                    g.DrawLines(p, new Point[] { new Point(135,18), new Point(140,18), new Point(143,10),
                        new Point(147,25), new Point(151,15), new Point(154,18), new Point(158,18) });
                using (var p = new Pen(rule)) g.DrawLine(p, 7, 36, w - 7, 36);
            }
            else if (slot < 3)
            {
                Text(Heading(degrees), accent, 15, w / 2, 12, w - 8);
                Text(v.Value + v.Unit, tint ? accent : ink, 34, w / 2, 38, w - 10);
                using (var p = new Pen(rule)) g.DrawLine(p, 7, h - 2, w - 7, h - 2);
            }
            else
            {
                int y = level < 0 ? 22 : 14;
                Text(Heading(degrees), accent, 17, 7, y, 105, StringAlignment.Near);
                Text(v.Value + v.Unit, tint ? accent : ink, 23, w - 7, y - 1, 117, StringAlignment.Far);
                Track(7, 29, 7, bg, accent);
            }
        }

        public void Tile(string key, string degrees)
        {
            Color card = Mix(Mix(bg, ink, 6), raw, 11);
            Color label = Accent(card, raw);
            Round(card, 0, 0, w - 1, h - 1, 12);
            Text(Heading(degrees), label, 14, 9, 15, w - 41, StringAlignment.Near);
            using (var p = new Pen(label, 2.6f))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                if (level >= 0)
                {
                    using (var t = new Pen(Mix(card, label, 34), 2.6f))
                        g.DrawEllipse(t, w - 26, 8, 13, 13);
                    // Very short sweeps can degenerate in GDI+ with round end caps.
                    if (level > 0) g.DrawArc(p, w - 26, 8, 13, 13, -90, Math.Max(1f, 360 * level));
                }
                else if (v.Value != "—" && (key == "netIn" || key == "netOut"))
                {
                    int x = w - 20, center = 14, sign = key == "netIn" ? 1 : -1;
                    p.Width = 2;
                    g.DrawLine(p, x, center - 6 * sign, x, center + 6 * sign);
                    g.DrawLines(p, new Point[] { new Point(x - 5, center + sign),
                        new Point(x, center + 6 * sign), new Point(x + 5, center + sign) });
                }
                else if (key == "date")
                {
                    p.Width = 1.5f;
                    g.DrawRectangle(p, w - 26, 9, 13, 12);
                    g.DrawLine(p, w - 26, 13, w - 13, 13);
                    g.DrawLine(p, w - 23, 7, w - 23, 10);
                    g.DrawLine(p, w - 16, 7, w - 16, 10);
                }
                else if (key == "fps" && v.Value != "—")
                {
                    p.Width = 1.5f;
                    g.DrawRectangle(p, w - 27, 9, 13, 9);
                    g.DrawLines(p, new Point[]{ new Point(w - 24,21),
                        new Point(w - 11,21), new Point(w - 11,12) });
                }
                else if (key == "ramTotal" && v.Value != "—")
                {
                    p.Width = 1.5f;
                    g.DrawRectangle(p, w - 27, 10, 16, 9);
                    for (int i = w - 24; i < w - 12; i += 5) g.DrawLine(p, i, 14, i, 16);
                }
                else
                {
                    p.Width = 1.6f;
                    g.DrawEllipse(p, w - 26, 8, 13, 13);
                    if (v.Value != "—" && (key == "time" || key == "uptime"))
                        g.DrawLines(p, new Point[]{new Point(w - 20,11),new Point(w - 20,15),new Point(w - 17,17)});
                    else g.DrawLine(p, w - 22, 15, w - 17, 15);
                }
            }
            Text(v.Value + v.Unit, tint ? label : Ink(card), 32, w / 2, 45, w - 14);
        }

        public void Focus(int slot, string degrees)
        {
            if (slot == 0)
            {
                Color face = tint ? Mix(bg, raw, 11) : raw == bg ? accent : raw;
                Color fg = Ink(face);
                Round(face, 0, 0, w - 1, h - 1, 15);
                Text(Heading(degrees), fg, 16, w / 2, 16, w - 22);
                Text(v.Value + v.Unit, tint ? Accent(face,raw) : fg, 56, w / 2, level < 0 ? 58 : 53, w - 20);
                Track(15, 85, 5, face, fg);
            }
            else
            {
                bool small = slot > 2;
                Text(Heading(degrees), Mix(bg, ink, 79), small ? 13 : 15, w / 2, 10, w - 5);
                Text(v.Value + v.Unit, accent, small ? 24 : 28, w / 2, 35, w - 5);
                Track(5, h - 6, 4, bg, accent);
            }
        }

        public void Orbit(string degrees)
        {
            const int x = 5, y = 14, size = 67;
            using (var p = new Pen(Mix(bg, ink, 19), 6))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                if (level < 0)
                {
                    p.Color = accent;
                    p.Width = 2;
                    p.DashPattern = new float[] { 1, 3 };
                    g.DrawEllipse(p, x, y, size, size);
                }
                else
                {
                    g.DrawArc(p, x, y, size, size, 130, 280);
                    p.Color = accent;
                    if (level > 0) g.DrawArc(p, x, y, size, size, 130, Math.Max(1f, 280 * level));
                }
            }
            int divider = v.Value.LastIndexOf(':');
            string main = divider > 0 ? v.Value.Substring(0, divider) : v.Value;
            string unit = divider > 0 ? v.Value.Substring(divider + 1) + UiLang.T(" с") : v.Unit;
            Text(main, tint ? accent : ink, 25, w / 2, unit.Length > 0 ? 41 : 48, 57);
            if (unit.Length > 0) Text(unit, accent, 14, w / 2, 63, 38);
            Text(Heading(degrees), accent, 14, w / 2, 95, w - 6);
        }

        // Racing stripes double as compact meters for bounded readings. Leave
        // unbounded values (including FPS) numeric rather than imply a limit.
        void Stripes(float x, float y, float span, int height, int count, float slant,
                     Color baseColor, Color color, float progress)
        {
            float step = (span - slant) / count;
            for (int i = 0; i < count; ++i)
            {
                float fill = Math.Min(1f, Math.Max(0f, progress * count - i));
                float left = x + i * step, right = left + step - 2;
                using (var paint = new SolidBrush(Mix(baseColor, color, (int)Math.Round(100 * fill))))
                    g.FillPolygon(paint, new PointF[] { new PointF(left, y + height),
                        new PointF(left + slant, y), new PointF(right + slant, y),
                        new PointF(right, y + height) });
            }
        }

        public void Game(int slot, string key, DateTime local, string temperature)
        {
            string reading = v.Value + v.Unit;
            string title = Heading(temperature);
            if (slot == 0)
            {
                Color panel = Mix(bg, accent, 13);
                Color front = tint ? Mix(bg, accent, 6) : accent;
                using (var dark = new SolidBrush(panel))
                    g.FillPolygon(dark, new Point[] { new Point(123, 0), new Point(w, 0),
                        new Point(w, h-13), new Point(w-13, h), new Point(123, h) });
                using (var light = new SolidBrush(front))
                    g.FillPolygon(light, new Point[] { new Point(0, 12), new Point(12, 0),
                        new Point(154, 0), new Point(131, h), new Point(0, h) });
                Text(reading, tint ? Accent(front, raw) : Ink(front), 74, 70, 35, 121);
                Color label = Accent(panel, raw);
                // Place the clock inside the top reading's existing hit area.
                // The tapered panel is widest under the label.
                Text(title, label, 26, 188, key == "time" ? 35 : 22, 69);
                if (key != "time")
                    Text(local.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
                        Ink(panel), 17, 183, 49, 75);
            }
            else if (slot <= 2)
            {
                Color panel = Mix(bg, accent, 10);
                using (var brush = new SolidBrush(panel))
                    g.FillPolygon(brush, new Point[] { new Point(0, 0), new Point(w, 0),
                        new Point(w, h-9), new Point(w-9, h), new Point(0, h) });
                Color label = Accent(panel, raw);
                using (var bar = new SolidBrush(label)) g.FillRectangle(bar, 0, 0, 3, h);
                Text(title, label, 14, 56, 11, 95);
                Text(reading, tint ? label : Ink(panel), 33, 56, 36, 97);
            }
            else
            {
                bool meter = level >= 0;
                int nameWidth = temperature != null ? 99 : meter ? (v.Label.Length <= 3 ? 41 : 72) : 92;
                int numberWidth = meter ? (reading.Length <= 4 ? 56 : 84) : 123;
                Text(v.Label, accent, 17, 2, 15, nameWidth, StringAlignment.Near);
                if (temperature != null)
                    Text(temperature, tint ? accent : ink, 19, 46, 15, 53, StringAlignment.Near);
                if (meter)
                    Stripes(nameWidth + 5, 8, w - numberWidth - nameWidth - 9, 14,
                        numberWidth + nameWidth <= 101 ? 14 : 8, 5, Mix(bg, accent, 21), accent, level);
                Text(reading, tint ? accent : ink, 21, w - 1, 15, numberWidth, StringAlignment.Far);
            }
        }
    }
}
