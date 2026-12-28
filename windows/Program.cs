// Voltlings for Windows: a battery hero in the taskbar.
//
// One small program with no installer. It needs only the .NET Framework that
// ships with Windows 10 and 11. The artwork is drawn by the same code as the
// browser extension and stored as pictures inside the program (see tools/make-assets.mjs).
//
// Windows gives apps no way to change its own battery icon. So the hero is drawn in a small
// see-through window that sits exactly on top of that icon and lets clicks pass through.
//
//   Voltlings.exe                    run normally (a copy that is already running hands over to the new one)
//   Voltlings.exe --render-test DIR  draw test pictures and run the self-tests into DIR, then quit (used by the build)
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
using UIA = System.Windows.Automation;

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
        public bool Cover = true;              // sit on top of the Windows battery icon
        public bool CoverManual;               // the person places it, instead of Voltlings finding the icon
        public bool CoverLocked;               // placed by hand and fixed there (clicks pass through)
        public int CoverRight = int.MinValue;  // placed by hand: distance from the taskbar's right end to its left edge
        public int CoverWide = -1;             // placed by hand: 1 leaves room for the number, 0 does not, -1 not chosen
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
                        case "coverManual": s.CoverManual = value == "1"; break;
                        case "coverLocked": s.CoverLocked = value == "1"; break;
                        case "coverRight": if (int.TryParse(value, out number)) s.CoverRight = number; break;
                        case "coverWide": if (int.TryParse(value, out number)) s.CoverWide = number; break;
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
                    "coverManual=" + (CoverManual ? "1" : "0"),
                    "coverLocked=" + (CoverLocked ? "1" : "0"),
                    "coverRight=" + CoverRight.ToString(CultureInfo.InvariantCulture),
                    "coverWide=" + CoverWide.ToString(CultureInfo.InvariantCulture),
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

        // Replace a small text file next to the settings (used for the taskbar notes).
        public static void Note(string name, IEnumerable<string> lines)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Settings.FileIn(name)));
                File.WriteAllLines(Settings.FileIn(name), lines);
            }
            catch
            {
                // notes are a convenience only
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

        // If "Start with Windows" is on but points at another copy (an older download), point it at this one.
        public static void FollowThisCopy()
        {
            try
            {
                string wanted = "\"" + Application.ExecutablePath + "\"";
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (key == null) return;
                    string current = key.GetValue("Voltlings") as string;
                    if (current != null && !string.Equals(current, wanted, StringComparison.OrdinalIgnoreCase)) key.SetValue("Voltlings", wanted);
                }
            }
            catch (Exception ex)
            {
                Log.Write(ex);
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

        // True when Windows 11 is set to show the percentage beside its battery icon (Settings > Power & battery).
        public static bool PercentShownByWindows()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", false))
                {
                    object value = key == null ? null : key.GetValue("IsBatteryPercentageEnabled");
                    return value is int && (int)value == 1;
                }
            }
            catch
            {
                return false;
            }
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

        // The taskbar battery is drawn in the middle band of the taskbar's height. Windows draws its
        // own icons inside that band too, so the band is what has to be painted over.
        public static void BadgeBand(int barHeight, out int top, out int height)
        {
            height = Math.Max(12, (int)Math.Round(barHeight * 0.64f));
            if (height > barHeight - 8) height = Math.Max(8, barHeight - 8);
            top = (barHeight - height) / 2;
        }

        // The strip of screen, just above that band, where the taskbar's own colour can be read.
        // Nothing is ever drawn there, so it always shows the taskbar itself.
        public static Rectangle BadgeSampleStrip(Rectangle slot)
        {
            int top, height;
            BadgeBand(slot.Height, out top, out height);
            return new Rectangle(slot.Left + 2, slot.Top + Math.Max(1, top - 3), Math.Max(1, slot.Width - 4), 2);
        }

        // The battery that sits on top of the Windows battery icon. It is as tall as the taskbar and as
        // wide as the Windows icon. The middle band is painted in the taskbar's own colour, which hides
        // the Windows icon; the hero's face (and the number, when there is room) go on top of that.
        // Above and below the band the picture stays see-through.
        public static Bitmap TaskbarBadge(Size size, Hero hero, Battery b, string palette, Color back)
        {
            Bitmap bitmap = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height), PixelFormat.Format32bppArgb);
            int top, band;
            BadgeBand(size.Height, out top, out band);
            using (Graphics g = Graphics.FromImage(bitmap))
            using (StringFormat format = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                Quality(g);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);
                Fill(g, Color.FromArgb(255, back), 0, top, size.Width, band, band * 0.18f);
                format.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;

                // On a dark taskbar the hero gets a thin white edge, like a sticker, so dark hair
                // and outlines do not melt into the taskbar. The edge has to fit inside the band.
                bool dark = back.GetBrightness() < 0.55f;
                float edge = dark ? Math.Max(1f, size.Height / 48f) : 0f;
                int margin = 1 + (int)Math.Ceiling(edge);
                int tallest = band - 2 * (int)Math.Ceiling(edge);
                float gap = Math.Max(3f, band * 0.12f);

                // Is there room for the face and the number side by side? Try a slightly smaller
                // number, and let the face shrink a little, before leaving the number out.
                string text = Words.Percent(b) + "%";
                Font font = null;
                float fontPx = 0f, textWidth = 0f, room = 0f;
                bool number = false;
                foreach (float share in new[] { 0.27f, 0.25f, 0.23f })
                {
                    if (font != null) font.Dispose();
                    fontPx = Math.Max(10f, (float)Math.Round(size.Height * share));
                    font = MakeFont("Segoe UI Semibold", fontPx, FontStyle.Regular);
                    textWidth = g.MeasureString(text, font, 4000, format).Width;
                    room = size.Width - 2f * margin - gap - textWidth;
                    if (room >= band * 0.62f)
                    {
                        number = true;
                        break;
                    }
                }
                try
                {
                    int face = number ? (int)Math.Min(tallest, room) : Math.Max(8, Math.Min(tallest, size.Width - 2 * margin));
                    float total = number ? face + gap + textWidth : face;
                    int left = (int)Math.Round((size.Width - total) / 2f), up = top + (band - face) / 2;
                    using (Bitmap icon = TrayIcon(face, hero, b, palette))
                    {
                        if (dark) Keyline(g, icon, left, up, edge);
                        g.DrawImageUnscaled(icon, left, up);
                    }
                    if (number)
                    {
                        // put the middle of the digits (not of the whole line) on the middle of the band
                        FontFamily family = font.FontFamily;
                        float ascent = fontPx * family.GetCellAscent(font.Style) / family.GetEmHeight(font.Style);
                        float y = top + band / 2f - ascent + fontPx * 0.35f;
                        using (SolidBrush brush = new SolidBrush(dark ? Color.White : Color.FromArgb(0x1B, 0x1B, 0x1B)))
                        {
                            g.DrawString(text, font, brush, left + face + gap, y, format);
                        }
                    }
                }
                finally
                {
                    font.Dispose();
                }
            }
            return bitmap;
        }

        // A white edge around a picture: the picture's own shape in white, nudged in every direction.
        private static void Keyline(Graphics g, Bitmap picture, float x, float y, float width)
        {
            using (ImageAttributes white = new ImageAttributes())
            {
                white.SetColorMatrix(new ColorMatrix(new[]
                {
                    new float[] { 0, 0, 0, 0, 0 },
                    new float[] { 0, 0, 0, 0, 0 },
                    new float[] { 0, 0, 0, 0, 0 },
                    new float[] { 0, 0, 0, 1, 0 },
                    new float[] { 1, 1, 1, 0, 1 },
                }));
                for (int step = 0; step < 8; step++)
                {
                    double angle = step * Math.PI / 4.0;
                    float dx = (float)Math.Cos(angle) * width, dy = (float)Math.Sin(angle) * width;
                    PointF[] dest =
                    {
                        new PointF(x + dx, y + dy),
                        new PointF(x + dx + picture.Width, y + dy),
                        new PointF(x + dx, y + dy + picture.Height),
                    };
                    g.DrawImage(picture, dest, new RectangleF(0, 0, picture.Width, picture.Height), GraphicsUnit.Pixel, white);
                }
            }
        }

        // The colour of a strip of the screen: the middle value, so a few stray pixels do not matter.
        public static bool Sample(Rectangle strip, out Color color)
        {
            color = Color.Empty;
            if (strip.Width < 1 || strip.Height < 1) return false;
            try
            {
                using (Bitmap shot = new Bitmap(strip.Width, strip.Height, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(shot))
                    {
                        g.CopyFromScreen(strip.Left, strip.Top, 0, 0, shot.Size);
                    }
                    int n = shot.Width * shot.Height, i = 0;
                    byte[] red = new byte[n], green = new byte[n], blue = new byte[n];
                    for (int y = 0; y < shot.Height; y++)
                    {
                        for (int x = 0; x < shot.Width; x++)
                        {
                            Color c = shot.GetPixel(x, y);
                            red[i] = c.R;
                            green[i] = c.G;
                            blue[i] = c.B;
                            i++;
                        }
                    }
                    Array.Sort(red);
                    Array.Sort(green);
                    Array.Sort(blue);
                    color = Color.FromArgb(red[n / 2], green[n / 2], blue[n / 2]);
                    return true;
                }
            }
            catch
            {
                return false; // the screen can't be read while it is locked, for example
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

        [DllImport("user32.dll")]
        public static extern bool IsProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(POINT point);

        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);
    }

    // ------------------------------------------------------------------ the Windows taskbar

    // One thing in the taskbar, as Windows describes it to screen readers.
    internal sealed class TrayItem
    {
        public string Name = "", Id = "", Class = "";
        public Rectangle Box;
        public UIA.AutomationElement Element;

        // Windows' own buttons beside the clock (network, volume, battery, clock...), not other apps' icons.
        public bool IsSystem
        {
            get { return Id == "SystemTrayIcon" || Class.StartsWith("SystemTray.", StringComparison.Ordinal); }
        }

        public TrayItem()
        {
        }

        public TrayItem(string name, string id, string cls, int x, int width)
        {
            Name = name;
            Id = id;
            Class = cls;
            Box = new Rectangle(x, 1032, width, 48);
        }
    }

    // Which taskbar item is the battery, and how it was recognised.
    internal sealed class TrayPick
    {
        public TrayItem Item;
        public int Skip;                 // on older Windows 11 one button holds network, volume and battery: the battery starts this far in
        public int Tier;                 // 1 by name, 2 by the number beside the icon, 3 by its place and number
        public string How = "not found";

        public Rectangle Spot
        {
            get { return Item == null ? Rectangle.Empty : Taskbar.SpotIn(Item.Box, Skip); }
        }
    }

    // Finds the Windows battery icon the way a screen reader does: Windows lists what is in the
    // taskbar, with a name and a rectangle for each item, and the battery is the item called
    // "Battery status: ...". Only names and rectangles are read, and nothing is ever clicked or changed.
    internal static class Taskbar
    {
        // words that show a name also describes the network or the volume
        private static readonly string[] OtherIcons = { "Network", "Internet", "Wi-Fi", "Ethernet", "Speakers", "Headphones", "Volume" };

        private static readonly object gate = new object();
        private static UIA.AutomationElement tracked;
        private static int trackedSkip;
        private static string trackedHow = "";
        private static string lastNote = "";

        public static IntPtr Handle()
        {
            return Native.FindWindow("Shell_TrayWnd", null);
        }

        // Where the taskbar is, and whether it is in view. A taskbar that hides itself slides off the
        // edge of the screen; it only counts as showing once it is fully back.
        public static bool Showing(out Rectangle bounds)
        {
            bounds = Rectangle.Empty;
            IntPtr handle = Handle();
            if (handle == IntPtr.Zero || !Native.IsWindowVisible(handle)) return false;
            Native.RECT r;
            if (!Native.GetWindowRect(handle, out r)) return false;
            bounds = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            if (bounds.Width < 16 || bounds.Height < 16) return false;
            Rectangle seen = Rectangle.Intersect(bounds, Screen.FromHandle(handle).Bounds);
            return (long)seen.Width * seen.Height * 10 >= (long)bounds.Width * bounds.Height * 9;
        }

        private static Rectangle ToRectangle(System.Windows.Rect r)
        {
            if (r.IsEmpty || double.IsNaN(r.X) || double.IsNaN(r.Y) || double.IsNaN(r.Width) || double.IsNaN(r.Height)) return Rectangle.Empty;
            if (double.IsInfinity(r.X) || double.IsInfinity(r.Y) || double.IsInfinity(r.Width) || double.IsInfinity(r.Height)) return Rectangle.Empty;
            return new Rectangle((int)Math.Round(r.X), (int)Math.Round(r.Y), (int)Math.Round(r.Width), (int)Math.Round(r.Height));
        }

        // Everything in the taskbar. `raw` also lists the parts Windows normally keeps from screen readers.
        public static List<TrayItem> Read(bool raw)
        {
            List<TrayItem> items = new List<TrayItem>();
            IntPtr handle = Handle();
            if (handle == IntPtr.Zero) return items;
            UIA.AutomationElement root = UIA.AutomationElement.FromHandle(handle);
            UIA.CacheRequest request = new UIA.CacheRequest();
            request.Add(UIA.AutomationElement.NameProperty);
            request.Add(UIA.AutomationElement.AutomationIdProperty);
            request.Add(UIA.AutomationElement.ClassNameProperty);
            request.Add(UIA.AutomationElement.BoundingRectangleProperty);
            if (raw) request.TreeFilter = UIA.Automation.RawViewCondition;
            UIA.AutomationElementCollection all;
            using (request.Activate())
            {
                all = root.FindAll(UIA.TreeScope.Descendants, UIA.Condition.TrueCondition);
            }
            foreach (UIA.AutomationElement element in all)
            {
                TrayItem item = new TrayItem();
                try
                {
                    item.Name = element.Cached.Name ?? "";
                    item.Id = element.Cached.AutomationId ?? "";
                    item.Class = element.Cached.ClassName ?? "";
                    item.Box = ToRectangle(element.Cached.BoundingRectangle);
                    item.Element = element;
                }
                catch
                {
                    continue;
                }
                items.Add(item);
            }
            return items;
        }

        private static bool ContainsWord(string text, string word)
        {
            return text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool NamesOtherIcons(string name)
        {
            foreach (string word in OtherIcons)
            {
                if (ContainsWord(name, word)) return true;
            }
            return false;
        }

        // True when the text holds this number (give or take one) as a number of its own, as in "85 %".
        public static bool HasNumber(string text, int wanted)
        {
            int i = 0;
            while (i < text.Length)
            {
                if (text[i] < '0' || text[i] > '9')
                {
                    i++;
                    continue;
                }
                int value = 0, digits = 0;
                while (i < text.Length && text[i] >= '0' && text[i] <= '9')
                {
                    if (digits < 4) value = value * 10 + (text[i] - '0');
                    digits++;
                    i++;
                }
                if (digits <= 3 && Math.Abs(value - wanted) <= 1) return true;
            }
            return false;
        }

        // Where the battery is inside the item that holds it.
        public static Rectangle SpotIn(Rectangle box, int skip)
        {
            skip = Math.Max(0, Math.Min(skip, box.Width - 8));
            return new Rectangle(box.Left + skip, box.Top, box.Width - skip, box.Height);
        }

        // Choose the battery from what the taskbar contains. `word` is how its name starts in English
        // ("Battery"); `percent` is the charge Windows reports (or -1); `english` says whether Windows
        // is shown in English. This is plain logic with no Windows calls, so the build can test it.
        public static TrayPick Pick(List<TrayItem> items, string word, int percent, bool english)
        {
            TrayPick pick = new TrayPick();
            bool lookingForBattery = string.Equals(word, "Battery", StringComparison.OrdinalIgnoreCase);

            // the old-style tray area (Windows 10); on Windows 11 the buttons say what they are themselves
            Rectangle oldTray = Rectangle.Empty;
            foreach (TrayItem item in items)
            {
                if (item.Class == "TrayNotifyWnd") oldTray = item.Box;
            }

            List<TrayItem> tray = new List<TrayItem>();
            foreach (TrayItem item in items)
            {
                if (item.Box.Width < 8 || item.Box.Height < 8) continue;
                if (item.Id == "NotifyItemIcon") continue;                                      // another app's icon
                if (item.Id.StartsWith("Appid:", StringComparison.OrdinalIgnoreCase)) continue; // an open app
                if (item.Class.StartsWith("Taskbar.", StringComparison.Ordinal)) continue;
                if (item.Class == "TrayNotifyWnd") continue;
                bool inOldTray = !oldTray.IsEmpty && oldTray.Contains(item.Box.Left + item.Box.Width / 2, item.Box.Top + item.Box.Height / 2);
                if (item.IsSystem || inOldTray) tray.Add(item);
            }

            // 1. By name.
            TrayItem best = null;
            int bestScore = -1;
            bool bestCombined = false;
            foreach (TrayItem item in tray)
            {
                if (!ContainsWord(item.Name, word)) continue;
                bool combined = lookingForBattery && NamesOtherIcons(item.Name);
                int score = (combined ? 0 : 4) + (ContainsWord(item.Name, word + " status") ? 2 : 0) + (item.IsSystem ? 1 : 0);
                bool better = score > bestScore;
                if (score == bestScore && best != null && item.Box.Width * item.Box.Height < best.Box.Width * best.Box.Height) better = true;
                if (better)
                {
                    best = item;
                    bestScore = score;
                    bestCombined = combined;
                }
            }
            if (best != null)
            {
                pick.Item = best;
                pick.Tier = 1;
                pick.Skip = bestCombined ? best.Box.Width - best.Box.Width / 3 : 0; // network, volume, battery: the last third
                pick.How = bestCombined ? "found by name, inside the button it shares with network and volume" : "found by name";
                Sharpen(pick, items);
                return pick;
            }

            // 2. By the number Windows can show beside its battery icon. Inside Windows that piece of
            //    text is called "BatteryTextBlock" in every language. It is one of the parts kept from
            //    screen readers, so it is only in the list when everything was read.
            if (lookingForBattery)
            {
                TrayItem number = NumberText(items);
                if (number != null)
                {
                    TrayItem holder = null;
                    foreach (TrayItem item in tray)
                    {
                        if (!item.IsSystem || !item.Box.Contains(number.Box.Left + number.Box.Width / 2, number.Box.Top + number.Box.Height / 2)) continue;
                        if (holder == null || item.Box.Width * item.Box.Height < holder.Box.Width * holder.Box.Height) holder = item;
                    }
                    if (holder != null)
                    {
                        pick.Item = holder;
                        pick.Tier = 2;
                        pick.How = "found by the number Windows shows beside it";
                        if (holder.Box.Width > holder.Box.Height * 2) pick.Skip = holder.Box.Width - holder.Box.Width / 3; // room for more than a battery: a shared button
                        Sharpen(pick, items);
                        return pick;
                    }
                }
            }

            // 3. Windows in another language: the battery is the last button of the group just before
            //    the clock, and its name holds the charge as a number.
            if (!english && lookingForBattery && percent >= 0)
            {
                List<TrayItem> row = new List<TrayItem>();
                foreach (TrayItem item in tray)
                {
                    if (item.IsSystem) row.Add(item);
                }
                row.Sort(delegate(TrayItem a, TrayItem b) { return a.Box.Left.CompareTo(b.Box.Left); });
                int clock = -1;
                for (int k = row.Count - 1; k >= 0; k--)
                {
                    string cls = row[k].Class;
                    if (cls.IndexOf("ShowDesktop", StringComparison.Ordinal) >= 0) continue;
                    if (cls.EndsWith("OmniButtonRight", StringComparison.Ordinal) && k > 0 && row[k - 1].Class.EndsWith("OmniButtonLeft", StringComparison.Ordinal)) clock = k - 1; // bell, with the clock before it
                    else if (cls.StartsWith("SystemTray.OmniButton", StringComparison.Ordinal)) clock = k;
                    break;
                }
                if (clock > 0)
                {
                    TrayItem candidate = row[clock - 1];
                    if (candidate.Class.EndsWith("OmniButtonRight", StringComparison.Ordinal) && HasNumber(candidate.Name, percent) && !NamesOtherIcons(candidate.Name))
                    {
                        pick.Item = candidate;
                        pick.Tier = 3;
                        pick.How = "found by its place before the clock and its number";
                        return pick;
                    }
                }
            }
            return pick;
        }

        private static TrayItem NumberText(List<TrayItem> items)
        {
            foreach (TrayItem item in items)
            {
                if (item.Id == "BatteryTextBlock" && item.Box.Width >= 4 && item.Box.Height >= 4) return item;
            }
            return null;
        }

        // In a shared button, the number (when Windows shows it) says exactly where the battery's
        // part begins: the icon sits just before the number.
        private static void Sharpen(TrayPick pick, List<TrayItem> items)
        {
            if (pick.Skip <= 0) return;
            TrayItem number = NumberText(items);
            if (number == null || !pick.Item.Box.Contains(number.Box.Left + number.Box.Width / 2, number.Box.Top + number.Box.Height / 2)) return;
            int icon = (int)Math.Round(pick.Item.Box.Height * 28 / 48.0);
            pick.Skip = Math.Max(0, number.Box.Left - icon - pick.Item.Box.Left);
        }

        // Where the battery icon is now, or Rectangle.Empty. Most looks only ask the item found last
        // time where it is (one quick question); `full` reads the whole taskbar again.
        public static Rectangle Find(string word, int percent, bool full, out string how)
        {
            how = "not found";
            lock (gate)
            {
                try
                {
                    if (!full && tracked != null)
                    {
                        try
                        {
                            Rectangle box = ToRectangle(tracked.Current.BoundingRectangle);
                            if (box.Width >= 8 && box.Height >= 8)
                            {
                                how = trackedHow;
                                return SpotIn(box, trackedSkip);
                            }
                        }
                        catch
                        {
                            // the item is gone (the taskbar was rebuilt); look again from scratch
                        }
                        tracked = null;
                    }

                    List<TrayItem> items = Read(false);
                    bool english = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
                    TrayPick pick = Pick(items, word, percent, english);
                    if (pick.Tier != 1 || pick.Skip > 0)
                    {
                        // not plainly found by name: read the hidden parts too, which may settle it
                        List<TrayItem> everything = Read(true);
                        TrayPick second = Pick(everything, word, percent, english);
                        if (second.Item != null)
                        {
                            items = everything;
                            pick = second;
                        }
                    }
                    Note(items, pick, word);
                    how = pick.How;
                    if (pick.Item == null)
                    {
                        tracked = null;
                        return Rectangle.Empty;
                    }
                    tracked = pick.Item.Element;
                    trackedSkip = pick.Skip;
                    trackedHow = pick.How;
                    return pick.Spot;
                }
                catch (Exception ex)
                {
                    Log.Write(ex);
                    tracked = null;
                    return Rectangle.Empty;
                }
            }
        }

        private static string FirstWord(string name)
        {
            string text = name.Trim();
            int cut = text.IndexOfAny(new[] { ' ', '\r', '\n', '\t', ':' });
            if (cut > 0) text = text.Substring(0, cut);
            return text.Length > 16 ? text.Substring(0, 16) : text;
        }

        // Keeps a short note about the last look (taskbar.txt, next to the settings) so a wrong or
        // missing result can be understood later. It lists Windows' own tray buttons only: full names
        // for the battery, the first word for the others, and no names at all for other apps' icons.
        private static void Note(List<TrayItem> items, TrayPick pick, string word)
        {
            List<string> lines = new List<string>();
            Rectangle bar;
            bool showing = Showing(out bar);
            lines.Add("Voltlings looked for the Windows battery icon in the taskbar.");
            lines.Add("result: " + pick.How + (pick.Item != null ? ", at " + pick.Spot : ""));
            lines.Add("windows " + Environment.OSVersion.Version + ", language " + CultureInfo.CurrentUICulture.Name + ", taskbar " + bar + (showing ? "" : " (not in view)"));
            foreach (TrayItem item in items)
            {
                bool other = item.Id == "NotifyItemIcon";
                if (item.Id == "BatteryTextBlock") lines.Add("the number beside the battery | " + item.Box.Left + "," + item.Box.Top + " " + item.Box.Width + "x" + item.Box.Height);
                if (!item.IsSystem && !other) continue;
                string name = other ? "(another app)" : (item == pick.Item || ContainsWord(item.Name, word) ? item.Name.Replace("\r", " ").Replace("\n", " ") : FirstWord(item.Name) + "...");
                lines.Add(item.Class + " | " + item.Id + " | " + item.Box.Left + "," + item.Box.Top + " " + item.Box.Width + "x" + item.Box.Height + " | " + name);
            }
            string text = string.Join("\n", lines.ToArray());
            if (text == lastNote) return;
            lastNote = text;
            Log.Note("taskbar.txt", lines);
        }

        // Writes everything in the taskbar to a text file, names included (--taskbar-info).
        public static void Dump(string path)
        {
            List<string> lines = new List<string>();
            try
            {
                Rectangle bounds;
                bool showing = Showing(out bounds);
                lines.Add("taskbar showing: " + showing + ", bounds: " + bounds);
                lines.Add("screen: " + Screen.PrimaryScreen.Bounds + ", working area: " + Screen.PrimaryScreen.WorkingArea);
                lines.Add("language: " + CultureInfo.CurrentUICulture.Name + ", windows " + Environment.OSVersion.Version);
                string word = Environment.GetEnvironmentVariable("VOLTLINGS_COVER_NAME");
                if (string.IsNullOrEmpty(word)) word = "Battery";
                foreach (bool raw in new[] { false, true })
                {
                    List<TrayItem> items = Read(raw);
                    lines.Add("");
                    lines.Add((raw ? "everything" : "what screen readers are shown") + ": " + items.Count + " items");
                    if (!raw)
                    {
                        TrayPick pick = Pick(items, word, Words.Percent(Power.Read()), true);
                        lines.Add("looking for \"" + word + "\": " + pick.How + (pick.Item != null ? ", at " + pick.Spot : ""));
                    }
                    foreach (TrayItem item in items)
                    {
                        lines.Add(item.Class + " | id: " + item.Id + " | box: " + item.Box.Left + "," + item.Box.Top + " " + item.Box.Width + "x" + item.Box.Height + " | name: " + item.Name.Replace("\r", " ").Replace("\n", " / "));
                    }
                }
            }
            catch (Exception ex)
            {
                lines.Add("error: " + ex);
            }
            File.WriteAllLines(path, lines.ToArray());
        }

        // ---- checks of the choosing logic, run by the build ----

        private static TrayItem B(string name, string cls, int x, int width)
        {
            return new TrayItem(name, "SystemTrayIcon", cls, x, width);
        }

        private static List<TrayItem> Laptop(string network, string volume, string battery, string clock, bool bell)
        {
            List<TrayItem> items = new List<TrayItem>();
            items.Add(new TrayItem("", "TaskbarFrame", "Taskbar.TaskbarFrameAutomationPeer", 0, 1920));
            items.Add(new TrayItem("Start", "StartButton", "ToggleButton", 700, 44));
            items.Add(new TrayItem("Battery report - Notepad - 1 running window", "Appid: notepad", "Taskbar.TaskListButtonAutomationPeer", 744, 44));
            items.Add(B("Show Hidden Icons", "SystemTray.NormalButton", 1560, 32));
            items.Add(new TrayItem("Headset Battery: 80%", "NotifyItemIcon", "SystemTray.NormalButton", 1592, 32));
            items.Add(B("ENG IN", "SystemTray.NormalButton", 1624, 52));
            items.Add(B(network, "SystemTray.OmniButtonLeft", 1676, 28));
            items.Add(B(volume, battery != null ? "SystemTray.OmniButtonCenter" : "SystemTray.OmniButtonRight", 1704, 28));
            if (battery != null) items.Add(B(battery, "SystemTray.OmniButtonRight", 1732, 66));
            if (bell)
            {
                items.Add(B(clock, "SystemTray.OmniButtonLeft", 1798, 74));
                items.Add(B("Notifications", "SystemTray.OmniButtonRight", 1872, 28));
            }
            else items.Add(B(clock, "SystemTray.OmniButton", 1798, 102));
            items.Add(B("Show Desktop", "SystemTray.ShowDesktopButton", 1908, 12));
            return items;
        }

        private static void Check(List<string> report, ref int failures, string what, TrayPick pick, int wantedLeft, int wantedWidth)
        {
            Rectangle spot = pick.Spot;
            bool ok = wantedLeft < 0 ? pick.Item == null : (pick.Item != null && spot.Left == wantedLeft && spot.Width == wantedWidth);
            if (!ok) failures++;
            report.Add((ok ? "PASS  " : "FAIL  ") + what + ": " + pick.How + (pick.Item != null ? " at x " + spot.Left + ", width " + spot.Width : ""));
        }

        public static int SelfTest(List<string> report)
        {
            int failures = 0;
            const string net = "Network Home\nInternet access", vol = "Volume Speakers (Realtek(R) Audio): 40%", clock = "Clock 8:50 PM\n12/28/2026";

            Check(report, ref failures, "English, own button, label and tooltip", Pick(Laptop(net, vol, "Battery Battery status: fully charged 100%", clock, true), "Battery", 100, true), 1732, 66);
            Check(report, ref failures, "English, own button, tooltip only", Pick(Laptop(net, vol, "Battery status: 62% available (plugged in)", clock, true), "Battery", 62, true), 1732, 66);
            Check(report, ref failures, "English, own button, label Power", Pick(Laptop(net, vol, "Power Battery status: 3 hr 20 min (62%) remaining", clock, false), "Battery", 62, true), 1732, 66);
            Check(report, ref failures, "English, no battery button (desktop PC)", Pick(Laptop(net, "Volume Speakers: 100%", null, clock, true), "Battery", 100, true), -1, 0);
            Check(report, ref failures, "German, clock and bell", Pick(Laptop("Netzwerk Zuhause\nInternetzugriff", "Lautst\u00E4rke Lautsprecher: 40 %", "Akku Akkustatus: 85 % verbleibend", "Uhr 20:50\n28.12.2026", true), "Battery", 85, false), 1732, 66);
            Check(report, ref failures, "German, volume shows the same number", Pick(Laptop("Netzwerk Zuhause", "Lautst\u00E4rke Lautsprecher: 85 %", "Akku Akkustatus: 85 % verbleibend", "Uhr 20:50", true), "Battery", 85, false), 1732, 66);
            Check(report, ref failures, "German, clock and bell in one button", Pick(Laptop("Netzwerk Zuhause", "Lautst\u00E4rke Lautsprecher: 40 %", "Akku Akkustatus: 84 % verbleibend", "Uhr 20:50", false), "Battery", 85, false), 1732, 66);
            Check(report, ref failures, "German, number does not match", Pick(Laptop("Netzwerk Zuhause", "Lautst\u00E4rke Lautsprecher: 40 %", "Akku Akkustatus: 60 % verbleibend", "Uhr 20:50", true), "Battery", 85, false), -1, 0);

            List<TrayItem> hidden = Laptop("Netzwerk Zuhause", "Lautst\u00E4rke Lautsprecher: 40 %", "Akku", "Uhr 20:50", true);
            hidden.Add(new TrayItem("85 %", "BatteryTextBlock", "TextBlock", 1760, 30));
            Check(report, ref failures, "German, name without a number, the number beside the icon is listed", Pick(hidden, "Battery", 85, false), 1732, 66);

            List<TrayItem> old = new List<TrayItem>();
            old.Add(B("Show Hidden Icons", "SystemTray.NormalButton", 1560, 32));
            old.Add(B("Network Home\nInternet access\nSpeakers (Realtek(R) Audio): 67%\nBattery status: 85% remaining", "SystemTray.OmniButton", 1600, 96));
            old.Add(B("Clock 8:50 PM", "SystemTray.OmniButton", 1696, 102));
            Check(report, ref failures, "English, older Windows 11, shared button", Pick(old, "Battery", 85, true), 1664, 32);
            old[1].Box = new Rectangle(1570, 1032, 126, 48);
            old.Add(new TrayItem("85%", "BatteryTextBlock", "TextBlock", 1658, 30));
            Check(report, ref failures, "English, shared button with the number shown", Pick(old, "Battery", 85, true), 1630, 66);

            // what the build machine's own taskbar contained on 28 December 2026 (Windows Server 2025, no battery)
            List<TrayItem> server = new List<TrayItem>();
            server.Add(new TrayItem("", "", "TrayNotifyWnd", 790, 234));
            server.Add(B("Show Hidden Icons", "SystemTray.NormalButton", 790, 32));
            server.Add(new TrayItem("Azure Arc", "NotifyItemIcon", "SystemTray.NormalButton", 822, 32));
            server.Add(B("Network Network\nInternet access\n\nEthernet 4\nNo internet access", "SystemTray.AccentButton", 854, 28));
            server.Add(B("Volume No audio device is installed", "SystemTray.OmniButtonRight", 882, 28));
            server.Add(B("Clock 3:26 PM\n12/28/2026", "SystemTray.OmniButtonLeft", 910, 74));
            server.Add(B("Notifications No new notifications (Do not disturb on)", "SystemTray.OmniButtonRight", 984, 28));
            server.Add(B("Show Desktop", "SystemTray.ShowDesktopButton", 1012, 12));
            Check(report, ref failures, "build machine, looking for Network", Pick(server, "Network", 100, true), 854, 28);
            Check(report, ref failures, "build machine, looking for Battery", Pick(server, "Battery", 100, true), -1, 0);
            Check(report, ref failures, "build machine, another language", Pick(server, "Battery", 100, false), -1, 0);

            // Windows 10 keeps its tray buttons in an old-style area and names them by their tooltip
            List<TrayItem> ten = new List<TrayItem>();
            ten.Add(new TrayItem("", "", "TrayNotifyWnd", 1600, 320));
            ten.Add(new TrayItem("Battery saver settings - Settings", "", "", 300, 48));
            ten.Add(new TrayItem("Speakers: 40%", "", "", 1700, 24));
            ten.Add(new TrayItem("Battery status: 85% remaining", "", "", 1724, 24));
            Check(report, ref failures, "Windows 10 style", Pick(ten, "Battery", 85, true), 1724, 24);

            Check(report, ref failures, "empty taskbar", Pick(new List<TrayItem>(), "Battery", 50, true), -1, 0);
            if (!HasNumber("3 hr 20 min (62%) remaining", 62) || HasNumber("Speakers: 40 %", 85) || HasNumber("2026", 26) || !HasNumber("85 %", 84))
            {
                failures++;
                report.Add("FAIL  reading numbers out of names");
            }
            else report.Add("PASS  reading numbers out of names");
            return failures;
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

        // the battery that sits on the Windows battery icon
        private readonly string coverWord;       // how the Windows icon's name starts
        private readonly bool coverTest;         // the build's test may cover another icon
        private StickerWindow cover;
        private Rectangle coverSlot = Rectangle.Empty;   // the part of the taskbar it takes up (full taskbar height)
        private Color coverBack = Color.FromArgb(32, 32, 32);
        private string coverKey = "";
        private bool coverFound;                 // Windows said where its battery icon is
        private bool coverByHand;                // the person places it instead
        private bool locating, barWasShowing, hintShown;
        private int tick, nextLook, lastFullLook, misses;
        private const int Patience = 50;         // looks (0.6 s apart) before giving up on finding the icon
        private IntPtr foregroundHook = IntPtr.Zero;
        private Native.WinEventProc foregroundCallback;
        private EventWaitHandle quitSignal;
        private RegisteredWaitHandle quitWait;

        public TrayApp(bool demo)
        {
            settings = Settings.Load();
            string testName = Environment.GetEnvironmentVariable("VOLTLINGS_COVER_NAME");
            coverTest = !string.IsNullOrEmpty(testName);
            coverWord = coverTest ? testName : "Battery";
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
            foregroundCallback = delegate { KeepCoverInFront(); };
            foregroundHook = Native.SetWinEventHook(0x0003, 0x0003, IntPtr.Zero, foregroundCallback, 0, 0, 2);

            // A newer copy asks this one to step aside by setting this signal (see Program.TakeOver).
            try
            {
                quitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, Program.QuitSignal);
                quitWait = ThreadPool.RegisterWaitForSingleObject(quitSignal, delegate { ui.Post(delegate { Quit(); }, null); }, null, -1, true);
            }
            catch (Exception ex)
            {
                Log.Write(ex);
            }
            Startup.FollowThisCopy();

            if (settings.Widget) ShowSticker();

            if (settings.FirstRun)
            {
                settings.Save();
                notify.ShowBalloonTip(
                    9000,
                    "Voltlings is running",
                    battery.HasBattery
                        ? "Your hero now sits on the battery icon in the taskbar. To change it, click the ^ arrow near the clock and right-click the hero there."
                        : "Your hero is in the corner of the screen. Right-click it for heroes and options. Its icon is under the ^ arrow near the clock.",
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
            if (cover != null && cover.Visible) PaintCover(false);
            nextLook = tick; // the Windows icon may have changed width with the number, so look where it is now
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
            tick++;
            bool fullScreen = FullScreenInFront();

            if (settings.Widget && sticker != null)
            {
                if (fullScreen && sticker.Visible) sticker.Hide();
                else if (!fullScreen && !sticker.Visible) ShowSticker();
            }

            Rectangle bar;
            bool showing = WantCover() && Taskbar.Showing(out bar);
            if (showing && !barWasShowing)
            {
                nextLook = tick; // the taskbar just came back: look straight away
                misses = 0;
            }
            barWasShowing = showing;
            if (!showing)
            {
                HideCover();
                return;
            }

            if (settings.CoverManual || coverByHand) PlaceByHand(); // keeps it in line when the taskbar changes
            if (!settings.CoverManual && tick >= nextLook)
            {
                // Cheap looks twice a second follow the icon when the tray shifts; a full look every
                // 12 seconds makes sure it is still the right item. While nothing has been found yet,
                // every look is a full one, so those slow down after the first half minute.
                bool full = !coverFound || tick - lastFullLook >= 40;
                if (full) lastFullLook = tick;
                nextLook = tick + (coverFound || misses < Patience ? 2 : 100);
                Locate(full);
            }

            if (coverSlot.IsEmpty) return;
            if (!TaskbarInFront()) HideCover();
            else if (tick % 2 == 0 || cover == null || !cover.Visible) PaintCover(false);
            else cover.Raise();
        }

        // ---- the battery on the Windows battery icon ----
        //
        // Windows has no way for an app to change its own battery icon. So a small window with the
        // hero sits exactly on top of it, above the taskbar, and lets clicks pass through to Windows.
        // Windows is asked where its icon is (see Taskbar). If it can't say, or the person prefers,
        // the small battery is dragged into place by hand and locked there.

        private bool WantCover()
        {
            return settings.Cover && (battery.HasBattery || coverTest);
        }

        private void HideCover()
        {
            if (cover != null && cover.Visible) cover.Hide();
        }

        // True when the taskbar itself is what shows at the battery's spot. A full-screen video or game
        // puts itself in front of the taskbar, and a menu or panel may open over it; the battery must
        // not show through any of those, so it steps aside until the taskbar is in front again.
        private bool TaskbarInFront()
        {
            if (coverSlot.IsEmpty) return false;
            IntPtr at = Native.WindowFromPoint(new Native.POINT(coverSlot.Left + coverSlot.Width / 2, coverSlot.Top + coverSlot.Height / 2));
            if (at == IntPtr.Zero) return false;
            IntPtr top = Native.GetAncestor(at, 2); // the top-level window it belongs to
            if (top == IntPtr.Zero) top = at;
            if (cover != null && cover.IsHandleCreated && top == cover.Handle) return true; // being placed by hand
            return top == Taskbar.Handle();
        }

        private void KeepCoverInFront()
        {
            if (cover == null || !cover.Visible) return;
            if (TaskbarInFront()) cover.Raise();
            else cover.Hide();
        }

        private void Locate(bool full)
        {
            if (locating) return;
            locating = true;
            string word = coverWord;
            int percent = Words.Percent(battery);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string how;
                Rectangle found = Taskbar.Find(word, percent, full, out how);
                ui.Post(delegate
                {
                    locating = false;
                    OnLocated(found);
                }, null);
            });
        }

        private void OnLocated(Rectangle found)
        {
            Rectangle bar;
            if (!WantCover() || settings.CoverManual || !Taskbar.Showing(out bar)) return;

            Rectangle slot = Rectangle.Intersect(new Rectangle(found.Left, bar.Top, found.Width, bar.Height), bar);
            if (!found.IsEmpty && slot.Width >= 8 && slot.Width <= bar.Height * 4)
            {
                misses = 0;
                coverFound = true;
                coverByHand = false;
                if (slot != coverSlot)
                {
                    coverSlot = slot;
                    PaintCover(true);
                }
                return;
            }

            misses++;
            if (coverFound && misses < 4) return; // one missed look is not enough to give up the spot
            coverFound = false;
            if (coverByHand) return;
            // Give Windows half a minute (it may still be starting) before asking the person to place it,
            // unless they have placed it before.
            if (misses < Patience && settings.CoverRight == int.MinValue)
            {
                if (!coverSlot.IsEmpty)
                {
                    coverSlot = Rectangle.Empty;
                    HideCover();
                }
                return;
            }
            PlaceByHand();
            if (!hintShown && settings.CoverRight == int.MinValue)
            {
                hintShown = true;
                notify.ShowBalloonTip(
                    15000,
                    "Put the hero on the battery icon",
                    "Voltlings could not find the Windows battery icon by itself. Drag the small hero in the taskbar onto it, then right-click the hero and choose \"Lock the taskbar battery in place\".",
                    ToolTipIcon.None);
            }
        }

        // Where the battery goes when it is placed by hand: a spot measured from the taskbar's right
        // end, so it stays beside the clock when the screen changes size.
        private Rectangle ManualSlot(Rectangle bar)
        {
            float unit = bar.Height / 48f;
            if (settings.CoverWide < 0) settings.CoverWide = Power.PercentShownByWindows() ? 1 : 0;
            int width = (int)Math.Round((settings.CoverWide == 1 ? 66 : 30) * unit);
            // first guess: just left of the clock and the notification bell, where Windows 11 puts its battery
            int fromRight = settings.CoverRight != int.MinValue ? settings.CoverRight : (int)Math.Round(116 * unit) + width;
            int x = Math.Max(bar.Left, Math.Min(bar.Right - width, bar.Right - fromRight));
            return new Rectangle(x, bar.Top, width, bar.Height);
        }

        private void PlaceByHand()
        {
            Rectangle bar;
            if (!Taskbar.Showing(out bar)) return;
            if (Control.MouseButtons != MouseButtons.None && coverByHand && !settings.CoverLocked) return; // it may be mid-drag
            Rectangle slot = ManualSlot(bar);
            bool changed = !coverByHand || slot != coverSlot;
            coverByHand = true;
            coverFound = false;
            coverSlot = slot;
            if (changed) PaintCover(true);
        }

        private static bool SameColor(Color a, Color b)
        {
            return Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) <= 3;
        }

        // Draws the battery and puts it in its slot. Unless `force` is set, nothing is redrawn while
        // the hero, the charge, the slot and the taskbar's colour are all unchanged.
        private void PaintCover(bool force)
        {
            Rectangle bar;
            if (!WantCover() || coverSlot.IsEmpty || !Taskbar.Showing(out bar) || !TaskbarInFront())
            {
                HideCover();
                return;
            }
            if (cover == null)
            {
                cover = new StickerWindow();
                cover.Text = "Voltlings taskbar battery";
                cover.Moved += delegate
                {
                    Rectangle now;
                    if (!coverByHand || !Taskbar.Showing(out now)) return;
                    settings.CoverRight = now.Right - cover.Left;
                    settings.Save();
                    coverSlot = ManualSlot(now);
                    PaintCover(true); // also puts it back in line with the taskbar
                };
                cover.MenuRequested += delegate { menu.Show(Cursor.Position); };
            }

            // The taskbar's colour is read from the screen just above the painted band, so the band
            // blends in, also when the taskbar is see-through, changes theme or lights up under the mouse.
            Color sampled;
            if (Painter.Sample(Painter.BadgeSampleStrip(coverSlot), out sampled) && !SameColor(sampled, coverBack)) coverBack = sampled;

            Hero hero = CurrentHero();
            bool clickThrough = !coverByHand || settings.CoverLocked;
            if (!clickThrough && !force && cover.Visible && Control.MouseButtons != MouseButtons.None)
            {
                cover.Raise(); // it may be mid-drag: leave it where the person is holding it
                return;
            }
            string key = coverSlot + "|" + hero.Id + "|" + settings.Palette + "|" + Words.Percent(battery) + "|" + Painter.FrameFor(battery) + "|" + coverBack.ToArgb() + "|" + clickThrough;
            if (force || key != coverKey || !cover.Visible)
            {
                coverKey = key;
                using (Bitmap bitmap = Painter.TaskbarBadge(coverSlot.Size, hero, battery, settings.Palette, coverBack))
                {
                    cover.Location = coverSlot.Location;
                    cover.SetBitmap(bitmap);
                }
                cover.SetClickThrough(clickThrough);
            }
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
                nextLook = tick;
                lastFullLook = tick - 40; // the taskbar moved or changed size: read it afresh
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
            if (settings.Cover && coverByHand && !settings.CoverLocked && (battery.HasBattery || coverTest))
            {
                // while the taskbar battery is being placed by hand, the next step comes first
                ToolStripMenuItem lockNow = new ToolStripMenuItem("Lock the taskbar battery in place");
                lockNow.Click += delegate { ToggleCoverLock(); };
                menu.Items.Add(lockNow);
            }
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

            if (battery.HasBattery || coverTest)
            {
                ToolStripMenuItem taskbar = new ToolStripMenuItem("Taskbar battery");

                ToolStripMenuItem coverItem = new ToolStripMenuItem("Show on the Windows battery icon");
                coverItem.Checked = settings.Cover;
                coverItem.Click += delegate
                {
                    settings.Cover = !settings.Cover;
                    settings.Save();
                    nextLook = tick;
                    misses = 0;
                    if (!settings.Cover) HideCover();
                };
                taskbar.DropDownItems.Add(coverItem);

                ToolStripMenuItem handItem = new ToolStripMenuItem("Place it by hand");
                handItem.Checked = coverByHand;
                handItem.Enabled = settings.Cover;
                handItem.Click += delegate
                {
                    Rectangle bar;
                    if (!coverByHand)
                    {
                        // start from where it is now, unlocked, so it can be nudged
                        if (!coverSlot.IsEmpty && Taskbar.Showing(out bar))
                        {
                            settings.CoverRight = bar.Right - coverSlot.Left;
                            settings.CoverWide = coverSlot.Width > bar.Height ? 1 : 0;
                        }
                        settings.CoverManual = true;
                        settings.CoverLocked = false;
                        settings.Save();
                        PlaceByHand();
                        PaintCover(true);
                    }
                    else
                    {
                        settings.CoverManual = false;
                        settings.Save();
                        coverByHand = false;
                        coverSlot = Rectangle.Empty;
                        HideCover();
                        misses = 0;
                        nextLook = tick;
                    }
                };
                taskbar.DropDownItems.Add(handItem);

                if (coverByHand && settings.Cover)
                {
                    ToolStripMenuItem lockItem = new ToolStripMenuItem(settings.CoverLocked ? "Unlock it to move it" : "Lock it in place");
                    lockItem.Click += delegate { ToggleCoverLock(); };
                    taskbar.DropDownItems.Add(lockItem);

                    ToolStripMenuItem wideItem = new ToolStripMenuItem("Leave room for the number");
                    wideItem.Checked = !coverSlot.IsEmpty && coverSlot.Width > coverSlot.Height;
                    wideItem.Click += delegate
                    {
                        settings.CoverWide = wideItem.Checked ? 0 : 1;
                        settings.Save();
                        PlaceByHand();
                    };
                    taskbar.DropDownItems.Add(wideItem);
                }
                menu.Items.Add(taskbar);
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

        private void ToggleCoverLock()
        {
            settings.CoverLocked = !settings.CoverLocked;
            if (settings.CoverLocked && settings.CoverRight == int.MinValue)
            {
                Rectangle bar;
                if (!coverSlot.IsEmpty && Taskbar.Showing(out bar)) settings.CoverRight = bar.Right - coverSlot.Left;
            }
            settings.Save();
            PaintCover(true);
        }

        private void Quit()
        {
            timer.Stop();
            watch.Stop();
            if (quitWait != null) quitWait.Unregister(null);
            if (quitSignal != null) quitSignal.Close();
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

                // The taskbar battery, drawn over a stand-in for the Windows icon (a plain battery shape and
                // "100%") on dark, tinted and light taskbars of three heights. The first slot of each row is
                // left uncovered for comparison; in the others no trace of the stand-in should remain.
                Color[] bars = { Color.FromArgb(0x1C, 0x1C, 0x1C), Color.FromArgb(0x2A, 0x24, 0x3A), Color.FromArgb(0xF3, 0xF3, 0xF3) };
                int[] heights = { 48, 60, 72 };
                string[] badgeIds = { "citro", "mocha", "kelvin", "tizzy", "relay", "lumen" };
                int sheetHeight = 10;
                foreach (int h in heights) sheetHeight += (h + 10) * bars.Length;
                using (Bitmap sheet = new Bitmap(1180, sheetHeight, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(sheet))
                {
                    Painter.Quality(g);
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.Clear(Color.FromArgb(0x70, 0x70, 0x70));
                    int y = 10;
                    foreach (int h in heights)
                    {
                        float unit = h / 48f;
                        foreach (Color bar in bars)
                        {
                            bool dark = bar.GetBrightness() < 0.55f;
                            Color glyph = dark ? Color.White : Color.Black;
                            using (SolidBrush strip = new SolidBrush(bar))
                            using (Pen edge = new Pen(dark ? Color.FromArgb(0x3A, 0x3A, 0x3A) : Color.FromArgb(0xD0, 0xD0, 0xD0)))
                            {
                                g.FillRectangle(strip, 0, y, sheet.Width, h);
                                g.DrawLine(edge, 0, y, sheet.Width, y);
                            }
                            int x = 12;
                            for (int i = -1; i < states.Length * 2; i++)
                            {
                                bool wide = i < 0 || i % 2 == 1;
                                int w = (int)Math.Round((wide ? 66 : 28) * unit);
                                // the stand-in for what Windows draws
                                using (SolidBrush ink = new SolidBrush(glyph))
                                using (Pen pen = new Pen(glyph, Math.Max(1f, unit)))
                                using (Font font = new Font("Segoe UI", 12f * unit, FontStyle.Regular, GraphicsUnit.Pixel))
                                {
                                    float gx = x + 6 * unit, gy = y + h / 2f - 5 * unit;
                                    g.DrawRectangle(pen, gx, gy, 18 * unit, 10 * unit);
                                    g.FillRectangle(ink, gx + 2 * unit, gy + 2 * unit, 14 * unit, 6 * unit);
                                    if (wide) g.DrawString("100%", font, ink, gx + 21 * unit, y + h / 2f - 8.5f * unit);
                                }
                                if (i >= 0)
                                {
                                    int n = i / 2;
                                    using (Bitmap badge = Painter.TaskbarBadge(new Size(w, h), Assets.Find(badgeIds[n % badgeIds.Length]), states[n], n % 3 == 2 ? "hero" : "auto", bar))
                                    {
                                        g.DrawImageUnscaled(badge, x, y);
                                    }
                                }
                                x += w + (int)(14 * unit);
                            }
                            y += h + 10;
                        }
                    }
                    sheet.Save(Path.Combine(folder, "badge.png"), ImageFormat.Png);
                }

                // the logic that picks the battery out of the taskbar's contents
                List<string> checks = new List<string>();
                int failed = Taskbar.SelfTest(checks);
                checks.Insert(0, failed == 0 ? "all checks passed" : failed + " check(s) FAILED");
                File.WriteAllLines(Path.Combine(folder, "pick-tests.txt"), checks.ToArray());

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
                    "works in real screen pixels (dpi aware): " + Native.IsProcessDPIAware(),
                    "small icon: " + SystemInformation.SmallIconSize,
                    "battery percent raw: " + status.BatteryLifePercent.ToString(CultureInfo.InvariantCulture),
                    "charge status: " + status.BatteryChargeStatus,
                    "line status: " + status.PowerLineStatus,
                    "seconds left: " + status.BatteryLifeRemaining,
                    "read as: level " + now.Level.ToString(CultureInfo.InvariantCulture) + ", plugged " + now.Plugged + ", has battery " + now.HasBattery,
                    "tooltip: " + Words.Tooltip(Assets.Find("citro"), now),
                    "headline: " + Words.Headline(Assets.Find("citro"), State(0.15f, false)) + " " + Words.Detail(State(0.15f, false)),
                    "windows shows the percentage beside its icon: " + Power.PercentShownByWindows(),
                });
                return failed == 0 ? 0 : 2;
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
        public const string QuitSignal = "Voltlings.Tray.Quit";
        private const string OneCopy = "Voltlings.Tray.SingleInstance";

        private static bool Wait(Mutex mutex, int milliseconds)
        {
            try
            {
                return mutex.WaitOne(milliseconds);
            }
            catch (AbandonedMutexException)
            {
                return true; // the other copy ended without letting go; it is ours now
            }
        }

        // Another copy is already running, most likely an older version that the person is replacing.
        // The copy started last wins: ask the other one to quit, and stop it if it does not answer
        // (the first release did not know how to be asked).
        private static bool TakeOver(Mutex mutex)
        {
            try
            {
                EventWaitHandle quit;
                if (EventWaitHandle.TryOpenExisting(QuitSignal, out quit))
                {
                    using (quit)
                    {
                        quit.Set();
                    }
                    if (Wait(mutex, 3000)) return true;
                }
                Process me = Process.GetCurrentProcess();
                foreach (Process other in Process.GetProcesses())
                {
                    try
                    {
                        if (other.Id == me.Id || other.SessionId != me.SessionId) continue;
                        if (!other.ProcessName.StartsWith("Voltlings", StringComparison.OrdinalIgnoreCase)) continue;
                        other.Kill();
                        other.WaitForExit(3000);
                    }
                    catch
                    {
                        // not ours to stop, or already gone
                    }
                }
                return Wait(mutex, 4000);
            }
            catch (Exception ex)
            {
                Log.Write(ex);
                return false;
            }
        }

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
            using (Mutex mutex = new Mutex(true, OneCopy, out first))
            {
                if (!first && !TakeOver(mutex)) return 0;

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
                finally
                {
                    try
                    {
                        mutex.ReleaseMutex();
                    }
                    catch
                    {
                        // not held
                    }
                }
            }
            return 0;
        }
    }
}
