// Voltlings for Windows: a battery hero in the taskbar tray.
//
// One small program with no installer. It needs only the .NET Framework that
// ships with Windows 10 and 11. The artwork is drawn by the same code as the
// browser extension and stored as pictures inside the program (see tools/make-assets.mjs).
//
//   Voltlings.exe                    run normally
//   Voltlings.exe --render-test DIR  draw test pictures into DIR and quit (used by the build)
//   Voltlings.exe --demo             run with the card pinned open (used by the build's screenshot)
//   Voltlings.exe --taskbar-info F   write what the taskbar contains into file F and quit (for troubleshooting)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Voltlings
{
    internal sealed class Hero
    {
        public int Index;
        public string Id, Name, Power, Pack;
        public Color Stage, Signature;
    }

    internal struct Battery
    {
        public float Level;      // 0..1
        public bool Plugged;     // on mains power
        public bool HasBattery;  // false on a desktop PC
        public int SecondsLeft;  // -1 when Windows does not know
    }

    // ------------------------------------------------------------------ saved choices

    internal sealed class Settings
    {
        public string Hero = "citro";
        public string Palette = "auto";
        public bool Widget = true;
        public string WidgetSize = "m";
        public int WidgetX = int.MinValue;
        public int WidgetY = int.MinValue;
        public bool Cover = true;          // sit on top of the Windows battery icon
        public bool CoverLocked;           // only used when the spot was chosen by hand
        public int CoverX = int.MinValue;
        public int CoverY = int.MinValue;
        public bool FirstRun;

        private static string Folder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Voltlings"); }
        }

        public static string FileIn(string name)
        {
            return Path.Combine(Folder, name);
        }

        public static Settings Load()
        {
            Settings s = new Settings();
            string path = FileIn("settings.txt");
            if (!File.Exists(path))
            {
                s.FirstRun = true;
                return s;
            }
            try
            {
                foreach (string line in File.ReadAllLines(path))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string value = line.Substring(eq + 1).Trim();
                    int number;
                    switch (key)
                    {
                        case "hero": s.Hero = value; break;
                        case "palette": s.Palette = value; break;
                        case "widget": s.Widget = value == "1"; break;
                        case "widgetSize": s.WidgetSize = value; break;
                        case "widgetX": if (int.TryParse(value, out number)) s.WidgetX = number; break;
                        case "widgetY": if (int.TryParse(value, out number)) s.WidgetY = number; break;
                        case "cover": s.Cover = value == "1"; break;
                        case "coverLocked": s.CoverLocked = value == "1"; break;
                        case "coverX": if (int.TryParse(value, out number)) s.CoverX = number; break;
                        case "coverY": if (int.TryParse(value, out number)) s.CoverY = number; break;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write(ex);
            }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllLines(FileIn("settings.txt"), new[]
                {
                    "hero=" + Hero,
                    "palette=" + Palette,
                    "widget=" + (Widget ? "1" : "0"),
                    "widgetSize=" + WidgetSize,
                    "widgetX=" + WidgetX.ToString(CultureInfo.InvariantCulture),
                    "widgetY=" + WidgetY.ToString(CultureInfo.InvariantCulture),
                    "cover=" + (Cover ? "1" : "0"),
                    "coverLocked=" + (CoverLocked ? "1" : "0"),
                    "coverX=" + CoverX.ToString(CultureInfo.InvariantCulture),
                    "coverY=" + CoverY.ToString(CultureInfo.InvariantCulture),
                });
                FirstRun = false;
            }
            catch (Exception ex)
            {
                Log.Write(ex);
            }
        }
    }

    internal static class Log
    {
        public static void Write(Exception ex)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Settings.FileIn("error.log")));
                File.AppendAllText(Settings.FileIn("error.log"), DateTime.Now.ToString("s") + " " + ex + Environment.NewLine);
            }
            catch
            {
                // nothing sensible left to do
            }
        }
    }

    // "Start with Windows" is one value under the current user's Run key. Nothing else is written to the registry.
    internal static class Startup
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    return key != null && key.GetValue("Voltlings") != null;
                }
            }
            catch
            {
                return false;
            }
        }

        public static void Set(bool on)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (key == null) return;
                    if (on) key.SetValue("Voltlings", "\"" + Application.ExecutablePath + "\"");
                    else key.DeleteValue("Voltlings", false);
                }
            }
            catch (Exception ex)
            {
                Log.Write(ex);
            }
        }
    }

    // ------------------------------------------------------------------ battery

    internal static class Power
    {
        public static Battery Read()
        {
            PowerStatus status = SystemInformation.PowerStatus;
            float percent = status.BatteryLifePercent;
            Battery b = new Battery();
            b.HasBattery = (status.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0 && percent >= 0f && percent <= 1f;
            b.Level = b.HasBattery ? percent : 1f;
            b.Plugged = !b.HasBattery || status.PowerLineStatus == PowerLineStatus.Online;
            b.SecondsLeft = status.BatteryLifeRemaining;
            return b;
        }
    }

    internal static class Words
    {
        public static int Percent(Battery b)
        {
            return (int)Math.Round(Math.Max(0f, Math.Min(1f, b.Level)) * 100f);
        }

        public static string Duration(int seconds)
        {
            int mins = Math.Max(1, (int)Math.Round(seconds / 60.0));
            if (mins < 60) return mins + " min";
            int h = mins / 60, m = mins % 60;
            return m > 0 ? h + " h " + m + " min" : h + " h";
        }

        public static string Headline(Hero hero, Battery b)
        {
            if (b.Plugged) return hero.Name + (Percent(b) >= 100 ? " is fully charged." : " is powering up.");
            if (b.Level <= 0.1f) return hero.Name + " is nearly out.";
            if (b.Level <= 0.2f) return hero.Name + " is getting nervous.";
            if (b.Level >= 0.8f) return hero.Name + " is fired up.";
            return hero.Name + " is cruising.";
        }

        public static string Detail(Battery b)
        {
            if (!b.HasBattery) return "No battery found, so this shows 100%.";
            if (b.Plugged) return Percent(b) >= 100 ? "Plugged in." : "Plugged in and charging.";
            bool low = b.Level <= 0.2f;
            if (b.SecondsLeft > 0) return "About " + Duration(b.SecondsLeft) + " left." + (low ? " Plug in soon." : "");
            return low ? "Plug in soon." : "Running on battery.";
        }

        // Shown when the mouse rests on the tray icon. Windows allows 63 characters.
        public static string Tooltip(Hero hero, Battery b)
        {
            string text = hero.Name + ": " + Percent(b) + "%";
            if (b.Plugged) text += ", plugged in";
            else if (b.SecondsLeft > 0) text += ", about " + Duration(b.SecondsLeft) + " left";
            return text.Length > 63 ? text.Substring(0, 63) : text;
        }
    }

    // ------------------------------------------------------------------ built-in pictures

    internal static class Assets
    {
        public const int FaceCell = 64;
        public const int BodyCell = 200;

        public static readonly List<Hero> Heroes = new List<Hero>();

        // spacing numbers for the digits, read from digits.txt (drawing units)
        public static float GlyphCellW = 35f, GlyphCellH = 30f, GlyphOriginX = 3f, GlyphBaselineY = 25f, GlyphPx = 4f;
        public static float Tracking = 0.6f, BaselineOffset = 10.7f;

        private static Bitmap faces;
        private static Bitmap digits;
        private static string bodyId;
        private static Bitmap bodySheet;
        private static readonly Dictionary<char, float> advances = new Dictionary<char, float>();
        private static readonly Dictionary<char, int> glyphColumn = new Dictionary<char, int>();

        private static Stream Open(string name)
        {
            Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
            if (s == null) throw new FileNotFoundException("Missing built-in file: " + name);
            return s;
        }

        private static Bitmap LoadBitmap(string name)
        {
            using (Stream s = Open(name))
            using (Bitmap raw = new Bitmap(s))
            {
                // Copy it, so the picture does not depend on the stream staying open.
                Bitmap copy = new Bitmap(raw.Width, raw.Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(copy))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.DrawImage(raw, new Rectangle(0, 0, raw.Width, raw.Height), 0, 0, raw.Width, raw.Height, GraphicsUnit.Pixel);
                }
                return copy;
            }
        }

        private static float Number(string s)
        {
            return float.Parse(s, CultureInfo.InvariantCulture);
        }

        public static void Load()
        {
            if (faces != null) return;
            faces = LoadBitmap("faces.png");
            digits = LoadBitmap("digits.png");

            using (StreamReader reader = new StreamReader(Open("heroes.txt"), Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    string[] p = line.Split('|');
                    if (p.Length < 6) continue;
                    Hero h = new Hero();
                    h.Index = Heroes.Count;
                    h.Id = p[0];
                    h.Name = p[1];
                    h.Power = p[2];
                    h.Pack = p[3];
                    h.Stage = ColorTranslator.FromHtml(p[4]);
                    h.Signature = ColorTranslator.FromHtml(p[5]);
                    Heroes.Add(h);
                }
            }

            using (StreamReader reader = new StreamReader(Open("digits.txt"), Encoding.UTF8))
            {
                string line;
                int column = 0;
                while ((line = reader.ReadLine()) != null)
                {
                    string[] p = line.Split(' ');
                    if (p.Length < 2) continue;
                    if (p[0] == "cell" && p.Length >= 6)
                    {
                        GlyphCellW = Number(p[1]);
                        GlyphCellH = Number(p[2]);
                        GlyphOriginX = Number(p[3]);
                        GlyphBaselineY = Number(p[4]);
                        GlyphPx = Number(p[5]);
                    }
                    else if (p[0] == "tracking") Tracking = Number(p[1]);
                    else if (p[0] == "baseline") BaselineOffset = Number(p[1]);
                    else if (p[0].Length == 1)
                    {
                        advances[p[0][0]] = Number(p[1]);
                        glyphColumn[p[0][0]] = column++;
                    }
                }
            }

            if (Heroes.Count == 0) throw new InvalidDataException("No heroes found.");
        }

        public static Hero Find(string id)
        {
            foreach (Hero h in Heroes)
            {
                if (h.Id == id) return h;
            }
            return Heroes[0];
        }

        // The caller disposes the returned pictures.
        public static Bitmap Face(Hero hero, int frame)
        {
            return faces.Clone(new Rectangle(frame * FaceCell, hero.Index * FaceCell, FaceCell, FaceCell), PixelFormat.Format32bppArgb);
        }

        public static Bitmap Body(Hero hero, int frame)
        {
            if (bodyId != hero.Id)
            {
                // Only the current hero's sheet stays in memory.
                if (bodySheet != null) bodySheet.Dispose();
                bodySheet = LoadBitmap("body_" + hero.Id + ".png");
                bodyId = hero.Id;
            }
            return bodySheet.Clone(new Rectangle(frame * BodyCell, 0, BodyCell, BodyCell), PixelFormat.Format32bppArgb);
        }

        public static float Advance(char c)
        {
            float a;
            return advances.TryGetValue(c, out a) ? a : 0f;
        }

        public static Bitmap Glyph(char c)
        {
            int column;
            if (!glyphColumn.TryGetValue(c, out column)) return null;
            int w = (int)(GlyphCellW * GlyphPx), h = (int)(GlyphCellH * GlyphPx);
            return digits.Clone(new Rectangle(column * w, 0, w, h), PixelFormat.Format32bppArgb);
        }
    }

    // ------------------------------------------------------------------ drawing

    internal static class Painter
    {
        public const float SceneW = 248f, SceneH = 112f;

        public static readonly Color Ink = Color.FromArgb(0x1F, 0x1B, 0x2E);
        private static readonly Color Good = ColorTranslator.FromHtml("#2FBF71");
        private static readonly Color Warn = ColorTranslator.FromHtml("#FFB703");
        private static readonly Color Low = ColorTranslator.FromHtml("#E5383B");

        public static void Quality(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
        }

        // Which picture of the hero fits this battery state (see tools/make-assets.mjs).
        public static int FrameFor(Battery b)
        {
            if (b.Plugged) return 0;
            if (b.Level >= 0.8f) return 1;
            if (b.Level >= 0.5f) return 2;
            if (b.Level > 0.2f) return 3;
            if (b.Level > 0.1f) return 4;
            return 5;
        }

        // Low battery always turns red, whatever colour is picked.
        public static Color FillColor(Battery b, string palette, Hero hero)
        {
            if (!b.Plugged && b.Level <= 0.2f) return Low;
            switch (palette)
            {
                case "hero": return hero.Signature;
                case "mint": return ColorTranslator.FromHtml("#16C7A8");
                case "sky": return ColorTranslator.FromHtml("#3B9BFF");
                case "grape": return ColorTranslator.FromHtml("#8B5CF6");
                case "pink": return ColorTranslator.FromHtml("#FF5FA2");
                case "tangerine": return ColorTranslator.FromHtml("#FF8A1F");
            }
            return b.Plugged || b.Level > 0.5f ? Good : Warn;
        }

        public static GraphicsPath RoundRect(float x, float y, float w, float h, float r)
        {
            GraphicsPath path = new GraphicsPath();
            r = Math.Max(0f, Math.Min(r, Math.Min(w, h) / 2f));
            if (r < 0.05f)
            {
                path.AddRectangle(new RectangleF(x, y, w, h));
                return path;
            }
            float d = r * 2f;
            path.AddArc(x, y, d, d, 180f, 90f);
            path.AddArc(x + w - d, y, d, d, 270f, 90f);
            path.AddArc(x + w - d, y + h - d, d, d, 0f, 90f);
            path.AddArc(x, y + h - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        private static void Fill(Graphics g, Color color, float x, float y, float w, float h, float r)
        {
            using (GraphicsPath path = RoundRect(x, y, w, h, r))
            using (SolidBrush brush = new SolidBrush(color))
            {
                g.FillPath(brush, path);
            }
        }

        // Draw a whole picture into a rectangle, without soft edges from its neighbours.
        public static void Draw(Graphics g, Image image, float x, float y, float w, float h)
        {
            using (ImageAttributes attributes = new ImageAttributes())
            {
                attributes.SetWrapMode(WrapMode.TileFlipXY);
                PointF[] dest = { new PointF(x, y), new PointF(x + w, y), new PointF(x, y + h) };
                g.DrawImage(image, dest, new RectangleF(0, 0, image.Width, image.Height), GraphicsUnit.Pixel, attributes);
            }
        }

        // The tray icon: the hero's face with a level bar underneath.
        public static Bitmap TrayIcon(int size, Hero hero, Battery b, string palette)
        {
            Bitmap bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                Quality(g);
                g.Clear(Color.Transparent);
                using (Bitmap face = Assets.Face(hero, FrameFor(b)))
                {
                    Draw(g, face, 0, 0, size, size);
                }
                float k = size / 100f;
                g.ScaleTransform(k, k);
                Fill(g, Ink, 1, 74, 98, 25, 10);
                Fill(g, Color.White, 6, 79, 88, 15, 6);
                if (b.Level > 0.01f) Fill(g, FillColor(b, palette, hero), 6, 79, Math.Max(88f * b.Level, 9f), 15, 6);
            }
            return bitmap;
        }

        private static void Digits(Graphics g, string text, float cx, float cy, float scale)
        {
            float width = -Assets.Tracking;
            foreach (char c in text) width += Assets.Advance(c) + Assets.Tracking;
            float x = cx - width * scale / 2f;
            float baseline = cy + Assets.BaselineOffset * scale;
            foreach (char c in text)
            {
                using (Bitmap glyph = Assets.Glyph(c))
                {
                    if (glyph != null)
                    {
                        Draw(g, glyph, x - Assets.GlyphOriginX * scale, baseline - Assets.GlyphBaselineY * scale, Assets.GlyphCellW * scale, Assets.GlyphCellH * scale);
                    }
                }
                x += (Assets.Advance(c) + Assets.Tracking) * scale;
            }
        }

        // The small battery that sits on top of the Windows battery icon in the taskbar.
        // It is opaque, in the taskbar's own colour, so the Windows icon underneath is hidden.
        public static Bitmap TaskbarBadge(Size size, Hero hero, Battery b, string palette, Color background)
        {
            Bitmap bitmap = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height), PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                Quality(g);
                g.Clear(Color.FromArgb(255, background));
                float pad = Math.Max(2f, size.Height * 0.09f);

                if (size.Width >= size.Height * 1.7f)
                {
                    // wide enough: the face, then a battery with the number inside (drawn in a 246 x 100 box)
                    float k = Math.Min((size.Height - pad * 2f) / 100f, (size.Width - 4f) / 246f);
                    g.TranslateTransform((size.Width - 246f * k) / 2f, (size.Height - 100f * k) / 2f);
                    g.ScaleTransform(k, k);
                    using (Bitmap face = Assets.Face(hero, FrameFor(b)))
                    {
                        Draw(g, face, 0, 9, 100, 100);
                    }
                    Fill(g, Color.White, 106, 20, 128, 60, 18);
                    float level = Math.Max(0f, Math.Min(1f, b.Level));
                    float fill = 116f * level;
                    if (fill > 0.5f) Fill(g, FillColor(b, palette, hero), 112, 26, Math.Max(fill, 8f), 48, 13);
                    using (GraphicsPath outline = RoundRect(106, 20, 128, 60, 18))
                    using (Pen pen = new Pen(Ink, 5f))
                    {
                        g.DrawPath(pen, outline);
                    }
                    Fill(g, background.GetBrightness() < 0.5f ? Color.White : Ink, 236.5f, 39, 8, 22, 4);
                    Digits(g, Words.Percent(b) + "%", 170f, 50f, 1.16f);
                }
                else
                {
                    // narrow: just the face with its level bar
                    int side = (int)Math.Max(12f, Math.Min(size.Width, size.Height) - pad);
                    using (Bitmap icon = TrayIcon(side, hero, b, palette))
                    {
                        g.DrawImageUnscaled(icon, (size.Width - side) / 2, (size.Height - side) / 2);
                    }
                }
            }
            return bitmap;
        }

        // The taskbar's colour just beside a spot on the screen.
        public static Color SampleBeside(Rectangle spot)
        {
            try
            {
                using (Bitmap strip = new Bitmap(6, 2, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(strip))
                    {
                        g.CopyFromScreen(spot.Left - 8, spot.Top + 4, 0, 0, strip.Size);
                    }
                    int r = 0, gr = 0, bl = 0, n = 0;
                    for (int y = 0; y < strip.Height; y++)
                    {
                        for (int x = 0; x < strip.Width; x++)
                        {
                            Color c = strip.GetPixel(x, y);
                            r += c.R;
                            gr += c.G;
                            bl += c.B;
                            n++;
                        }
                    }
                    return Color.FromArgb(r / n, gr / n, bl / n);
                }
            }
            catch
            {
                return Color.FromArgb(32, 32, 32);
            }
        }

        // The hero beside a battery, as a sticker with a white edge. `k` is pixels per drawing unit.
        public static Bitmap Scene(Hero hero, Battery b, string palette, float k)
        {
            int width = (int)Math.Ceiling(SceneW * k), height = (int)Math.Ceiling(SceneH * k);
            Bitmap bitmap = new Bitmap(Math.Max(1, width), Math.Max(1, height), PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                Quality(g);
                g.Clear(Color.Transparent);
                g.ScaleTransform(k, k);

                // white edge behind the battery
                Fill(g, Color.White, 112 - 7.5f, 32 - 7.5f, 118 + 15f, 50 + 15f, 16 + 7.5f);
                Fill(g, Color.White, 231.5f - 5f, 47 - 5f, 8 + 10f, 20 + 10f, 3.5f + 5f);

                using (Bitmap body = Assets.Body(hero, FrameFor(b)))
                {
                    Draw(g, body, -2f, 0f, 112f, 112f);
                }

                // battery: white body, coloured fill, ink outline, small cap
                Fill(g, Color.White, 112, 32, 118, 50, 16);
                float level = Math.Max(0f, Math.Min(1f, b.Level));
                float fill = 106f * level;
                if (fill > 0.5f)
                {
                    float w = Math.Max(fill, 7f);
                    Fill(g, FillColor(b, palette, hero), 118, 38, w, 38, 11);
                    if (w > 16f) Fill(g, Color.FromArgb(102, 255, 255, 255), 122, 41.5f, w - 8f, 4.5f, 2.25f);
                }
                using (GraphicsPath outline = RoundRect(112, 32, 118, 50, 16))
                using (Pen pen = new Pen(Ink, 5f))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawPath(pen, outline);
                }
                Fill(g, Ink, 231.5f, 47, 8, 20, 3.5f);

                Digits(g, Words.Percent(b) + "%", 171f, 57f, 1f);
            }
            return bitmap;
        }

        private static Font MakeFont(string family, float pixels, FontStyle style)
        {
            return new Font(family, Math.Max(1f, pixels), style, GraphicsUnit.Pixel);
        }

        // The card that opens when the tray icon is clicked. Designed 300 x 296 and scaled to fit.
        public static void Card(Graphics g, Size size, Hero hero, Battery b, string palette)
        {
            Quality(g);
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(hero.Stage);
            float u = size.Width / 300f;

            // soft light behind the hero
            using (GraphicsPath spot = new GraphicsPath())
            {
                spot.AddEllipse(-10f * u, 40f * u, 320f * u, 230f * u);
                using (PathGradientBrush glow = new PathGradientBrush(spot))
                {
                    glow.CenterColor = Color.FromArgb(46, 255, 255, 255);
                    glow.SurroundColors = new[] { Color.FromArgb(0, 255, 255, 255) };
                    g.FillPath(glow, spot);
                }
            }

            using (Font nameFont = MakeFont("Segoe UI Black", 30f * u, FontStyle.Regular))
            using (Font powerFont = MakeFont("Segoe UI Semibold", 13.5f * u, FontStyle.Regular))
            using (Font headFont = MakeFont("Segoe UI", 15f * u, FontStyle.Bold))
            using (Font textFont = MakeFont("Segoe UI", 13f * u, FontStyle.Regular))
            using (Font hintFont = MakeFont("Segoe UI", 11.5f * u, FontStyle.Regular))
            using (SolidBrush white = new SolidBrush(Color.White))
            using (SolidBrush soft = new SolidBrush(Color.FromArgb(232, 255, 255, 255)))
            using (SolidBrush faint = new SolidBrush(Color.FromArgb(190, 255, 255, 255)))
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(82, Ink)))
            {
                float left = 18f * u;
                g.DrawString(hero.Name, nameFont, shadow, left, 15f * u);
                g.DrawString(hero.Name, nameFont, white, left, 12f * u);
                g.DrawString(hero.Power, powerFont, soft, left + 2f * u, 52f * u);

                float k = 262f * u / SceneW;
                using (Bitmap scene = Scene(hero, b, palette, k))
                {
                    g.DrawImageUnscaled(scene, (int)((size.Width - scene.Width) / 2f), (int)(84f * u));
                }

                g.DrawString(Words.Headline(hero, b), headFont, white, left, 210f * u);
                g.DrawString(Words.Detail(b), textFont, soft, left, 232f * u);
                g.DrawString("Right-click the hero in the taskbar for more.", hintFont, faint, left, 266f * u);
            }
        }
    }

    // ------------------------------------------------------------------ Windows calls

    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X, Y;
            public POINT(int x, int y) { X = x; Y = y; }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE
        {
            public int CX, CY;
            public SIZE(int cx, int cy) { CX = cx; CY = cy; }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION
        {
            public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [DllImport("user32.dll")]
        public static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleDC(IntPtr hDC);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr hObject);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern IntPtr GetDesktopWindow();

        [DllImport("user32.dll")]
        public static extern IntPtr GetShellWindow();

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder className, int maxCount);

        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hWnd, int index);

        [DllImport("user32.dll")]
        public static extern int SetWindowLong(IntPtr hWnd, int index, int value);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string className, string windowName);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

        public delegate void WinEventProc(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

        [DllImport("user32.dll")]
        public static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr module, WinEventProc callback, uint process, uint thread, uint flags);

        [DllImport("user32.dll")]
        public static extern bool UnhookWinEvent(IntPtr hook);
    }

    // ------------------------------------------------------------------ the Windows taskbar

    internal static class Taskbar
    {
        public static IntPtr Handle()
        {
            return Native.FindWindow("Shell_TrayWnd", null);
        }

        // Where the taskbar is, and whether it is actually showing (it may be set to hide itself).
        public static bool Showing(out Rectangle bounds)
        {
            bounds = Rectangle.Empty;
            IntPtr handle = Handle();
            if (handle == IntPtr.Zero || !Native.IsWindowVisible(handle)) return false;
            Native.RECT r;
            if (!Native.GetWindowRect(handle, out r)) return false;
            bounds = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            Rectangle seen = Rectangle.Intersect(bounds, Screen.FromHandle(handle).Bounds);
            return seen.Width >= 16 && seen.Height >= 16;
        }

        // Finds an icon in the taskbar by the start of its name, the way a screen reader would.
        // The Windows battery icon is called "Battery status: ...". Returns Rectangle.Empty if it is not there.
        public static Rectangle FindIcon(string nameStart)
        {
            try
            {
                IntPtr handle = Handle();
                if (handle == IntPtr.Zero) return Rectangle.Empty;
                System.Windows.Automation.AutomationElement root = System.Windows.Automation.AutomationElement.FromHandle(handle);
                System.Windows.Automation.AutomationElementCollection all =
                    root.FindAll(System.Windows.Automation.TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition);
                Rectangle best = Rectangle.Empty;
                foreach (System.Windows.Automation.AutomationElement element in all)
                {
                    string name;
                    System.Windows.Rect box;
                    try
                    {
                        name = element.Current.Name;
                        box = element.Current.BoundingRectangle;
                    }
                    catch
                    {
                        continue;
                    }
                    if (string.IsNullOrEmpty(name) || box.IsEmpty || double.IsInfinity(box.Width) || double.IsInfinity(box.Height)) continue;
                    if (!name.StartsWith(nameStart, StringComparison.OrdinalIgnoreCase)) continue;
                    Rectangle rect = new Rectangle((int)Math.Round(box.X), (int)Math.Round(box.Y), (int)Math.Round(box.Width), (int)Math.Round(box.Height));
                    if (rect.Width < 10 || rect.Height < 10) continue;
                    // the smallest match is the icon itself, not a group around it
                    if (best.IsEmpty || rect.Width * rect.Height < best.Width * best.Height) best = rect;
                }
                return best;
            }
            catch (Exception ex)
            {
                Log.Write(ex);
                return Rectangle.Empty;
            }
        }

        // Writes every named item in the taskbar to a text file. Useful when the battery icon is not found.
        public static void Dump(string path)
        {
            List<string> lines = new List<string>();
            try
            {
                Rectangle bounds;
                bool showing = Showing(out bounds);
                lines.Add("taskbar showing: " + showing + ", bounds: " + bounds);
                lines.Add("screen: " + Screen.PrimaryScreen.Bounds + ", working area: " + Screen.PrimaryScreen.WorkingArea);
                lines.Add("battery icon found at: " + FindIcon("Battery"));
                IntPtr handle = Handle();
                if (handle != IntPtr.Zero)
                {
                    System.Windows.Automation.AutomationElement root = System.Windows.Automation.AutomationElement.FromHandle(handle);
                    System.Windows.Automation.AutomationElementCollection all =
                        root.FindAll(System.Windows.Automation.TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition);
                    lines.Add("items: " + all.Count);
                    foreach (System.Windows.Automation.AutomationElement element in all)
                    {
                        try
                        {
                            System.Windows.Automation.AutomationElement.AutomationElementInformation info = element.Current;
                            lines.Add(info.ControlType.ProgrammaticName + " | name: " + info.Name + " | id: " + info.AutomationId + " | class: " + info.ClassName + " | box: " + info.BoundingRectangle);
                        }
                        catch (Exception ex)
                        {
                            lines.Add("(unreadable item: " + ex.Message + ")");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                lines.Add("error: " + ex);
            }
            File.WriteAllLines(path, lines.ToArray());
        }
    }

    // ------------------------------------------------------------------ floating battery

    // A borderless, always-on-top window whose shape is the sticker itself.
    // Drag it anywhere; right-click for the menu; double-click for the card.
    internal sealed class StickerWindow : Form
    {
        public event EventHandler Moved;
        public event EventHandler MenuRequested;
        public event EventHandler Opened;

        public StickerWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Text = "Voltlings floating battery";
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00080000; // layered: per-pixel transparency
                cp.ExStyle |= 0x00000080; // tool window: stays out of Alt+Tab
                cp.ExStyle |= 0x00000008; // topmost
                return cp;
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        public void SetBitmap(Bitmap bitmap)
        {
            if (Size != bitmap.Size) Size = bitmap.Size;
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero, oldBitmap = IntPtr.Zero;
            try
            {
                hBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
                oldBitmap = Native.SelectObject(memDc, hBitmap);
                Native.SIZE size = new Native.SIZE(bitmap.Width, bitmap.Height);
                Native.POINT source = new Native.POINT(0, 0);
                Native.POINT topLeft = new Native.POINT(Left, Top);
                Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION();
                blend.BlendOp = 0;             // AC_SRC_OVER
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = 1;         // AC_SRC_ALPHA
                Native.UpdateLayeredWindow(Handle, screenDc, ref topLeft, ref size, memDc, ref source, 0, ref blend, 2);
            }
            finally
            {
                Native.ReleaseDC(IntPtr.Zero, screenDc);
                if (hBitmap != IntPtr.Zero)
                {
                    Native.SelectObject(memDc, oldBitmap);
                    Native.DeleteObject(hBitmap);
                }
                Native.DeleteDC(memDc);
            }
        }

        // Let mouse clicks fall through to whatever is underneath (used when covering the Windows icon).
        public void SetClickThrough(bool on)
        {
            const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20;
            int style = Native.GetWindowLong(Handle, GWL_EXSTYLE);
            style = on ? (style | WS_EX_TRANSPARENT) : (style & ~WS_EX_TRANSPARENT);
            Native.SetWindowLong(Handle, GWL_EXSTYLE, style);
        }

        // Put the window back above every other always-on-top window, the taskbar included.
        public void Raise()
        {
            const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010, SWP_NOOWNERZORDER = 0x0200, SWP_NOSENDCHANGING = 0x0400;
            if (IsHandleCreated) Native.SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_NOSENDCHANGING);
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x0084, WM_NCLBUTTONDBLCLK = 0x00A3, WM_NCRBUTTONDOWN = 0x00A4, WM_NCRBUTTONUP = 0x00A5;
            const int WM_CONTEXTMENU = 0x007B, WM_EXITSIZEMOVE = 0x0232, HTCAPTION = 2;

            switch (m.Msg)
            {
                case WM_NCHITTEST:
                    m.Result = (IntPtr)HTCAPTION; // the whole sticker drags the window
                    return;
                case WM_NCRBUTTONDOWN:
                case WM_CONTEXTMENU:
                    return;
                case WM_NCRBUTTONUP:
                    if (MenuRequested != null) MenuRequested(this, EventArgs.Empty);
                    return;
                case WM_NCLBUTTONDBLCLK:
                    if (Opened != null) Opened(this, EventArgs.Empty);
                    return;
                case WM_EXITSIZEMOVE:
                    base.WndProc(ref m);
                    if (Moved != null) Moved(this, EventArgs.Empty);
                    return;
            }
            base.WndProc(ref m);
        }
    }

    // ------------------------------------------------------------------ card

    internal sealed class CardForm : Form
    {
        private Hero hero;
        private Battery battery;
        private string palette = "auto";

        public bool Pinned;
        public DateTime HiddenAt = DateTime.MinValue;

        public CardForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Text = "Voltlings";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00000080;     // tool window
                cp.ClassStyle |= 0x00020000;  // drop shadow
                return cp;
            }
        }

        public void SetState(Hero h, Battery b, string p)
        {
            hero = h;
            battery = b;
            palette = p;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (hero != null) Painter.Card(e.Graphics, ClientSize, hero, battery, palette);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (!Pinned) Dismiss();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!Pinned) Dismiss();
        }

        private void Dismiss()
        {
            if (!Visible) return;
            HiddenAt = DateTime.UtcNow;
            Hide();
        }
    }

    // ------------------------------------------------------------------ the app

    internal sealed class TrayApp : ApplicationContext
    {
        private const string Website = "https://dhriti007.github.io/voltlings/";

        private static readonly string[][] PackNames =
        {
            new[] { "sources", "Power sources" },
            new[] { "everyday", "Everyday heroes" },
        };

        private static readonly string[][] Palettes =
        {
            new[] { "auto", "Traffic light" },
            new[] { "hero", "Hero's colour" },
            new[] { "mint", "Mint" },
            new[] { "sky", "Sky" },
            new[] { "grape", "Grape" },
            new[] { "pink", "Pink" },
            new[] { "tangerine", "Tangerine" },
        };

        private static readonly string[][] Sizes =
        {
            new[] { "s", "Small" },
            new[] { "m", "Medium" },
            new[] { "l", "Large" },
        };

        private readonly NotifyIcon notify = new NotifyIcon();
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        private readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer();
        private readonly Dictionary<string, Image> thumbs = new Dictionary<string, Image>();
        private readonly Settings settings;
        private readonly SynchronizationContext ui;
        private readonly float dpi;

        private StickerWindow sticker;
        private CardForm card;
        private IntPtr iconHandle = IntPtr.Zero;
        private Battery battery;
        private string lastKey = "";

        // covering the Windows battery icon
        private readonly string coverName;       // how the Windows icon's name starts
        private readonly bool coverTest;         // the build's test may cover another icon
        private StickerWindow cover;
        private Rectangle coverSpot = Rectangle.Empty;
        private Color coverBack = Color.Empty;
        private bool coverAuto;                  // the spot was found automatically
        private bool locating;
        private int misses;
        private int locateCountdown;
        private bool hintShown;
        private IntPtr foregroundHook = IntPtr.Zero;
        private Native.WinEventProc foregroundCallback;

        public TrayApp(bool demo)
        {
            settings = Settings.Load();
            string testName = Environment.GetEnvironmentVariable("VOLTLINGS_COVER_NAME");
            coverTest = !string.IsNullOrEmpty(testName);
            coverName = coverTest ? testName : "Battery";
            ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                dpi = g.DpiX / 96f;
            }

            notify.Text = "Voltlings";
            notify.ContextMenuStrip = menu;
            notify.MouseUp += OnTrayMouseUp;
            menu.Opening += delegate { BuildMenu(); };

            battery = Power.Read();
            BuildMenu();
            Refresh(true);
            notify.Visible = true;

            timer.Interval = 15000;
            timer.Tick += delegate { Refresh(false); };
            timer.Start();
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;

            // A few times a second: step aside for full-screen videos and games,
            // and keep the taskbar battery on top of the taskbar.
            watch.Interval = 300;
            watch.Tick += delegate { Watch(); };
            watch.Start();

            // Clicking the taskbar brings it to the front; go back on top of it straight away.
            foregroundCallback = delegate
            {
                if (cover != null && cover.Visible) cover.Raise();
            };
            foregroundHook = Native.SetWinEventHook(0x0003, 0x0003, IntPtr.Zero, foregroundCallback, 0, 0, 0);

            if (settings.Widget) ShowSticker();

            if (settings.FirstRun)
            {
                settings.Save();
                notify.ShowBalloonTip(
                    9000,
                    "Voltlings is running",
                    "Your battery hero is in the taskbar. To change it, click the ^ arrow near the clock and right-click the hero there.",
                    ToolTipIcon.None);
            }

            if (demo) ShowCard(true);
        }

        private Hero CurrentHero()
        {
            return Assets.Find(settings.Hero);
        }

        // ---- keeping everything current ----

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            ui.Post(delegate { Refresh(false); }, null);
        }

        private void Refresh(bool force)
        {
            battery = Power.Read();
            Hero hero = CurrentHero();
            int size = Math.Max(16, SystemInformation.SmallIconSize.Width);
            string key = hero.Id + "|" + settings.Palette + "|" + settings.WidgetSize + "|" + Words.Percent(battery) + "|" + battery.Plugged + "|" + (battery.SecondsLeft / 60) + "|" + size;
            if (!force && key == lastKey) return;
            lastKey = key;

            using (Bitmap bitmap = Painter.TrayIcon(size, hero, battery, settings.Palette))
            {
                SetIcon(bitmap);
            }
            notify.Text = Words.Tooltip(hero, battery);

            if (sticker != null && sticker.Visible) UpdateSticker();
            if (cover != null && cover.Visible) UpdateCover();
            if (card != null && card.Visible) card.SetState(hero, battery, settings.Palette);
        }

        private void SetIcon(Bitmap bitmap)
        {
            IntPtr handle = bitmap.GetHicon();
            Icon icon = Icon.FromHandle(handle);
            Icon oldIcon = notify.Icon;
            IntPtr oldHandle = iconHandle;
            notify.Icon = icon;
            iconHandle = handle;
            if (oldIcon != null) oldIcon.Dispose();
            if (oldHandle != IntPtr.Zero) Native.DestroyIcon(oldHandle);
        }

        // ---- floating battery ----

        private float StickerScale()
        {
            float k = settings.WidgetSize == "s" ? 0.5f : settings.WidgetSize == "l" ? 0.85f : 0.65f;
            return k * dpi;
        }

        private Point StickerPosition(Size size)
        {
            if (settings.WidgetX != int.MinValue && settings.WidgetY != int.MinValue)
            {
                Rectangle wanted = new Rectangle(settings.WidgetX, settings.WidgetY, size.Width, size.Height);
                foreach (Screen screen in Screen.AllScreens)
                {
                    if (screen.WorkingArea.IntersectsWith(wanted)) return wanted.Location;
                }
            }
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            int margin = (int)(14 * dpi);
            return new Point(area.Right - size.Width - margin, area.Bottom - size.Height - margin);
        }

        private void ShowSticker()
        {
            if (sticker == null)
            {
                sticker = new StickerWindow();
                sticker.Moved += delegate
                {
                    settings.WidgetX = sticker.Left;
                    settings.WidgetY = sticker.Top;
                    settings.Save();
                };
                sticker.MenuRequested += delegate { menu.Show(Cursor.Position); };
                sticker.Opened += delegate { ToggleCard(); };
            }
            using (Bitmap bitmap = Painter.Scene(CurrentHero(), battery, settings.Palette, StickerScale()))
            {
                sticker.Location = StickerPosition(bitmap.Size);
                sticker.SetBitmap(bitmap);
            }
            if (!sticker.Visible) sticker.Show();
        }

        // True when the window in front fills its whole screen and has no title bar
        // (a full-screen video, game or slideshow), so the sticker should not sit on top of it.
        private bool FullScreenInFront()
        {
            IntPtr front = Native.GetForegroundWindow();
            if (front == IntPtr.Zero || front == Native.GetDesktopWindow() || front == Native.GetShellWindow()) return false;
            if (sticker != null && sticker.IsHandleCreated && front == sticker.Handle) return false;
            if (card != null && card.IsHandleCreated && front == card.Handle) return false;
            if (cover != null && cover.IsHandleCreated && front == cover.Handle) return false;

            StringBuilder name = new StringBuilder(64);
            Native.GetClassName(front, name, name.Capacity);
            string cls = name.ToString();
            if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd") return false;

            const int GWL_STYLE = -16, WS_CAPTION = 0x00C00000;
            if ((Native.GetWindowLong(front, GWL_STYLE) & WS_CAPTION) == WS_CAPTION) return false;

            Native.RECT r;
            if (!Native.GetWindowRect(front, out r)) return false;
            Rectangle screen = Screen.FromHandle(front).Bounds;
            return r.Left <= screen.Left && r.Top <= screen.Top && r.Right >= screen.Right && r.Bottom >= screen.Bottom;
        }

        private void Watch()
        {
            bool fullScreen = FullScreenInFront();

            if (settings.Widget && sticker != null)
            {
                if (fullScreen && sticker.Visible) sticker.Hide();
                else if (!fullScreen && !sticker.Visible) ShowSticker();
            }

            if (!WantCover())
            {
                if (cover != null && cover.Visible) cover.Hide();
                return;
            }
            if (--locateCountdown <= 0)
            {
                locateCountdown = 27; // about every eight seconds
                Locate();
            }
            Rectangle bar;
            bool show = !fullScreen && !coverSpot.IsEmpty && Taskbar.Showing(out bar);
            if (!show)
            {
                if (cover != null && cover.Visible) cover.Hide();
            }
            else if (cover == null || !cover.Visible) UpdateCover();
            else cover.Raise();
        }

        // ---- covering the Windows battery icon ----
        //
        // Windows has no way for an app to change its own battery icon. So a small window with the
        // hero battery sits exactly on top of it, above the taskbar, and lets clicks pass through.
        // The icon is found the way a screen reader finds it: by its name, "Battery status: ...".
        // If it can't be found, the small battery can be dragged into place by hand and locked.

        private bool WantCover()
        {
            return settings.Cover && (battery.HasBattery || coverTest);
        }

        private void Locate()
        {
            if (locating) return;
            locating = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Rectangle found = Taskbar.FindIcon(coverName);
                ui.Post(delegate
                {
                    locating = false;
                    OnLocated(found);
                }, null);
            });
        }

        private void OnLocated(Rectangle found)
        {
            if (!WantCover()) return;
            if (!found.IsEmpty)
            {
                misses = 0;
                bool moved = !coverAuto || found != coverSpot;
                coverAuto = true;
                coverSpot = found;
                // redraw if it moved, or if the taskbar changed colour
                if (moved || cover == null || !cover.Visible || !SameColor(Painter.SampleBeside(coverSpot), coverBack)) UpdateCover();
                return;
            }
            if (coverAuto && ++misses < 3) return; // one missed look is not enough to give up the spot
            bool firstFallback = coverAuto || coverSpot.IsEmpty;
            coverAuto = false;
            coverSpot = ManualSpot();
            if (firstFallback) UpdateCover();
            if (!hintShown && settings.CoverX == int.MinValue)
            {
                hintShown = true;
                notify.ShowBalloonTip(
                    12000,
                    "Put the hero on the Windows battery icon",
                    "Drag the small battery in the taskbar onto the Windows battery icon. Then right-click it and choose \"Lock the taskbar battery in place\".",
                    ToolTipIcon.None);
            }
        }

        private static bool SameColor(Color a, Color b)
        {
            return Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) <= 9;
        }

        // Where the small battery goes when it has to be placed by hand.
        private Rectangle ManualSpot()
        {
            Rectangle bar;
            if (!Taskbar.Showing(out bar))
            {
                Rectangle screen = Screen.PrimaryScreen.Bounds;
                bar = new Rectangle(screen.Left, screen.Bottom - (int)(48 * dpi), screen.Width, (int)(48 * dpi));
            }
            int w = (int)(76 * dpi);
            int h = Math.Max(20, Math.Min(bar.Height - (int)(10 * dpi), (int)(36 * dpi)));
            int x = settings.CoverX != int.MinValue ? settings.CoverX : bar.Right - (int)(260 * dpi);
            int y = settings.CoverY != int.MinValue ? settings.CoverY : bar.Top + (bar.Height - h) / 2;
            return new Rectangle(x, y, w, h);
        }

        private void UpdateCover()
        {
            Rectangle bar;
            if (!WantCover() || coverSpot.IsEmpty || !Taskbar.Showing(out bar) || FullScreenInFront())
            {
                if (cover != null && cover.Visible) cover.Hide();
                return;
            }
            if (cover == null)
            {
                cover = new StickerWindow();
                cover.Text = "Voltlings taskbar battery";
                cover.Moved += delegate
                {
                    if (coverAuto) return;
                    settings.CoverX = cover.Left;
                    settings.CoverY = cover.Top;
                    settings.Save();
                    coverSpot = new Rectangle(cover.Left, cover.Top, coverSpot.Width, coverSpot.Height);
                    UpdateCover();
                };
                cover.MenuRequested += delegate { menu.Show(Cursor.Position); };
            }
            coverBack = Painter.SampleBeside(coverSpot);
            using (Bitmap bitmap = Painter.TaskbarBadge(coverSpot.Size, CurrentHero(), battery, settings.Palette, coverBack))
            {
                cover.Location = coverSpot.Location;
                cover.SetBitmap(bitmap);
            }
            cover.SetClickThrough(coverAuto || settings.CoverLocked);
            if (!cover.Visible) cover.Show();
            cover.Raise();
        }

        private void OnDisplayChanged(object sender, EventArgs e)
        {
            ui.Post(delegate
            {
                lastKey = "";
                Refresh(true);
                if (settings.Widget && sticker != null && sticker.Visible) ShowSticker(); // puts it back on screen if needed
            }, null);
        }

        private void UpdateSticker()
        {
            using (Bitmap bitmap = Painter.Scene(CurrentHero(), battery, settings.Palette, StickerScale()))
            {
                sticker.SetBitmap(bitmap);
            }
        }

        // ---- card ----

        private void OnTrayMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            // Clicking the icon while the card is open closes it (it just lost focus); don't reopen it.
            if (card != null && (DateTime.UtcNow - card.HiddenAt).TotalMilliseconds < 400) return;
            ToggleCard();
        }

        private void ToggleCard()
        {
            if (card != null && card.Visible) card.Hide();
            else ShowCard(false);
        }

        private void ShowCard(bool pinned)
        {
            if (card == null) card = new CardForm();
            card.Pinned = pinned;
            int w = (int)(300 * dpi), h = (int)(296 * dpi), margin = (int)(12 * dpi);
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            if (pinned) card.Bounds = new Rectangle(area.Left + 40, area.Top + 40, w, h);
            else card.Bounds = new Rectangle(area.Right - w - margin, area.Bottom - h - margin, w, h);
            card.SetState(CurrentHero(), battery, settings.Palette);
            card.Show();
            card.Activate();
        }

        // ---- menu ----

        private Image Thumb(Hero hero)
        {
            Image image;
            if (thumbs.TryGetValue(hero.Id, out image)) return image;
            int px = (int)(24 * dpi);
            Bitmap thumb = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(thumb))
            using (Bitmap face = Assets.Face(hero, 2))
            {
                Painter.Quality(g);
                Painter.Draw(g, face, 0, 0, px, px);
            }
            thumbs[hero.Id] = thumb;
            return thumb;
        }

        private static string PackTitle(string id)
        {
            foreach (string[] pair in PackNames)
            {
                if (pair[0] == id) return pair[1];
            }
            return id.Length == 0 ? "Heroes" : char.ToUpperInvariant(id[0]) + id.Substring(1);
        }

        private void BuildMenu()
        {
            Size imageSize = new Size((int)(24 * dpi), (int)(24 * dpi));
            menu.Items.Clear();
            menu.ImageScalingSize = imageSize;

            ToolStripMenuItem head = new ToolStripMenuItem(Words.Tooltip(CurrentHero(), battery));
            head.Enabled = false;
            menu.Items.Add(head);
            menu.Items.Add(new ToolStripSeparator());

            // one submenu per pack, in the order the packs first appear
            List<string> packs = new List<string>();
            foreach (Hero h in Assets.Heroes)
            {
                if (!packs.Contains(h.Pack)) packs.Add(h.Pack);
            }
            foreach (string pack in packs)
            {
                ToolStripMenuItem packItem = new ToolStripMenuItem(PackTitle(pack));
                packItem.DropDown.ImageScalingSize = imageSize;
                foreach (Hero h in Assets.Heroes)
                {
                    if (h.Pack != pack) continue;
                    Hero chosen = h;
                    ToolStripMenuItem item = new ToolStripMenuItem(h.Name + ": " + h.Power, Thumb(h));
                    item.Checked = h.Id == settings.Hero;
                    item.Click += delegate
                    {
                        settings.Hero = chosen.Id;
                        settings.Save();
                        Refresh(true);
                    };
                    packItem.DropDownItems.Add(item);
                }
                menu.Items.Add(packItem);
            }

            ToolStripMenuItem colours = new ToolStripMenuItem("Fill colour");
            foreach (string[] pair in Palettes)
            {
                string id = pair[0];
                ToolStripMenuItem item = new ToolStripMenuItem(pair[1]);
                item.Checked = settings.Palette == id;
                item.Click += delegate
                {
                    settings.Palette = id;
                    settings.Save();
                    Refresh(true);
                };
                colours.DropDownItems.Add(item);
            }
            menu.Items.Add(colours);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem floating = new ToolStripMenuItem("Floating battery");
            floating.Checked = settings.Widget;
            floating.Click += delegate
            {
                settings.Widget = !settings.Widget;
                settings.Save();
                if (settings.Widget) ShowSticker();
                else if (sticker != null) sticker.Hide();
            };
            menu.Items.Add(floating);

            ToolStripMenuItem sizes = new ToolStripMenuItem("Floating battery size");
            foreach (string[] pair in Sizes)
            {
                string id = pair[0];
                ToolStripMenuItem item = new ToolStripMenuItem(pair[1]);
                item.Checked = settings.WidgetSize == id;
                item.Click += delegate
                {
                    settings.WidgetSize = id;
                    settings.Save();
                    Refresh(true);
                };
                sizes.DropDownItems.Add(item);
            }
            menu.Items.Add(sizes);

            ToolStripMenuItem coverItem = new ToolStripMenuItem("Cover the Windows battery icon");
            coverItem.Checked = settings.Cover;
            coverItem.Click += delegate
            {
                settings.Cover = !settings.Cover;
                settings.Save();
                if (settings.Cover)
                {
                    locateCountdown = 27;
                    Locate();
                }
                else if (cover != null) cover.Hide();
            };
            menu.Items.Add(coverItem);

            if (WantCover() && !coverAuto && !coverSpot.IsEmpty)
            {
                // it could not be found automatically, so the person places it
                ToolStripMenuItem lockItem = new ToolStripMenuItem(settings.CoverLocked ? "Unlock the taskbar battery to move it" : "Lock the taskbar battery in place");
                lockItem.Click += delegate
                {
                    settings.CoverLocked = !settings.CoverLocked;
                    settings.Save();
                    UpdateCover();
                };
                menu.Items.Add(lockItem);
            }

            ToolStripMenuItem startup = new ToolStripMenuItem("Start with Windows");
            bool startsNow = Startup.IsEnabled();
            startup.Checked = startsNow;
            startup.Click += delegate { Startup.Set(!startsNow); };
            menu.Items.Add(startup);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem site = new ToolStripMenuItem("Voltlings website");
            site.Click += delegate
            {
                try
                {
                    Process.Start(Website);
                }
                catch (Exception ex)
                {
                    Log.Write(ex);
                }
            };
            menu.Items.Add(site);

            ToolStripMenuItem exit = new ToolStripMenuItem("Exit");
            exit.Click += delegate { Quit(); };
            menu.Items.Add(exit);
        }

        private void Quit()
        {
            timer.Stop();
            watch.Stop();
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            if (foregroundHook != IntPtr.Zero) Native.UnhookWinEvent(foregroundHook);
            notify.Visible = false;
            notify.Dispose();
            if (cover != null) cover.Close();
            if (sticker != null) sticker.Close();
            if (card != null) card.Close();
            ExitThread();
        }
    }

    // ------------------------------------------------------------------ build-time test pictures

    internal static class RenderTest
    {
        private static Battery State(float level, bool plugged)
        {
            Battery b = new Battery();
            b.Level = level;
            b.Plugged = plugged;
            b.HasBattery = true;
            b.SecondsLeft = plugged ? -1 : (int)(level * 4 * 3600);
            return b;
        }

        public static int Run(string folder)
        {
            try
            {
                Directory.CreateDirectory(folder);
                Assets.Load();
                Battery[] states = { State(0.6f, true), State(0.92f, false), State(0.65f, false), State(0.35f, false), State(0.16f, false), State(0.05f, false) };

                // every hero's tray icon in every state, on a dark and a light taskbar
                foreach (int size in new[] { 16, 24, 32 })
                {
                    int step = size + 10, half = states.Length * step;
                    using (Bitmap sheet = new Bitmap(half * 2, Assets.Heroes.Count * step, PixelFormat.Format32bppArgb))
                    using (Graphics g = Graphics.FromImage(sheet))
                    {
                        g.Clear(Color.FromArgb(0x2B, 0x21, 0x1B));
                        using (SolidBrush light = new SolidBrush(Color.FromArgb(0xF3, 0xF3, 0xF3)))
                        {
                            g.FillRectangle(light, half, 0, half, sheet.Height);
                        }
                        for (int r = 0; r < Assets.Heroes.Count; r++)
                        {
                            for (int c = 0; c < states.Length; c++)
                            {
                                using (Bitmap icon = Painter.TrayIcon(size, Assets.Heroes[r], states[c], "auto"))
                                {
                                    g.DrawImageUnscaled(icon, c * step + 5, r * step + 5);
                                    g.DrawImageUnscaled(icon, half + c * step + 5, r * step + 5);
                                }
                            }
                        }
                        sheet.Save(Path.Combine(folder, "tray-" + size + ".png"), ImageFormat.Png);
                    }
                }

                // the floating battery for a few heroes and states
                string[] ids = { "citro", "mocha", "lumen", "tizzy", "kelvin", "sproing", "magmo", "beam" };
                string[] palettes = { "auto", "hero", "auto", "grape" };
                float k = 1.5f;
                int sw = (int)Math.Ceiling(Painter.SceneW * k), sh = (int)Math.Ceiling(Painter.SceneH * k);
                using (Bitmap sheet = new Bitmap(sw * 2 + 30, (sh + 10) * (ids.Length / 2) + 10, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(sheet))
                {
                    g.Clear(Color.FromArgb(0x4A, 0x6F, 0xA5));
                    for (int i = 0; i < ids.Length; i++)
                    {
                        using (Bitmap scene = Painter.Scene(Assets.Find(ids[i]), states[i % states.Length], palettes[i % palettes.Length], k))
                        {
                            g.DrawImageUnscaled(scene, 10 + (i % 2) * (sw + 10), 10 + (i / 2) * (sh + 10));
                        }
                    }
                    sheet.Save(Path.Combine(folder, "floating.png"), ImageFormat.Png);
                }

                // the card, for two heroes
                Size cardSize = new Size(450, 444);
                using (Bitmap sheet = new Bitmap(cardSize.Width * 2 + 30, cardSize.Height + 20, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(sheet))
                {
                    g.Clear(Color.FromArgb(0x22, 0x22, 0x22));
                    string[] cardIds = { "mocha", "lumen" };
                    Battery[] cardStates = { State(0.85f, false), State(0.12f, false) };
                    for (int i = 0; i < 2; i++)
                    {
                        using (Bitmap one = new Bitmap(cardSize.Width, cardSize.Height, PixelFormat.Format32bppArgb))
                        {
                            using (Graphics cg = Graphics.FromImage(one))
                            {
                                Painter.Card(cg, cardSize, Assets.Find(cardIds[i]), cardStates[i], "auto");
                            }
                            g.DrawImageUnscaled(one, 10 + i * (cardSize.Width + 10), 10);
                        }
                    }
                    sheet.Save(Path.Combine(folder, "card.png"), ImageFormat.Png);
                }

                // the small battery that covers the Windows icon, on dark and light taskbars
                Size[] badgeSizes = { new Size(64, 32), new Size(76, 36), new Size(92, 44), new Size(112, 54), new Size(32, 36) };
                Color[] bars = { Color.FromArgb(0x20, 0x1A, 0x17), Color.FromArgb(0xEE, 0xEE, 0xEE) };
                string[] badgeIds = { "citro", "mocha", "kelvin", "tizzy" };
                using (Bitmap sheet = new Bitmap(520, 2 * badgeIds.Length * 64 + 10, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(sheet))
                {
                    g.Clear(Color.FromArgb(0x55, 0x55, 0x55));
                    int y = 5;
                    for (int t = 0; t < bars.Length; t++)
                    {
                        for (int i = 0; i < badgeIds.Length; i++)
                        {
                            using (SolidBrush strip = new SolidBrush(bars[t]))
                            {
                                g.FillRectangle(strip, 0, y, sheet.Width, 58);
                            }
                            int x = 8;
                            foreach (Size size in badgeSizes)
                            {
                                using (Bitmap badge = Painter.TaskbarBadge(size, Assets.Find(badgeIds[i]), states[(i * 2 + t) % states.Length], "auto", bars[t]))
                                {
                                    g.DrawImageUnscaled(badge, x, y + (58 - size.Height) / 2);
                                }
                                x += size.Width + 16;
                            }
                            y += 64;
                        }
                    }
                    sheet.Save(Path.Combine(folder, "badge.png"), ImageFormat.Png);
                }

                // what this machine reports
                Battery now = Power.Read();
                PowerStatus status = SystemInformation.PowerStatus;
                float dpi;
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    dpi = g.DpiX;
                }
                File.WriteAllLines(Path.Combine(folder, "info.txt"), new[]
                {
                    "heroes: " + Assets.Heroes.Count,
                    "os: " + Environment.OSVersion,
                    "runtime: " + Environment.Version,
                    "dpi: " + dpi.ToString(CultureInfo.InvariantCulture),
                    "small icon: " + SystemInformation.SmallIconSize,
                    "battery percent raw: " + status.BatteryLifePercent.ToString(CultureInfo.InvariantCulture),
                    "charge status: " + status.BatteryChargeStatus,
                    "line status: " + status.PowerLineStatus,
                    "seconds left: " + status.BatteryLifeRemaining,
                    "read as: level " + now.Level.ToString(CultureInfo.InvariantCulture) + ", plugged " + now.Plugged + ", has battery " + now.HasBattery,
                    "tooltip: " + Words.Tooltip(Assets.Find("citro"), now),
                    "headline: " + Words.Headline(Assets.Find("citro"), State(0.15f, false)) + " " + Words.Detail(State(0.15f, false)),
                });
                return 0;
            }
            catch (Exception ex)
            {
                try
                {
                    Directory.CreateDirectory(folder);
                    File.WriteAllText(Path.Combine(folder, "error.txt"), ex.ToString());
                }
                catch
                {
                    // nothing sensible left to do
                }
                return 1;
            }
        }
    }

    // ------------------------------------------------------------------ start

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args.Length >= 2 && args[0] == "--render-test") return RenderTest.Run(args[1]);
            if (args.Length >= 2 && args[0] == "--taskbar-info")
            {
                Taskbar.Dump(args[1]);
                return 0;
            }
            bool demo = args.Length >= 1 && args[0] == "--demo";

            bool first;
            using (Mutex mutex = new Mutex(true, "Voltlings.Tray.SingleInstance", out first))
            {
                if (!first) return 0; // already running

                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e) { Log.Write(e.Exception); };
                try
                {
                    Assets.Load();
                    Application.Run(new TrayApp(demo));
                }
                catch (Exception ex)
                {
                    Log.Write(ex);
                    MessageBox.Show("Voltlings could not start.\n\n" + ex.Message, "Voltlings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return 1;
                }
                GC.KeepAlive(mutex);
            }
            return 0;
        }
    }
}
