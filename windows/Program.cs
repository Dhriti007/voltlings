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
//   Voltlings.exe --picture-test DIR [FILES]  make heroes of picture files (or of two samples) and draw them into DIR, then quit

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
using System.Text.RegularExpressions;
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
        public Color Stage, Signature, Skin;

        // Where the face is in the hero's 100 x 100 box, from the top. And for the few heroes that
        // stand differently when they look over a battery: their row in faces_peek.png.
        public float Face = 56f;
        public int PeekRow = -1;

        // A picture that the person added themselves (see Pictures): the file it is kept in, or the
        // picture itself while it has no file, whether a plain background was taken away, and the
        // part of its 100 x 100 box that small icons show (all of it).
        public bool IsPicture, CutOut;
        public string File;
        public Bitmap Pixels;
        public float FocusX = 50f, FocusY = 51f, FocusSize = Pictures.WholeSize;

        public float FaceY
        {
            get { return IsPicture ? FocusY : Face; }
        }

        // A drawn hero puts its paws on the edge of the battery it looks over. A picture has none.
        public bool Paws
        {
            get { return !IsPicture; }
        }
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
        public string Style = "sidekick";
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
                        case "style": s.Style = Painter.KnownStyle(value); break;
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
                    "style=" + Style,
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
        private static Bitmap peekFaces;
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
                    h.Skin = p.Length > 6 ? ColorTranslator.FromHtml(p[6]) : h.Signature;
                    if (p.Length > 7) h.Face = Number(p[7]);
                    if (p.Length > 8) h.PeekRow = int.Parse(p[8], CultureInfo.InvariantCulture);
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

        // The caller disposes the returned pictures. `peek` asks for the hero as it looks over a
        // battery: a few heroes lower their arms for that, the others stand as they always do.
        public static Bitmap Face(Hero hero, int frame, bool peek = false)
        {
            if (hero.IsPicture) return Pictures.Face(hero, frame);
            if (peek && hero.PeekRow >= 0)
            {
                if (peekFaces == null) peekFaces = LoadBitmap("faces_peek.png");
                return peekFaces.Clone(new Rectangle(frame * FaceCell, hero.PeekRow * FaceCell, FaceCell, FaceCell), PixelFormat.Format32bppArgb);
            }
            return faces.Clone(new Rectangle(frame * FaceCell, hero.Index * FaceCell, FaceCell, FaceCell), PixelFormat.Format32bppArgb);
        }

        public static Bitmap Body(Hero hero, int frame, bool peek = false)
        {
            if (hero.IsPicture) return Pictures.Body(hero, frame);
            string sheet = hero.Id + (peek && hero.PeekRow >= 0 ? "_peek" : "");
            if (bodyId != sheet)
            {
                // Only the current hero's sheet stays in memory.
                if (bodySheet != null) bodySheet.Dispose();
                bodySheet = LoadBitmap("body_" + sheet + ".png");
                bodyId = sheet;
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

        // The battery shapes, as the browser extension has them (extension/lib/scenes.js).
        public static readonly string[][] Styles =
        {
            new[] { "sidekick", "Sidekick" },
            new[] { "peek", "Peekaboo" },
            new[] { "halo", "Halo" },
            new[] { "health", "Health bar" },
        };

        public static string KnownStyle(string style)
        {
            foreach (string[] pair in Styles)
            {
                if (pair[0] == style) return style;
            }
            return "sidekick";
        }

        private static float Level(Battery b)
        {
            return Math.Max(0f, Math.Min(1f, b.Level));
        }

        private static void Outline(Graphics g, float x, float y, float w, float h, float r, float width)
        {
            using (GraphicsPath outline = RoundRect(x, y, w, h, r))
            using (Pen pen = new Pen(Ink, width))
            {
                pen.LineJoin = LineJoin.Round;
                g.DrawPath(pen, outline);
            }
        }

        private static void Oval(Graphics g, Color color, float cx, float cy, float rx, float ry, float ink)
        {
            using (SolidBrush brush = new SolidBrush(color))
            {
                g.FillEllipse(brush, cx - rx, cy - ry, 2f * rx, 2f * ry);
            }
            if (ink <= 0f) return;
            using (Pen pen = new Pen(Ink, ink))
            {
                g.DrawEllipse(pen, cx - rx, cy - ry, 2f * rx, 2f * ry);
            }
        }

        // A ring around (cx, cy) that empties clockwise from the top: ink, the empty track, and the
        // part that is still full.
        private static void Ring(Graphics g, float cx, float cy, float r, float ink, float width, float level, Color colour, float least)
        {
            RectangleF box = new RectangleF(cx - r, cy - r, 2f * r, 2f * r);
            using (Pen pen = new Pen(Ink, ink))
            {
                g.DrawEllipse(pen, box);
            }
            using (Pen pen = new Pen(ColorTranslator.FromHtml("#ECEAF4"), width))
            {
                g.DrawEllipse(pen, box);
            }
            if (level <= 0.004f) return;
            using (Pen pen = new Pen(colour, width))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                if (level >= 0.999f) g.DrawEllipse(pen, box);
                else g.DrawArc(pen, box, -90f, Math.Max(level * 360f, least));
            }
        }

        // The tray icon, in the battery shape that was picked. It is 16 to 32 pixels, so each shape
        // is cut down to what can still be told apart there, the same way as the extension's toolbar
        // icon: the face with a level bar underneath, the face looking over the edge of a small
        // battery, the face in a ring that empties clockwise, and the face with five blocks of charge.
        public static Bitmap TrayIcon(int size, Hero hero, Battery b, string palette, string style)
        {
            Bitmap bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                Quality(g);
                g.Clear(Color.Transparent);
                Color colour = FillColor(b, palette, hero);
                float level = Level(b), k = size / 100f;
                int frame = FrameFor(b);
                if (style == "halo")
                {
                    HaloIcon(g, size, hero, frame, level, colour);
                    g.ScaleTransform(k, k);
                }
                else
                {
                    using (Bitmap face = Assets.Face(hero, frame, style == "peek"))
                    {
                        Draw(g, face, 0, 0, size, size);
                    }
                    if (style == "health") BlockStrip(g, size, level, colour);
                    g.ScaleTransform(k, k);
                    if (style == "peek")
                    {
                        Fill(g, Ink, 91, 69, 8, 17, 3);
                        Fill(g, Color.White, 4, 59, 86, 37, 11);
                        if (level > 0.01f) Fill(g, colour, 11.5f, 66.5f, Math.Max(71f * level, 9f), 22, 5);
                        Outline(g, 4, 59, 86, 37, 11, 7f);
                        if (hero.Paws)
                        {
                            Oval(g, hero.Skin, 32f, 59.5f, 7.5f, 6f, 4f);
                            Oval(g, hero.Skin, 62f, 59.5f, 7.5f, 6f, 4f);
                        }
                    }
                    else if (style != "health")
                    {
                        Fill(g, Ink, 1, 74, 98, 25, 10);
                        Fill(g, Color.White, 6, 79, 88, 15, 6);
                        if (b.Level > 0.01f) Fill(g, colour, 6, 79, Math.Max(88f * b.Level, 9f), 15, 6);
                    }
                }
                // (The face pictures have no bolt in them: it goes on top of every shape.)
                if (b.Plugged) Pictures.Bolt(g, 17f, 21f, 1.7f, 2.2f, 0f, false);
            }
            return bitmap;
        }

        // The face in a ring. The face pictures are made for a level bar underneath: 1.38 times life
        // size with the face at (50, 38), and a picture of one's own 73 wide around (50, 36.5). In
        // the ring a face is 1.26 times life size, a little under the middle, and a picture fills it.
        // The round cut is made by filling a circle with the picture, which gives it a smooth edge.
        private static void HaloIcon(Graphics g, int size, Hero hero, int frame, float level, Color colour)
        {
            const float R = 35f;
            float k = size / 100f;
            float s = hero.IsPicture ? 2f * R / 73f : 2f * R * 1.8f / 100f / 1.38f;
            float faceY = hero.IsPicture ? 36.5f : 38f, at = hero.IsPicture ? 50f : 50f + R * 0.08f;
            using (Bitmap inner = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            {
                using (Graphics ig = Graphics.FromImage(inner))
                {
                    Quality(ig);
                    ig.Clear(hero.Stage);
                    using (Bitmap face = Assets.Face(hero, frame))
                    {
                        Draw(ig, face, (50f - 50f * s) * k, (at - faceY * s) * k, 100f * s * k, 100f * s * k);
                    }
                }
                using (TextureBrush picture = new TextureBrush(inner))
                {
                    g.FillEllipse(picture, (50f - R) * k, (50f - R) * k, 2f * R * k, 2f * R * k);
                }
            }
            GraphicsState before = g.Save();
            g.ScaleTransform(k, k);
            Ring(g, 50f, 50f, 42f, 16f, 12f, level, colour, 10f);
            g.Restore(before);
        }

        // Five blocks of charge on an ink strip along the bottom of an icon of `size` pixels. The
        // blocks, the gaps between them and the strip are whole pixels, so they stay sharp at every
        // size a tray icon can have.
        private static void BlockStrip(Graphics g, int size, float level, Color colour)
        {
            const int blocks = 5;
            int strip = Math.Max(4, (int)Math.Round(size * 0.25f)), pad = Math.Max(1, strip / 4);
            int gap = Math.Max(1, (int)Math.Round(size / 16f)), wide = Math.Max(1, (size - gap * (blocks - 1)) / blocks);
            int left = (size - wide * blocks - gap * (blocks - 1)) / 2, top = size - strip + pad, high = strip - 2 * pad;
            Fill(g, Ink, 0, size - strip, size, strip, strip * 0.36f);
            // plain rectangles on whole pixels, with no smoothing that could run into the gaps
            SmoothingMode smoothing = g.SmoothingMode;
            PixelOffsetMode offset = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.None;
            using (SolidBrush empty = new SolidBrush(ColorTranslator.FromHtml("#5A5468")))
            using (SolidBrush full = new SolidBrush(colour))
            {
                for (int i = 0; i < blocks; i++)
                {
                    int x = left + i * (wide + gap);
                    float part = Math.Max(0f, Math.Min(1f, level * blocks - i));
                    g.FillRectangle(empty, x, top, wide, high);
                    if (part > 0.04f) g.FillRectangle(full, x, top, Math.Max(1, (int)Math.Round(wide * part)), high);
                }
            }
            g.SmoothingMode = smoothing;
            g.PixelOffsetMode = offset;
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
        // the Windows icon; the hero's face in the chosen battery shape (and the number, when there is
        // room) go on top of that. Above and below the band the picture stays see-through.
        public static Bitmap TaskbarBadge(Size size, Hero hero, Battery b, string palette, Color back, string style)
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
                    using (Bitmap icon = TrayIcon(face, hero, b, palette, style))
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

        // How big each battery shape is, in drawing units (the sizes of extension/lib/scenes.js).
        public static SizeF SceneSize(string style)
        {
            switch (style)
            {
                case "peek": return new SizeF(170f, 156f);
                case "halo": return new SizeF(150f, 158f);
                case "health": return new SizeF(162f, 146f);
            }
            return new SizeF(SceneW, SceneH);
        }

        // The white sticker edge behind a battery cell, and the cell itself: white body, coloured
        // fill, ink outline and a small cap on the right.
        private static void CellEdge(Graphics g, float x, float y, float w, float h)
        {
            float r = Math.Min(16f, h / 2.6f);
            Fill(g, Color.White, x - 7.5f, y - 7.5f, w + 15f, h + 15f, r + 7.5f);
            Fill(g, Color.White, x + w + 1.5f - 5f, y + h / 2f - 15f, 18f, 30f, 8.5f);
        }

        private static void Cell(Graphics g, float x, float y, float w, float h, float level, Color colour)
        {
            float r = Math.Min(16f, h / 2.6f), fill = (w - 12f) * level;
            Fill(g, Color.White, x, y, w, h, r);
            if (fill > 0.5f)
            {
                float wide = Math.Max(fill, 7f);
                Fill(g, colour, x + 6f, y + 6f, wide, h - 12f, r - 5f);
                if (wide > 16f) Fill(g, Color.FromArgb(102, 255, 255, 255), x + 10f, y + 9.5f, wide - 8f, 4.5f, 2.25f);
            }
            Outline(g, x, y, w, h, r, 5f);
            Fill(g, Ink, x + w + 1.5f, y + h / 2f - 10f, 8f, 20f, 3.5f);
        }

        // A dark tag with the number on it, and its white edge.
        private static void Tag(Graphics g, string text, float x, float y, float w, float h, float digits, bool edge)
        {
            if (edge) Fill(g, Color.White, x - 5f, y - 5f, w + 10f, h + 10f, h / 2f + 5f);
            else
            {
                Fill(g, Ink, x, y, w, h, h / 2f);
                Digits(g, text, x + w / 2f, y + h / 2f, digits / 22f);
            }
        }

        // The hero and the battery in the chosen shape, as a sticker with a white edge. `k` is pixels
        // per drawing unit. The four shapes are the ones of the extension's popup, measure for measure.
        public static Bitmap Scene(Hero hero, Battery b, string palette, float k, string style)
        {
            SizeF units = SceneSize(style);
            int width = (int)Math.Ceiling(units.Width * k), height = (int)Math.Ceiling(units.Height * k);
            Bitmap bitmap = new Bitmap(Math.Max(1, width), Math.Max(1, height), PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                Quality(g);
                g.Clear(Color.Transparent);
                g.ScaleTransform(k, k);
                Color colour = FillColor(b, palette, hero);
                float level = Level(b);
                string text = Words.Percent(b) + "%";
                int frame = FrameFor(b);

                if (style == "peek")
                {
                    // The hero looks over the top of the battery, paws on the edge.
                    CellEdge(g, 12f, 88f, 136f, 56f);
                    using (Bitmap body = Assets.Body(hero, frame, true))
                    {
                        Draw(g, body, 30f - 6f, 67f - hero.FaceY - 6f, 112f, 112f);
                    }
                    Cell(g, 12f, 88f, 136f, 56f, level, colour);
                    if (hero.Paws)
                    {
                        Oval(g, hero.Skin, 60f, 88.5f, 6.5f, 5f, 3f);
                        Oval(g, hero.Skin, 100f, 88.5f, 6.5f, 5f, 3f);
                    }
                    Digits(g, text, 80f, 116f, 24f / 22f);
                }
                else if (style == "halo")
                {
                    // A ring around the hero that empties clockwise.
                    const float cx = 75f, cy = 72f, r = 58f;
                    using (Pen white = new Pen(Color.White, 27f))
                    {
                        g.DrawEllipse(white, cx - r, cy - r, 2f * r, 2f * r);
                    }
                    Tag(g, text, cx - 29f, 124f, 58f, 27f, 13.5f, true);
                    Ring(g, cx, cy, r, 17f, 11f, level, colour, 1f);
                    using (Bitmap body = Assets.Body(hero, frame))
                    {
                        Draw(g, body, cx - 39f - 6f * 0.78f, cy - 41.5f - 6f * 0.78f, 112f * 0.78f, 112f * 0.78f);
                    }
                    Tag(g, text, cx - 29f, 124f, 58f, 27f, 13.5f, false);
                }
                else if (style == "health")
                {
                    // A chunky five-block health bar under the hero, like a game.
                    const int blocks = 5;
                    for (int i = 0; i < blocks; i++) Fill(g, Color.White, 8f + i * 20f - 6.75f, 113f - 6.75f, 17f + 13.5f, 23f + 13.5f, 5f + 6.75f);
                    Tag(g, text, 110f, 112f, 44f, 25f, 11.5f, true);
                    using (Bitmap body = Assets.Body(hero, frame))
                    {
                        Draw(g, body, 30f - 6f, 2f - 6f, 112f, 112f);
                    }
                    for (int i = 0; i < blocks; i++)
                    {
                        float x = 8f + i * 20f, part = Math.Max(0f, Math.Min(1f, level * blocks - i));
                        Fill(g, Color.White, x, 113f, 17f, 23f, 5f);
                        if (part > 0.04f) Fill(g, colour, x + 3.5f, 116.5f, Math.Max(10f * part, 2.5f), 16f, 2.5f);
                        Outline(g, x, 113f, 17f, 23f, 5f, 3.5f);
                    }
                    Tag(g, text, 110f, 112f, 44f, 25f, 11.5f, false);
                }
                else
                {
                    // The hero stands beside a wide battery.
                    CellEdge(g, 112f, 32f, 118f, 50f);
                    using (Bitmap body = Assets.Body(hero, frame))
                    {
                        Draw(g, body, -2f, 0f, 112f, 112f);
                    }
                    Cell(g, 112f, 32f, 118f, 50f, level, colour);
                    Digits(g, text, 171f, 57f, 1f);
                }
            }
            return bitmap;
        }

        private static Font MakeFont(string family, float pixels, FontStyle style)
        {
            return new Font(family, Math.Max(1f, pixels), style, GraphicsUnit.Pixel);
        }

        // The card that opens when the tray icon is clicked. Designed 300 x 296 and scaled to fit.
        public static void Card(Graphics g, Size size, Hero hero, Battery b, string palette, string style)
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

                // as wide as the card allows; a tall shape as tall as the room above the words allows
                SizeF units = SceneSize(style);
                float k = Math.Min(262f * u / units.Width, 128f * u / units.Height);
                using (Bitmap scene = Scene(hero, b, palette, k, style))
                {
                    g.DrawImageUnscaled(scene, (int)((size.Width - scene.Width) / 2f), (int)(84f * u + (SceneH * 262f / SceneW * u - units.Height * k) / 2f));
                }

                g.DrawString(Words.Headline(hero, b), headFont, white, left, 210f * u);
                g.DrawString(Words.Detail(b), textFont, soft, left, 232f * u);
                g.DrawString("Right-click the hero in the taskbar for more.", hintFont, faint, left, 266f * u);
            }
        }
    }

    // ------------------------------------------------------------------ my pictures

    // Any picture as a hero. The person adds a picture file from the menu ("My pictures"). It is
    // looked at once: a plain background is taken away, the empty space around it is cut off, and
    // it is made smaller. The result is kept as a PNG file next to the settings, in
    // %AppData%\Voltlings\pictures, with its name and colours in pictures.txt. Nothing of it ever
    // leaves the computer.
    //
    // A picture cannot change its face, so it shows the mood with small signs: sparkles when the
    // battery is nearly full, a drop of sweat when it is low, and it loses its colour when it is
    // nearly out. The browser extension does the same thing in extension/lib/pictures.js, which
    // says more about each step.
    internal static class Pictures
    {
        public const string Pack = "mine";
        public const int Most = 60;

        private const int Work = 1024;   // a picture is brought down to this size before it is looked at
        private const int Side = 512;    // the longest side of the picture that is kept
        private const float BoxX = 50f, BoxY = 51f, BoxSize = 84f;   // where a picture sits in the hero's 100 x 100 box
        private const float EdgeUnits = 5f;                          // its white sticker edge, in the same units
        public const float WholeSize = BoxSize + 2f;                 // what small icons show: all of it

        private static readonly Color Sparkle = ColorTranslator.FromHtml("#FFE14D");
        private static readonly Color Sweat = ColorTranslator.FromHtml("#7FD8FF");

        private static readonly Dictionary<string, Bitmap> made = new Dictionary<string, Bitmap>();   // frames that were drawn before
        private static string openId;
        private static Bitmap open;   // the picture of the hero that was drawn last

        private static string Folder
        {
            get { return Settings.FileIn("pictures"); }
        }

        // ---- the list ----

        public static bool IsId(string id)
        {
            if (id == null || !id.StartsWith("pic-", StringComparison.Ordinal) || id.Length < 10 || id.Length > 16) return false;
            for (int i = 4; i < id.Length; i++)
            {
                char c = id[i];
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))) return false;
            }
            return true;
        }

        private static string NewId()
        {
            const string letters = "abcdefghijklmnopqrstuvwxyz0123456789";
            byte[] dice = Guid.NewGuid().ToByteArray();
            StringBuilder id = new StringBuilder("pic-");
            for (int i = 0; i < 8; i++) id.Append(letters[dice[i] % letters.Length]);
            return id.ToString();
        }

        public static int Count
        {
            get
            {
                int n = 0;
                foreach (Hero h in Assets.Heroes) if (h.IsPicture) n++;
                return n;
            }
        }

        // Reads pictures.txt and puts the pictures at the end of the heroes.
        public static void Load()
        {
            try
            {
                string list = Settings.FileIn("pictures.txt");
                if (!File.Exists(list)) return;
                foreach (string line in File.ReadAllLines(list, Encoding.UTF8))
                {
                    string[] p = line.Split('|');
                    if (p.Length < 4 || !IsId(p[0]) || Count >= Most) continue;
                    string file = Path.Combine(Folder, p[0] + ".png");
                    if (!File.Exists(file) || Assets.Find(p[0]).Id == p[0]) continue;
                    Hero h = new Hero();
                    h.Id = p[0];
                    h.Name = TidyName(p[1], "My picture");
                    h.Power = "Your own picture";
                    h.Pack = Pack;
                    h.IsPicture = true;
                    h.File = file;
                    try
                    {
                        h.Stage = ColorTranslator.FromHtml(p[2]);
                        h.Signature = ColorTranslator.FromHtml(p[3]);
                    }
                    catch
                    {
                        h.Stage = ColorTranslator.FromHtml("#3B2F7F");
                        h.Signature = ColorTranslator.FromHtml("#8B5CF6");
                    }
                    Assets.Heroes.Add(h);
                }
            }
            catch (Exception ex)
            {
                Log.Write(ex);
            }
        }

        private static void SaveList()
        {
            List<string> lines = new List<string>();
            foreach (Hero h in Assets.Heroes)
            {
                if (h.IsPicture && h.File != null) lines.Add(h.Id + "|" + h.Name + "|" + ColorTranslator.ToHtml(h.Stage) + "|" + ColorTranslator.ToHtml(h.Signature));
            }
            Directory.CreateDirectory(Folder);
            File.WriteAllLines(Settings.FileIn("pictures.txt"), lines.ToArray(), Encoding.UTF8);
        }

        // Adds a picture file as a hero. Throws when the file cannot be read as a picture.
        public static Hero Add(string path)
        {
            if (Count >= Most) throw new InvalidOperationException("Voltlings keeps " + Most + " pictures at most. Remove one to add another.");
            Hero h;
            using (Bitmap seen = Read(path))
            {
                h = Make(seen, FreshName(NameFrom(Path.GetFileName(path))));
            }
            Directory.CreateDirectory(Folder);
            h.File = Path.Combine(Folder, h.Id + ".png");
            h.Pixels.Save(h.File, ImageFormat.Png);
            h.Pixels.Dispose();
            h.Pixels = null;
            Assets.Heroes.Add(h);
            SaveList();
            return h;
        }

        public static void Remove(Hero hero)
        {
            if (!hero.IsPicture) return;
            Assets.Heroes.Remove(hero);
            Forget(hero.Id);
            try
            {
                SaveList();
                if (hero.File != null && File.Exists(hero.File)) File.Delete(hero.File);
            }
            catch (Exception ex)
            {
                Log.Write(ex);
            }
        }

        // Lets go of what was drawn of a picture.
        private static void Forget(string id)
        {
            List<string> keys = new List<string>(made.Keys);
            foreach (string key in keys)
            {
                if (!key.StartsWith(id + "|", StringComparison.Ordinal)) continue;
                made[key].Dispose();
                made.Remove(key);
            }
            if (openId == id)
            {
                if (open != null) open.Dispose();
                open = null;
                openId = null;
            }
        }

        // What cameras, phones and chats call a file: "IMG_20261230_101500", "WhatsApp Image 2026-12-30 at 10.15", "1000000018".
        private static readonly Regex Code = new Regex(@"\b(?=[0-9a-f]*\d)[0-9a-f]{8,}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex MadeUp = new Regex(@"\b(img|image|photo|picture|pic|dscn?|dscf|pxl|mvimg|scan|screen ?shot|whatsapp|wa|fb|signal|received|at|am|pm|edited|copy|unnamed|download|file)\d*\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // "my_dog-2.final.PNG" becomes "My dog 2 final". A file name that says nothing gives "My picture".
        public static string NameFrom(string fileName)
        {
            string name = (Path.GetFileNameWithoutExtension(fileName ?? "") ?? "").Replace('_', ' ').Replace('-', ' ').Replace('.', ' ');
            string says = MadeUp.Replace(Code.Replace(name, ""), "");
            foreach (char c in says)
            {
                // letters of any language, or a small picture (an emoji is a pair of surrogates)
                if (char.IsLetter(c) || char.IsSurrogate(c)) return TidyName(name, "My picture");
            }
            return "My picture";
        }

        // Two heroes with one name are hard to tell apart: a second "My picture" becomes "My picture 2".
        private static string FreshName(string name)
        {
            string next = name;
            for (int n = 2; Assets.Heroes.Exists(delegate(Hero h) { return h.IsPicture && h.Name == next; }); n++)
            {
                string tail = " " + n;
                next = (name.Length + tail.Length > 18 ? name.Substring(0, 18 - tail.Length).TrimEnd() : name) + tail;
            }
            return next;
        }

        // Names are shown in big letters and written into pictures.txt: one line, no separators, not too long.
        public static string TidyName(string name, string fallback)
        {
            StringBuilder b = new StringBuilder();
            bool gap = false;
            foreach (char c in name ?? "")
            {
                if (char.IsControl(c) || char.IsWhiteSpace(c) || c == '|' || c == '<' || c == '>')
                {
                    gap = b.Length > 0;
                    continue;
                }
                if (gap) b.Append(' ');
                gap = false;
                b.Append(c);
                if (b.Length >= 18) break;
            }
            string text = b.ToString().Trim();
            return text.Length == 0 ? fallback : char.ToUpper(text[0], CultureInfo.CurrentCulture) + text.Substring(1);
        }

        // ---- from a file to a hero ----

        // The pixels of a picture as plain numbers: blue, green, red and alpha for each pixel, row by row.
        internal sealed class Pixels
        {
            public readonly int W, H;
            public readonly byte[] D;

            public Pixels(int w, int h)
            {
                W = w;
                H = h;
                D = new byte[w * h * 4];
            }

            public static Pixels From(Bitmap bitmap)
            {
                Pixels p = new Pixels(bitmap.Width, bitmap.Height);
                BitmapData data = bitmap.LockBits(new Rectangle(0, 0, p.W, p.H), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    for (int y = 0; y < p.H; y++) Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), p.D, y * p.W * 4, p.W * 4);
                }
                finally
                {
                    bitmap.UnlockBits(data);
                }
                return p;
            }

            public Bitmap ToBitmap()
            {
                Bitmap bitmap = new Bitmap(W, H, PixelFormat.Format32bppArgb);
                BitmapData data = bitmap.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                try
                {
                    for (int y = 0; y < H; y++) Marshal.Copy(D, y * W * 4, new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), W * 4);
                }
                finally
                {
                    bitmap.UnlockBits(data);
                }
                return bitmap;
            }
        }

        // Opens a picture file the right way up, no bigger than Work pixels on its longer side.
        private static Bitmap Read(string path)
        {
            // Read through memory, so the file is not held open, and a file that is no picture fails here.
            using (MemoryStream bytes = new MemoryStream(File.ReadAllBytes(path)))
            using (Image raw = Image.FromStream(bytes))
            {
                Upright(raw);
                float k = Math.Min(1f, Work / (float)Math.Max(raw.Width, raw.Height));
                int w = Math.Max(1, (int)Math.Round(raw.Width * k)), h = Math.Max(1, (int)Math.Round(raw.Height * k));
                Bitmap copy = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(copy))
                {
                    Painter.Quality(g);
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.Clear(Color.Transparent);
                    Painter.Draw(g, raw, 0, 0, w, h);
                }
                // A picture that has no see-through parts stays solid up to its edges, whatever the scaling did there.
                if (Image.IsAlphaPixelFormat(raw.PixelFormat) || (raw.PixelFormat & PixelFormat.Indexed) != 0) return copy;
                using (copy)
                {
                    Pixels solid = Pixels.From(copy);
                    for (int i = 3; i < solid.D.Length; i += 4) solid.D[i] = 255;
                    return solid.ToBitmap();
                }
            }
        }

        // A phone's camera notes which way up the photo was taken, and leaves the turning to whoever shows it.
        private static void Upright(Image image)
        {
            const int Orientation = 0x0112;
            try
            {
                if (Array.IndexOf(image.PropertyIdList, Orientation) < 0) return;
                switch (image.GetPropertyItem(Orientation).Value[0])
                {
                    case 2: image.RotateFlip(RotateFlipType.RotateNoneFlipX); break;
                    case 3: image.RotateFlip(RotateFlipType.Rotate180FlipNone); break;
                    case 4: image.RotateFlip(RotateFlipType.Rotate180FlipX); break;
                    case 5: image.RotateFlip(RotateFlipType.Rotate90FlipX); break;
                    case 6: image.RotateFlip(RotateFlipType.Rotate90FlipNone); break;
                    case 7: image.RotateFlip(RotateFlipType.Rotate270FlipX); break;
                    case 8: image.RotateFlip(RotateFlipType.Rotate270FlipNone); break;
                }
            }
            catch
            {
                // no such note, or one that cannot be read: the picture stays as it is
            }
        }

        // Makes a hero of a picture's pixels. Its picture is in hero.Pixels until it is saved to a file.
        internal static Hero Make(Bitmap seen, string name)
        {
            Pixels source = Pixels.From(seen), pixels = source;
            bool cut = false, holes = SeeThrough(source);
            byte[] colour = holes ? null : PlainBackground(source);
            if (colour != null)
            {
                Pixels without = CutOut(source, colour);
                // Hardly anything left? Then the "background" was the picture (a white logo on white, an empty page).
                if (Covered(without) >= 0.01)
                {
                    pixels = without;
                    cut = true;
                }
            }
            pixels = Trim(pixels) ?? source;
            if (!holes && !cut) pixels = RoundOff(pixels, Math.Min(pixels.W, pixels.H) * 0.14f);
            float k = Math.Min(1f, Side / (float)Math.Max(pixels.W, pixels.H));
            pixels = Shrink(pixels, Math.Max(1, (int)Math.Round(pixels.W * k)), Math.Max(1, (int)Math.Round(pixels.H * k)));

            Hero h = new Hero();
            h.Id = NewId();
            h.Name = name;
            h.Power = "Your own picture";
            h.Pack = Pack;
            h.IsPicture = true;
            h.CutOut = cut;
            Colours(pixels, out h.Signature, out h.Stage);
            h.Pixels = pixels.ToBitmap();
            return h;
        }

        private static float Far(byte[] d, int i, byte[] c)
        {
            float b = d[i] - c[0], g = d[i + 1] - c[1], r = d[i + 2] - c[2];
            return (float)Math.Sqrt(b * b + g * g + r * r);
        }

        // True when the picture already has see-through parts, like a sticker or a logo.
        private static bool SeeThrough(Pixels p)
        {
            int clear = 0;
            for (int i = 3; i < p.D.Length; i += 4) if (p.D[i] < 250) clear++;
            return clear > p.W * p.H * 0.005;
        }

        // The colour around the edge of the picture, when nearly all of the edge has one colour
        // (a drawing on white paper, a product on a plain backdrop). Otherwise null.
        private static byte[] PlainBackground(Pixels p)
        {
            int w = p.W, h = p.H;
            if (w < 8 || h < 8) return null;
            List<int> ring = new List<int>();
            for (int x = 0; x < w; x++)
            {
                ring.Add(x * 4);
                ring.Add(((h - 1) * w + x) * 4);
            }
            for (int y = 1; y < h - 1; y++)
            {
                ring.Add(y * w * 4);
                ring.Add((y * w + w - 1) * 4);
            }
            // the middle value of each colour, so a few odd pixels do not matter
            byte[] colour = new byte[3], values = new byte[ring.Count];
            for (int c = 0; c < 3; c++)
            {
                for (int k = 0; k < values.Length; k++) values[k] = p.D[ring[k] + c];
                Array.Sort(values);
                colour[c] = values[values.Length / 2];
            }
            int same = 0;
            foreach (int i in ring) if (Far(p.D, i, colour) <= 40f) same++;
            return same >= ring.Count * 0.9 ? colour : null;
        }

        // The pixels around a pixel, up to three away, nearest first.
        private static readonly int[][] Near = MakeNear();

        private static int[][] MakeNear()
        {
            List<int[]> list = new List<int[]>();
            for (int dy = -3; dy <= 3; dy++)
            {
                for (int dx = -3; dx <= 3; dx++)
                {
                    if (dx != 0 || dy != 0) list.Add(new[] { dx, dy, dx * dx + dy * dy });
                }
            }
            list.Sort(delegate(int[] a, int[] b) { return a[2].CompareTo(b[2]); });
            return list.ToArray();
        }

        // Takes a plain background away. It is followed in from the edge of the picture, so the same
        // colour inside the subject (the white of an eye) stays. At the rim, a pixel is a blend of
        // subject and background; it gets the colour of the subject next to it and is made as
        // see-through as it is background, so no pale line is left around the subject.
        private static Pixels CutOut(Pixels src, byte[] colour)
        {
            const float Clear = 16f, Solid = 56f;
            int w = src.W, h = src.H, n = w * h;
            Pixels dst = new Pixels(w, h);
            Buffer.BlockCopy(src.D, 0, dst.D, 0, src.D.Length);
            byte[] d = dst.D;
            float[] dist = new float[n];
            for (int p = 0, i = 0; p < n; p++, i += 4) dist[p] = Far(d, i, colour);

            bool[] gone = new bool[n];
            int[] todo = new int[n];
            int top = 0;
            for (int x = 0; x < w; x++)
            {
                Visit(x, dist, gone, todo, ref top, Solid);
                Visit(n - w + x, dist, gone, todo, ref top, Solid);
            }
            for (int y = 0; y < h; y++)
            {
                Visit(y * w, dist, gone, todo, ref top, Solid);
                Visit(y * w + w - 1, dist, gone, todo, ref top, Solid);
            }
            while (top > 0)
            {
                int p = todo[--top], x = p % w;
                if (x > 0) Visit(p - 1, dist, gone, todo, ref top, Solid);
                if (x < w - 1) Visit(p + 1, dist, gone, todo, ref top, Solid);
                if (p >= w) Visit(p - w, dist, gone, todo, ref top, Solid);
                if (p < n - w) Visit(p + w, dist, gone, todo, ref top, Solid);
            }

            // 0 background, 1 background that is not quite its colour, 2 subject touching background, 3 subject
            byte[] kind = new byte[n];
            for (int p = 0; p < n; p++)
            {
                if (gone[p])
                {
                    kind[p] = (byte)(dist[p] > Clear ? 1 : 0);
                    continue;
                }
                int x = p % w;
                bool up = p >= w, down = p < n - w, left = x > 0, right = x < w - 1;
                bool touches =
                    (left && gone[p - 1]) || (right && gone[p + 1]) || (up && gone[p - w]) || (down && gone[p + w]) ||
                    (left && up && gone[p - w - 1]) || (right && up && gone[p - w + 1]) || (left && down && gone[p + w - 1]) || (right && down && gone[p + w + 1]);
                kind[p] = (byte)(touches ? 2 : 3);
            }

            for (int p = 0; p < n; p++)
            {
                int i = p * 4;
                if (kind[p] == 0) d[i + 3] = 0;
                if (kind[p] != 1 && kind[p] != 2) continue;
                int x = p % w, y = p / w, from = -1;
                foreach (int[] step in Near)
                {
                    int nx = x + step[0], ny = y + step[1];
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h || kind[ny * w + nx] != 3) continue;
                    from = (ny * w + nx) * 4;
                    break;
                }
                float fb = 0, fg = 0, fr = 0, length = 0;
                if (from >= 0)
                {
                    // `src` is read here, because pixels of `dst` may have been changed already
                    fb = src.D[from] - colour[0];
                    fg = src.D[from + 1] - colour[1];
                    fr = src.D[from + 2] - colour[2];
                    length = fb * fb + fg * fg + fr * fr;
                }
                if (from < 0 || length < 900f)
                {
                    // No plain subject close by: a shadow or a speck goes, a thin line stays as it is.
                    if (kind[p] == 1) d[i + 3] = 0;
                    continue;
                }
                float share = ((d[i] - colour[0]) * fb + (d[i + 1] - colour[1]) * fg + (d[i + 2] - colour[2]) * fr) / length;
                share = Math.Max(0f, Math.Min(1f, share));
                d[i] = src.D[from];
                d[i + 1] = src.D[from + 1];
                d[i + 2] = src.D[from + 2];
                d[i + 3] = (byte)Math.Round(d[i + 3] * share);
            }
            return dst;
        }

        private static void Visit(int p, float[] dist, bool[] gone, int[] todo, ref int top, float solid)
        {
            if (gone[p] || dist[p] > solid) return;
            gone[p] = true;
            todo[top++] = p;
        }

        // How much of the picture is left: the share of pixels that can be seen.
        private static double Covered(Pixels p)
        {
            int seen = 0;
            for (int i = 3; i < p.D.Length; i += 4) if (p.D[i] > 24) seen++;
            return seen / (double)(p.W * p.H);
        }

        // Cuts the empty space around the subject away. Null when nothing is left.
        private static Pixels Trim(Pixels p)
        {
            int x0 = p.W, y0 = p.H, x1 = -1, y1 = -1;
            for (int y = 0, i = 3; y < p.H; y++)
            {
                for (int x = 0; x < p.W; x++, i += 4)
                {
                    if (p.D[i] <= 12) continue;
                    if (x < x0) x0 = x;
                    if (x > x1) x1 = x;
                    if (y < y0) y0 = y;
                    if (y > y1) y1 = y;
                }
            }
            if (x1 < 0) return null;
            if (x0 == 0 && y0 == 0 && x1 == p.W - 1 && y1 == p.H - 1) return p;
            Pixels cut = new Pixels(x1 - x0 + 1, y1 - y0 + 1);
            for (int y = 0; y < cut.H; y++) Buffer.BlockCopy(p.D, ((y + y0) * p.W + x0) * 4, cut.D, y * cut.W * 4, cut.W * 4);
            return cut;
        }

        // Round corners for a picture that fills its whole rectangle, like a photo: it then looks
        // like a small card, not like a cut-off piece.
        private static Pixels RoundOff(Pixels p, float radius)
        {
            int w = p.W, h = p.H;
            float r = Math.Min(radius, Math.Min(w, h) / 2f);
            Pixels cut = new Pixels(w, h);
            Buffer.BlockCopy(p.D, 0, cut.D, 0, p.D.Length);
            for (int y = 0; y < h; y++)
            {
                float dy = y < r ? r - y - 0.5f : y >= h - r ? y - (h - r) + 0.5f : 0f;
                if (dy == 0f) continue;
                for (int x = 0; x < w; x++)
                {
                    float dx = x < r ? r - x - 0.5f : x >= w - r ? x - (w - r) + 0.5f : 0f;
                    if (dx == 0f) continue;
                    int i = (y * w + x) * 4 + 3;
                    float keep = Math.Max(0f, Math.Min(1f, r - (float)Math.Sqrt(dx * dx + dy * dy) + 0.5f));
                    cut.D[i] = (byte)Math.Round(cut.D[i] * keep);
                }
            }
            return cut;
        }

        // Makes a picture smaller. Every new pixel is the average of the old ones under it, weighted
        // by how see-through they are, so no dark or light rim appears.
        private static Pixels Shrink(Pixels p, int width, int height)
        {
            if (width >= p.W && height >= p.H) return p;
            int w = p.W, h = p.H;
            float[] row = new float[width * h * 4];   // narrower first, with the alpha multiplied in
            float kx = w / (float)width;
            for (int x = 0; x < width; x++)
            {
                float from = x * kx, to = from + kx;
                for (int sx = (int)Math.Floor(from); sx < Math.Min(w, (int)Math.Ceiling(to)); sx++)
                {
                    float part = (Math.Min(to, sx + 1) - Math.Max(from, sx)) / kx;
                    if (part <= 0f) continue;
                    for (int y = 0; y < h; y++)
                    {
                        int i = (y * w + sx) * 4, o = (y * width + x) * 4;
                        float a = p.D[i + 3] / 255f * part;
                        row[o] += p.D[i] * a;
                        row[o + 1] += p.D[i + 1] * a;
                        row[o + 2] += p.D[i + 2] * a;
                        row[o + 3] += a;
                    }
                }
            }
            Pixels small = new Pixels(width, height);
            float ky = h / (float)height;
            float[] sum = new float[4];
            for (int y = 0; y < height; y++)
            {
                float from = y * ky, to = from + ky;
                for (int x = 0; x < width; x++)
                {
                    sum[0] = sum[1] = sum[2] = sum[3] = 0f;
                    for (int sy = (int)Math.Floor(from); sy < Math.Min(h, (int)Math.Ceiling(to)); sy++)
                    {
                        float part = (Math.Min(to, sy + 1) - Math.Max(from, sy)) / ky;
                        if (part <= 0f) continue;
                        int i = (sy * width + x) * 4;
                        for (int c = 0; c < 4; c++) sum[c] += row[i + c] * part;
                    }
                    if (sum[3] <= 0.0005f) continue;
                    int o = (y * width + x) * 4;
                    for (int c = 0; c < 3; c++) small.D[o + c] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(sum[c] / sum[3])));
                    small.D[o + 3] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(sum[3] * 255f)));
                }
            }
            return small;
        }

        // Stage colours of the drawn heroes, with their place on the colour wheel in degrees.
        private static readonly string[] Stages = { "#A63A1E", "#9A6700", "#5C7C0A", "#2C6E49", "#0F766E", "#0D5C8C", "#1D3557", "#2251CC", "#3F37C9", "#5B3FD9", "#4A2A6E", "#9C36B5", "#C2255C", "#7B1E3A" };
        private static readonly int[] StageHues = { 12, 40, 77, 146, 175, 203, 215, 223, 243, 251, 268, 288, 339, 342 };

        private static Color Hsl(double hue, double s, double l)
        {
            double a = s * Math.Min(l, 1 - l);
            int[] rgb = new int[3];
            int[] ns = { 0, 8, 4 };
            for (int c = 0; c < 3; c++)
            {
                double k = (ns[c] + hue / 30.0) % 12.0;
                rgb[c] = (int)Math.Round(255 * (l - a * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1))));
            }
            return Color.FromArgb(Math.Max(0, Math.Min(255, rgb[0])), Math.Max(0, Math.Min(255, rgb[1])), Math.Max(0, Math.Min(255, rgb[2])));
        }

        // Two colours that go with the picture: its own strongest colour, made bright enough to fill a
        // battery with ("Hero's colour"), and for the card behind it the one of the drawn heroes'
        // stage colours that lies nearest to the other side of the colour wheel.
        private static void Colours(Pixels p, out Color signature, out Color stage)
        {
            const int Bins = 24;
            double[] weight = new double[Bins], xs = new double[Bins], ys = new double[Bins];
            int step = Math.Max(1, (int)Math.Floor(Math.Sqrt(p.W * p.H / 40000.0))) * 4;   // some 40 000 pixels are plenty
            for (int i = 0; i + 3 < p.D.Length; i += step)
            {
                int b = p.D[i], g = p.D[i + 1], r = p.D[i + 2];
                int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
                double strong = (max - min) / 255.0 * (p.D[i + 3] / 255.0);
                if (strong < 0.12 || max < 40) continue;
                double d = max - min;
                double hue = max == r ? ((g - b) / d) % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
                hue = (hue * 60 + 360) % 360;
                int bin = (int)Math.Floor(hue / (360.0 / Bins)) % Bins;
                weight[bin] += strong * strong;
                xs[bin] += Math.Cos(hue * Math.PI / 180) * strong * strong;
                ys[bin] += Math.Sin(hue * Math.PI / 180) * strong * strong;
            }
            int best = -1;
            double bestAround = 0;
            for (int b = 0; b < Bins; b++)
            {
                // a colour and its two neighbours on the wheel count together
                double around = weight[(b + Bins - 1) % Bins] + weight[b] + weight[(b + 1) % Bins];
                if (weight[b] > 0 && (best < 0 || around > bestAround))
                {
                    best = b;
                    bestAround = around;
                }
            }
            if (best < 0)
            {
                signature = ColorTranslator.FromHtml("#8B5CF6");
                stage = ColorTranslator.FromHtml("#3B2F7F");
                return;
            }
            double own = (Math.Atan2(ys[best], xs[best]) * 180 / Math.PI + 360) % 360;
            double across = (own + 165) % 360;
            int nearest = 0;
            double nearestBy = 400;
            for (int s = 0; s < Stages.Length; s++)
            {
                double apart = Math.Abs(((StageHues[s] - across + 540) % 360) - 180);
                if (apart < nearestBy)
                {
                    nearest = s;
                    nearestBy = apart;
                }
            }
            signature = Hsl(own, 0.82, 0.56);
            stage = ColorTranslator.FromHtml(Stages[nearest]);
        }

        // ---- drawing ----

        // The rectangle a picture of w x h pixels takes up in the 100 x 100 box.
        private static RectangleF BoxOf(int w, int h)
        {
            float k = BoxSize / Math.Max(w, h);
            return new RectangleF(BoxX - w * k / 2f, BoxY - h * k / 2f, w * k, h * k);
        }

        private static Bitmap Open(Hero hero)
        {
            if (hero.Pixels != null) return hero.Pixels;   // not saved to a file (yet)
            if (openId != hero.Id || open == null)
            {
                if (open != null) open.Dispose();
                open = null;
                openId = hero.Id;
                try
                {
                    using (MemoryStream bytes = new MemoryStream(File.ReadAllBytes(hero.File)))
                    using (Bitmap raw = new Bitmap(bytes))
                    {
                        open = new Bitmap(raw.Width, raw.Height, PixelFormat.Format32bppArgb);
                        using (Graphics g = Graphics.FromImage(open))
                        {
                            g.CompositingMode = CompositingMode.SourceCopy;
                            g.DrawImage(raw, new Rectangle(0, 0, raw.Width, raw.Height), 0, 0, raw.Width, raw.Height, GraphicsUnit.Pixel);
                        }
                    }
                }
                catch (Exception ex)
                {
                    // The file is gone or broken. An empty hero is better than an app that will not start.
                    Log.Write(ex);
                    if (open != null) open.Dispose();
                    open = new Bitmap(1, 1, PixelFormat.Format32bppArgb);
                }
            }
            return open;
        }

        private static Bitmap Keep(string key, Bitmap drawn)
        {
            if (made.Count > 48)
            {
                foreach (Bitmap old in made.Values) old.Dispose();
                made.Clear();
            }
            made[key] = drawn;
            return drawn;
        }

        private static readonly ColorMatrix Plain = new ColorMatrix();

        // Without its colours and a little paler, for a battery that is nearly out.
        private static readonly ColorMatrix Grey = new ColorMatrix(new[]
        {
            new float[] { 0.299f * 0.88f, 0.299f * 0.88f, 0.299f * 0.88f, 0, 0 },
            new float[] { 0.587f * 0.88f, 0.587f * 0.88f, 0.587f * 0.88f, 0, 0 },
            new float[] { 0.114f * 0.88f, 0.114f * 0.88f, 0.114f * 0.88f, 0, 0 },
            new float[] { 0, 0, 0, 1, 0 },
            new float[] { 30f / 255f, 30f / 255f, 30f / 255f, 0, 1 },
        });

        // The picture's own shape in white.
        private static readonly ColorMatrix White = new ColorMatrix(new[]
        {
            new float[] { 0, 0, 0, 0, 0 },
            new float[] { 0, 0, 0, 0, 0 },
            new float[] { 0, 0, 0, 0, 0 },
            new float[] { 0, 0, 0, 1, 0 },
            new float[] { 1, 1, 1, 0, 1 },
        });

        // Puts the picture into a rectangle of the drawing. Where that is in pixels is worked out here,
        // and the picture is drawn straight onto those pixels. So it comes out the same wherever the
        // drawing is moved or zoomed, and the picture is only ever made smaller once.
        private static void Put(Graphics g, Bitmap picture, RectangleF at, ColorMatrix colours)
        {
            PointF[] dest = { new PointF(at.Left, at.Top), new PointF(at.Right, at.Top), new PointF(at.Left, at.Bottom) };
            using (Matrix world = g.Transform)
            {
                world.TransformPoints(dest);
            }
            GraphicsState before = g.Save();
            g.ResetTransform();
            using (ImageAttributes attributes = new ImageAttributes())
            {
                attributes.SetWrapMode(WrapMode.TileFlipXY);
                attributes.SetColorMatrix(colours);
                g.DrawImage(picture, dest, new RectangleF(0, 0, picture.Width, picture.Height), GraphicsUnit.Pixel, attributes);
            }
            g.Restore(before);
        }

        private static PointF[] Star(float cx, float cy, float outer, float inner)
        {
            PointF[] points = new PointF[8];
            for (int i = 0; i < 8; i++)
            {
                float r = i % 2 == 1 ? inner : outer;
                double a = (-90 + i * 45) * Math.PI / 180;
                points[i] = new PointF(cx + r * (float)Math.Cos(a), cy + r * (float)Math.Sin(a));
            }
            return points;
        }

        // One outline, as a sticker has it: on the first pass its white edge, on the second itself.
        private static void Inked(Graphics g, GraphicsPath path, Color fill, float ink, float edge, bool edgePass)
        {
            if (edgePass)
            {
                using (Pen pen = new Pen(Color.White, ink + 2f * edge))
                using (SolidBrush brush = new SolidBrush(Color.White))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.FillPath(brush, path);
                    g.DrawPath(pen, path);
                }
                return;
            }
            using (Pen pen = new Pen(Painter.Ink, ink))
            using (SolidBrush brush = new SolidBrush(fill))
            {
                pen.LineJoin = LineJoin.Round;
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
        }

        // The bolt of a hero that is charging, at (x, y) and `size` times as big as it is drawn in the extension.
        internal static void Bolt(Graphics g, float x, float y, float size, float ink, float edge, bool edgePass)
        {
            GraphicsState before = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(size, size);
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddPolygon(new[] { new PointF(2, -11), new PointF(-7, 2), new PointF(-1, 2), new PointF(-3, 11), new PointF(7, -3), new PointF(1, -3) });
                Inked(g, path, Sparkle, ink, edge / size, edgePass);
            }
            g.Restore(before);
        }

        // The hero in its 100 x 100 box: the picture, and the sign of its mood. `icon` is the close
        // view of a small icon; `sticker` gives everything a white edge. A bolt can be drawn along
        // (boltSize 0: none), so that its white edge lies under the picture like the other edges.
        private static void Draw(Graphics g, Hero hero, int frame, bool icon, bool sticker, float boltX, float boltY, float boltSize)
        {
            Bitmap picture = Open(hero);
            RectangleF at = BoxOf(picture.Width, picture.Height);
            float wide = Math.Max(at.Width, 46f), high = Math.Max(at.Height, 46f);
            RectangleF view = icon
                ? new RectangleF(hero.FocusX - hero.FocusSize / 2f, hero.FocusY - hero.FocusSize / 2f, hero.FocusSize, hero.FocusSize)
                : new RectangleF(BoxX - wide / 2f, BoxY - high / 2f, wide, high);
            float k = Math.Max(view.Width, view.Height) / BoxSize;

            for (int pass = sticker ? 0 : 1; pass < 2; pass++)
            {
                bool edge = pass == 0;
                if (edge)
                {
                    // the picture's own shape in white, nudged all round: a wide ring and a narrow one, so no gaps show
                    for (int step = 0; step < 24; step++)
                    {
                        float reach = step < 16 ? EdgeUnits : EdgeUnits / 2f;
                        double angle = step * Math.PI / (step < 16 ? 8.0 : 4.0);
                        RectangleF nudged = at;
                        nudged.Offset((float)Math.Cos(angle) * reach, (float)Math.Sin(angle) * reach);
                        Put(g, picture, nudged, White);
                    }
                    Put(g, picture, at, White);
                }
                else
                {
                    Put(g, picture, at, frame == 5 ? Grey : Plain);
                }

                if (frame == 1)
                {
                    using (GraphicsPath big = new GraphicsPath())
                    using (GraphicsPath small = new GraphicsPath())
                    {
                        big.AddPolygon(Star(view.Left + 6f * k, view.Top + 7f * k, 7.5f * k, 2.6f * k));
                        small.AddPolygon(Star(view.Right - 5f * k, view.Top + 17f * k, 5f * k, 1.8f * k));
                        Inked(g, big, Sparkle, 1.8f * k, EdgeUnits, edge);
                        Inked(g, small, Sparkle, 1.6f * k, EdgeUnits, edge);
                    }
                }
                if (frame == 4)
                {
                    GraphicsState before = g.Save();
                    float size = 1.6f * k;
                    g.TranslateTransform(view.Right - 7f * k, view.Top + 10f * k);
                    g.ScaleTransform(size, size);
                    using (GraphicsPath drop = new GraphicsPath())
                    {
                        drop.AddBezier(0f, -6f, 3f, -2f, 4.5f, 1f, 4.5f, 3f);
                        drop.AddArc(-4.5f, -1.5f, 9f, 9f, 0f, 180f);
                        drop.AddBezier(-4.5f, 3f, -4.5f, 1f, -3f, -2f, 0f, -6f);
                        drop.CloseFigure();
                        Inked(g, drop, Sweat, 2f, EdgeUnits / size, edge);
                    }
                    g.Restore(before);
                }
                if (boltSize > 0f) Bolt(g, boltX, boltY, boltSize, 2.6f, EdgeUnits, edge);
            }
        }

        // The same pictures of a hero that Assets has for the drawn ones. The caller disposes them.

        // For the tray icon: what small icons show of the picture, with room underneath for the level bar.
        // (No bolt: the tray icon draws it on top of the battery shape it shows.)
        public static Bitmap Face(Hero hero, int frame)
        {
            string key = hero.Id + "|face|" + frame;
            Bitmap drawn;
            if (!made.TryGetValue(key, out drawn))
            {
                drawn = new Bitmap(Assets.FaceCell, Assets.FaceCell, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(drawn))
                {
                    Painter.Quality(g);
                    g.Clear(Color.Transparent);
                    float u = Assets.FaceCell / 100f, zoom = 73f / hero.FocusSize;
                    g.ScaleTransform(u, u);
                    GraphicsState before = g.Save();
                    g.TranslateTransform(50f - zoom * hero.FocusX, 36.5f - zoom * hero.FocusY);
                    g.ScaleTransform(zoom, zoom);
                    Draw(g, hero, frame, true, false, 0f, 0f, 0f);
                    g.Restore(before);
                }
                Keep(key, drawn);
            }
            return (Bitmap)drawn.Clone();
        }

        // For the floating battery: the whole hero as a sticker, with a little margin for its white edge.
        public static Bitmap Body(Hero hero, int frame)
        {
            string key = hero.Id + "|body|" + frame;
            Bitmap drawn;
            if (!made.TryGetValue(key, out drawn))
            {
                drawn = new Bitmap(Assets.BodyCell, Assets.BodyCell, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(drawn))
                {
                    Painter.Quality(g);
                    g.Clear(Color.Transparent);
                    float u = Assets.BodyCell / 112f;
                    g.ScaleTransform(u, u);
                    g.TranslateTransform(6f, 6f);
                    Draw(g, hero, frame, false, true, 13f, 18f, frame == 0 ? 1.05f : 0f);
                }
                Keep(key, drawn);
            }
            return (Bitmap)drawn.Clone();
        }

        // ---- checks, run by the build ----

        // Two pictures made here, so the build needs no picture files: a shape on white paper, and
        // one that fills its rectangle like a photo.
        private static Bitmap SampleOnPaper()
        {
            Bitmap b = new Bitmap(360, 300, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            using (SolidBrush body = new SolidBrush(ColorTranslator.FromHtml("#17B5A6")))
            using (SolidBrush eye = new SolidBrush(Color.White))
            using (Pen ink = new Pen(Painter.Ink, 10f))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.White);
                g.FillEllipse(body, 90, 60, 180, 200);
                g.DrawEllipse(ink, 90, 60, 180, 200);
                g.FillEllipse(eye, 130, 120, 36, 44);
                g.FillEllipse(eye, 194, 120, 36, 44);
            }
            return b;
        }

        private static Bitmap SamplePhoto(int k)
        {
            Bitmap b = new Bitmap(400 * k, 260 * k, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            using (LinearGradientBrush sky = new LinearGradientBrush(new Rectangle(0, 0, 400 * k, 260 * k), ColorTranslator.FromHtml("#2B4FA8"), ColorTranslator.FromHtml("#F7A65A"), 90f))
            using (SolidBrush hill = new SolidBrush(ColorTranslator.FromHtml("#3D2C5E")))
            {
                // A photo is solid up to its edges: the sky is filled without smoothing, the hills go past the edges.
                g.FillRectangle(sky, 0, 0, 400 * k, 260 * k);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillPolygon(hill, new[] { new Point(-9 * k, 196 * k), new Point(120 * k, 110 * k), new Point(220 * k, 180 * k), new Point(300 * k, 120 * k), new Point(409 * k, 175 * k), new Point(409 * k, 269 * k), new Point(-9 * k, 269 * k) });
            }
            return b;
        }

        // How many pixels of a sticker are plain white: its edge, mostly.
        private static int Whites(Bitmap picture)
        {
            int n = 0;
            for (int y = 0; y < picture.Height; y += 2)
            {
                for (int x = 0; x < picture.Width; x += 2)
                {
                    Color c = picture.GetPixel(x, y);
                    if (c.A > 250 && c.R > 250 && c.G > 250 && c.B > 250) n++;
                }
            }
            return n;
        }

        private static void Check(List<string> report, ref int failures, string what, bool ok, string got)
        {
            if (!ok) failures++;
            report.Add((ok ? "PASS  " : "FAIL  ") + what + (ok ? "" : ": " + got));
        }

        // Makes heroes of the given picture files (or of the two samples), checks them, and draws them
        // into `folder` the way the tray, the taskbar and the floating battery show them.
        public static int SelfTest(string folder, string[] files, List<string> report)
        {
            int failures = 0;
            List<Hero> heroes = new List<Hero>();
            try
            {
                if (files != null && files.Length > 0)
                {
                    foreach (string file in files)
                    {
                        using (Bitmap seen = Read(file)) heroes.Add(Make(seen, NameFrom(Path.GetFileName(file))));
                    }
                }
                else
                {
                    using (Bitmap paper = SampleOnPaper()) heroes.Add(Make(paper, "On paper"));
                    using (Bitmap photo = SamplePhoto(1)) heroes.Add(Make(photo, "Photo"));

                    Hero cut = heroes[0], card = heroes[1];
                    Check(report, ref failures, "a plain background is taken away", cut.CutOut, "not cut");
                    Check(report, ref failures, "and the empty space around the subject too", Math.Abs(cut.Pixels.Width - 190) <= 6 && Math.Abs(cut.Pixels.Height - 210) <= 6, cut.Pixels.Width + " x " + cut.Pixels.Height);
                    Check(report, ref failures, "its corner is see-through", cut.Pixels.GetPixel(1, 1).A == 0, cut.Pixels.GetPixel(1, 1).A.ToString());
                    Color middle = cut.Pixels.GetPixel(cut.Pixels.Width / 2, cut.Pixels.Height * 3 / 4);
                    Check(report, ref failures, "its middle is still there", middle.A == 255 && middle.G > middle.R + 60, middle.ToString());
                    Color eye = cut.Pixels.GetPixel(cut.Pixels.Width * 58 / 190, cut.Pixels.Height * 82 / 210);
                    Check(report, ref failures, "white inside the subject stays", eye.A == 255 && eye.R > 240 && eye.B > 240, eye.ToString());
                    Check(report, ref failures, "a photo keeps its background", !card.CutOut && card.Pixels.Width == 400 && card.Pixels.Height == 260, card.CutOut + " " + card.Pixels.Width + " x " + card.Pixels.Height);
                    Check(report, ref failures, "and gets round corners", card.Pixels.GetPixel(0, 0).A == 0 && card.Pixels.GetPixel(200, 130).A == 255, card.Pixels.GetPixel(0, 0).A.ToString());

                    // The same photo four times as big and as a file: the way every picture comes in.
                    string file = Path.Combine(folder, "sample-photo.jpg");
                    using (Bitmap photo = SamplePhoto(4)) photo.Save(file, ImageFormat.Jpeg);
                    using (Bitmap read = Read(file))
                    {
                        int thin = 0;
                        for (int x = 0; x < read.Width; x++) if (read.GetPixel(x, 0).A < 255 || read.GetPixel(x, read.Height - 1).A < 255) thin++;
                        for (int y = 0; y < read.Height; y++) if (read.GetPixel(0, y).A < 255 || read.GetPixel(read.Width - 1, y).A < 255) thin++;
                        Check(report, ref failures, "a photo is read from its file whole, up to its edges", read.Width == Work && thin == 0, read.Width + " x " + read.Height + ", " + thin + " thin");
                        Hero h = Make(read, "Photo");
                        Check(report, ref failures, "and becomes the same hero", !h.CutOut && h.Pixels.Width == Side && h.Pixels.GetPixel(0, 0).A == 0 && h.Pixels.GetPixel(Side / 2, h.Pixels.Height / 2).A == 255, h.CutOut + " " + h.Pixels.Width + " x " + h.Pixels.Height + ", corner " + h.Pixels.GetPixel(0, 0).A);
                        h.Pixels.Dispose();
                    }
                    File.Delete(file);

                    Check(report, ref failures, "the hero's colour comes from the picture", cut.Signature.G > cut.Signature.R + 40, cut.Signature.ToString());
                    Check(report, ref failures, "names are made of file names", NameFrom("my_dog-2.final.PNG") == "My dog 2 final" && NameFrom("Photo of Bruno.jpg") == "Photo of Bruno" && TidyName("  a|b\n<c>  ", "x") == "A b c" && TidyName("", "x") == "x", NameFrom("my_dog-2.final.PNG") + " / " + TidyName("  a|b\n<c>  ", "x"));
                    string wrong = "";
                    foreach (string made in new string[] { "", "IMG_20261230_101500.jpg", "IMG-20261230-WA0012.jpg", "DSC01234.JPG", "1000000018.png", "WhatsApp Image 2026-12-30 at 10.15.00.jpeg", "Screenshot_20261230-101500.png", "7.png" })
                    {
                        if (NameFrom(made) != "My picture") wrong += made + " gave " + NameFrom(made) + "; ";
                    }
                    Check(report, ref failures, "a name that a camera or a chat made up is not used", wrong.Length == 0, wrong);
                    Check(report, ref failures, "ids are told from other names", IsId(cut.Id) && !IsId("citro") && !IsId("pic-../../x") && !IsId("pic-ABCDEFGH"), cut.Id);
                }

                Battery[] states = new Battery[6];
                float[] levels = { 0.6f, 0.92f, 0.65f, 0.35f, 0.16f, 0.05f };
                for (int i = 0; i < 6; i++)
                {
                    states[i].Level = levels[i];
                    states[i].Plugged = i == 0;
                    states[i].HasBattery = true;
                    states[i].SecondsLeft = -1;
                }

                // the tray icon in three sizes, on a dark and a light taskbar
                int row = 0, rows = heroes.Count * 3, half = 6 * 74;
                using (Bitmap sheet = new Bitmap(half * 2, rows * 74, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(sheet))
                {
                    g.Clear(Color.FromArgb(0x2B, 0x21, 0x1B));
                    using (SolidBrush light = new SolidBrush(Color.FromArgb(0xF3, 0xF3, 0xF3))) g.FillRectangle(light, half, 0, half, sheet.Height);
                    foreach (Hero hero in heroes)
                    {
                        foreach (int size in new[] { 16, 32, 64 })
                        {
                            for (int c = 0; c < 6; c++)
                            {
                                using (Bitmap icon = Painter.TrayIcon(size, hero, states[c], "auto", "sidekick"))
                                {
                                    g.DrawImageUnscaled(icon, c * 74 + 5, row * 74 + 5);
                                    g.DrawImageUnscaled(icon, half + c * 74 + 5, row * 74 + 5);
                                    if (size == 64)
                                    {
                                        int seen = 0;
                                        for (int y = 0; y < 40; y += 3) for (int x = 0; x < 64; x += 3) if (icon.GetPixel(x, y).A > 128) seen++;
                                        Check(report, ref failures, hero.Name + ", state " + c + ": the tray icon shows the picture", seen > 20, seen + " pixels");
                                    }
                                }
                            }
                            row++;
                        }
                    }
                    sheet.Save(Path.Combine(folder, "pictures-tray.png"), ImageFormat.Png);
                }

                // the pictures of each hero as they are handed out: six for the floating battery, six for the tray
                using (Bitmap sheet = new Bitmap(6 * (Assets.BodyCell + Assets.FaceCell + 12) + 10, heroes.Count * (Assets.BodyCell + 10) + 10, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(sheet))
                {
                    g.Clear(Color.FromArgb(0x4A, 0x6F, 0xA5));
                    for (int h = 0; h < heroes.Count; h++)
                    {
                        for (int c = 0; c < 6; c++)
                        {
                            int x = 10 + c * (Assets.BodyCell + Assets.FaceCell + 12), y = 10 + h * (Assets.BodyCell + 10);
                            using (Bitmap body = Assets.Body(heroes[h], c))
                            using (Bitmap face = Assets.Face(heroes[h], c))
                            {
                                g.DrawImageUnscaled(body, x, y);
                                g.DrawImageUnscaled(face, x + Assets.BodyCell + 4, y + 4);
                                Check(report, ref failures, heroes[h].Name + ", state " + c + ": the sticker has its white edge and stays inside its picture",
                                    body.GetPixel(0, 0).A == 0 && body.GetPixel(Assets.BodyCell - 1, Assets.BodyCell - 1).A == 0 && Whites(body) > 150, Whites(body) + " white pixels");
                            }
                        }
                    }
                    sheet.Save(Path.Combine(folder, "pictures-cells.png"), ImageFormat.Png);
                }

                // the floating battery in every state
                float k = 1.5f;
                int sw = (int)Math.Ceiling(Painter.SceneW * k), sh = (int)Math.Ceiling(Painter.SceneH * k);
                using (Bitmap sheet = new Bitmap((sw + 10) * 3 + 10, (sh + 10) * 2 * heroes.Count + 10, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(sheet))
                {
                    g.Clear(Color.FromArgb(0x4A, 0x6F, 0xA5));
                    for (int h = 0; h < heroes.Count; h++)
                    {
                        for (int c = 0; c < 6; c++)
                        {
                            using (Bitmap scene = Painter.Scene(heroes[h], states[c], c % 2 == 0 ? "auto" : "hero", k, "sidekick"))
                            {
                                g.DrawImageUnscaled(scene, 10 + (c % 3) * (sw + 10), 10 + (h * 2 + c / 3) * (sh + 10));
                            }
                        }
                    }
                    sheet.Save(Path.Combine(folder, "pictures-floating.png"), ImageFormat.Png);
                }

                // the card
                Size cardSize = new Size(450, 444);
                using (Bitmap sheet = new Bitmap((cardSize.Width + 10) * heroes.Count + 10, cardSize.Height + 20, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(sheet))
                {
                    g.Clear(Color.FromArgb(0x22, 0x22, 0x22));
                    for (int h = 0; h < heroes.Count; h++)
                    {
                        using (Bitmap one = new Bitmap(cardSize.Width, cardSize.Height, PixelFormat.Format32bppArgb))
                        {
                            using (Graphics cg = Graphics.FromImage(one)) Painter.Card(cg, cardSize, heroes[h], states[(h * 3 + 1) % 6], "auto", Painter.Styles[h % Painter.Styles.Length][0]);
                            g.DrawImageUnscaled(one, 10 + h * (cardSize.Width + 10), 10);
                        }
                    }
                    sheet.Save(Path.Combine(folder, "pictures-card.png"), ImageFormat.Png);
                }

                // the taskbar battery on a dark and a light taskbar
                using (Bitmap sheet = new Bitmap(6 * 130 + 20, heroes.Count * 2 * 58 + 10, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(sheet))
                {
                    g.Clear(Color.FromArgb(0x70, 0x70, 0x70));
                    Color[] bars = { Color.FromArgb(0x1C, 0x1C, 0x1C), Color.FromArgb(0xF3, 0xF3, 0xF3) };
                    for (int h = 0; h < heroes.Count; h++)
                    {
                        for (int b = 0; b < 2; b++)
                        {
                            int y = 10 + (h * 2 + b) * 58;
                            using (SolidBrush strip = new SolidBrush(bars[b])) g.FillRectangle(strip, 0, y, sheet.Width, 48);
                            for (int c = 0; c < 6; c++)
                            {
                                using (Bitmap wide = Painter.TaskbarBadge(new Size(66, 48), heroes[h], states[c], "auto", bars[b], "sidekick"))
                                using (Bitmap narrow = Painter.TaskbarBadge(new Size(28, 48), heroes[h], states[c], "auto", bars[b], "sidekick"))
                                {
                                    g.DrawImageUnscaled(wide, 12 + c * 130, y);
                                    g.DrawImageUnscaled(narrow, 12 + c * 130 + 80, y);
                                }
                            }
                        }
                    }
                    sheet.Save(Path.Combine(folder, "pictures-badge.png"), ImageFormat.Png);
                }

                // every battery shape with a picture in it: tray icon, taskbar battery and floating battery
                using (Bitmap sheet = new Bitmap(4 * 400 + 10, heroes.Count * 250 + 10, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(sheet))
                {
                    g.Clear(Color.FromArgb(0x4A, 0x6F, 0xA5));
                    for (int h = 0; h < heroes.Count; h++)
                    {
                        for (int n = 0; n < Painter.Styles.Length; n++)
                        {
                            string style = Painter.Styles[n][0];
                            int x = 10 + n * 400, y = 10 + h * 250;
                            using (Bitmap scene = Painter.Scene(heroes[h], states[2], "auto", 1.2f, style))
                            using (Bitmap icon = Painter.TrayIcon(64, heroes[h], states[2], "auto", style))
                            using (Bitmap small = Painter.TrayIcon(24, heroes[h], states[0], "auto", style))
                            using (Bitmap badge = Painter.TaskbarBadge(new Size(66, 48), heroes[h], states[3], "auto", Color.FromArgb(0x1C, 0x1C, 0x1C), style))
                            {
                                g.DrawImageUnscaled(scene, x, y);
                                g.DrawImageUnscaled(icon, x + 310, y);
                                g.DrawImageUnscaled(small, x + 310, y + 70);
                                g.DrawImageUnscaled(badge, x + 310, y + 100);
                                int seen = 0, solid = 0;
                                for (int py = 0; py < 64; py += 2) for (int px = 0; px < 64; px += 2) if (icon.GetPixel(px, py).A > 128) seen++;
                                for (int py = 0; py < scene.Height; py += 3) for (int px = 0; px < scene.Width; px += 3) if (scene.GetPixel(px, py).A > 128) solid++;
                                Check(report, ref failures, heroes[h].Name + " as " + Painter.Styles[n][1] + ": tray icon and floating battery are drawn", seen > 150 && solid > 600, seen + " and " + solid + " pixels");
                            }
                        }
                    }
                    sheet.Save(Path.Combine(folder, "pictures-shapes.png"), ImageFormat.Png);
                }
            }
            finally
            {
                foreach (Hero hero in heroes)
                {
                    Forget(hero.Id);
                    if (hero.Pixels != null) hero.Pixels.Dispose();
                }
            }
            return failures;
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
        private string palette = "auto", style = "sidekick";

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

        public void SetState(Hero h, Battery b, string p, string shape)
        {
            hero = h;
            battery = b;
            palette = p;
            style = shape;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (hero != null) Painter.Card(e.Graphics, ClientSize, hero, battery, palette, style);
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
            string key = hero.Id + "|" + settings.Style + "|" + settings.Palette + "|" + settings.WidgetSize + "|" + Words.Percent(battery) + "|" + battery.Plugged + "|" + (battery.SecondsLeft / 60) + "|" + size;
            if (!force && key == lastKey) return;
            lastKey = key;

            using (Bitmap bitmap = Painter.TrayIcon(size, hero, battery, settings.Palette, settings.Style))
            {
                SetIcon(bitmap);
            }
            notify.Text = Words.Tooltip(hero, battery);

            if (sticker != null && sticker.Visible) UpdateSticker();
            if (cover != null && cover.Visible) PaintCover(false);
            nextLook = tick; // the Windows icon may have changed width with the number, so look where it is now
            if (card != null && card.Visible) card.SetState(hero, battery, settings.Palette, settings.Style);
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
            using (Bitmap bitmap = Painter.Scene(CurrentHero(), battery, settings.Palette, StickerScale(), settings.Style))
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
            string key = coverSlot + "|" + hero.Id + "|" + settings.Style + "|" + settings.Palette + "|" + Words.Percent(battery) + "|" + Painter.FrameFor(battery) + "|" + coverBack.ToArgb() + "|" + clickThrough;
            if (force || key != coverKey || !cover.Visible)
            {
                coverKey = key;
                using (Bitmap bitmap = Painter.TaskbarBadge(coverSlot.Size, hero, battery, settings.Palette, coverBack, settings.Style))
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

        // The floating battery has another size in another shape. One that was never moved goes to
        // its corner of the screen again; one that was moved stays, unless it now reaches off the screen.
        private void FitSticker()
        {
            if (settings.WidgetX == int.MinValue || settings.WidgetY == int.MinValue)
            {
                ShowSticker();
                return;
            }
            Rectangle area = Screen.FromPoint(sticker.Location).WorkingArea;
            int x = Math.Max(area.Left, Math.Min(sticker.Left, area.Right - sticker.Width));
            int y = Math.Max(area.Top, Math.Min(sticker.Top, area.Bottom - sticker.Height));
            if (x == sticker.Left && y == sticker.Top) return;
            sticker.Location = new Point(x, y);
            settings.WidgetX = x;
            settings.WidgetY = y;
            settings.Save();
            UpdateSticker();
        }

        private void UpdateSticker()
        {
            using (Bitmap bitmap = Painter.Scene(CurrentHero(), battery, settings.Palette, StickerScale(), settings.Style))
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
            card.SetState(CurrentHero(), battery, settings.Palette, settings.Style);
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
                if (pack == Pictures.Pack) continue; // they have a menu of their own, below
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

            // the person's own pictures, and the way to add one
            ToolStripMenuItem mine = new ToolStripMenuItem("My pictures");
            mine.DropDown.ImageScalingSize = imageSize;
            foreach (Hero h in Assets.Heroes)
            {
                if (!h.IsPicture) continue;
                Hero chosen = h;
                ToolStripMenuItem item = new ToolStripMenuItem(MenuText(h.Name), Thumb(h));
                item.Checked = h.Id == settings.Hero;
                item.Click += delegate
                {
                    settings.Hero = chosen.Id;
                    settings.Save();
                    Refresh(true);
                };
                mine.DropDownItems.Add(item);
            }
            if (mine.DropDownItems.Count > 0) mine.DropDownItems.Add(new ToolStripSeparator());
            ToolStripMenuItem addItem = new ToolStripMenuItem("Add a picture...");
            addItem.Click += delegate { AddPictures(); };
            mine.DropDownItems.Add(addItem);
            Hero current = CurrentHero();
            if (current.IsPicture)
            {
                ToolStripMenuItem removeItem = new ToolStripMenuItem("Remove \"" + MenuText(current.Name) + "\"");
                removeItem.Click += delegate { RemovePicture(current); };
                mine.DropDownItems.Add(removeItem);
            }
            menu.Items.Add(mine);

            ToolStripMenuItem shapes = new ToolStripMenuItem("Battery shape");
            foreach (string[] pair in Painter.Styles)
            {
                string id = pair[0];
                ToolStripMenuItem item = new ToolStripMenuItem(pair[1]);
                item.Checked = settings.Style == id;
                item.Click += delegate
                {
                    settings.Style = id;
                    settings.Save();
                    Refresh(true);
                    if (settings.Widget && sticker != null && sticker.Visible) FitSticker();
                };
                shapes.DropDownItems.Add(item);
            }
            menu.Items.Add(shapes);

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

        // ---- my pictures ----

        // A name the person made up may hold "&", which a menu would take for a shortcut key.
        private static string MenuText(string name)
        {
            return name.Replace("&", "&&");
        }

        // The person picks one or more picture files. Each becomes a hero, and the first one is put to use.
        private void AddPictures()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Add a picture";
                dialog.Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|All files|*.*";
                dialog.Multiselect = true;
                if (dialog.ShowDialog() != DialogResult.OK) return;

                Hero first = null;
                List<string> trouble = new List<string>();
                foreach (string file in dialog.FileNames)
                {
                    try
                    {
                        Hero added = Pictures.Add(file);
                        if (first == null) first = added;
                    }
                    catch (InvalidOperationException full)
                    {
                        trouble.Add(full.Message);
                        break;
                    }
                    catch (Exception ex)
                    {
                        Log.Write(ex);
                        trouble.Add("\"" + Path.GetFileName(file) + "\" could not be read as a picture. Try a PNG or JPEG file.");
                    }
                }
                if (first != null)
                {
                    settings.Hero = first.Id;
                    settings.Save();
                    Refresh(true);
                }
                if (trouble.Count > 0) MessageBox.Show(string.Join("\n", trouble.ToArray()), "Voltlings", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void RemovePicture(Hero hero)
        {
            if (MessageBox.Show("Remove \"" + hero.Name + "\" from your pictures?", "Voltlings", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Image thumb;
            if (thumbs.TryGetValue(hero.Id, out thumb))
            {
                thumbs.Remove(hero.Id);
                thumb.Dispose();
            }
            Pictures.Remove(hero);
            if (settings.Hero == hero.Id)
            {
                settings.Hero = Assets.Heroes[0].Id;
                settings.Save();
            }
            Refresh(true);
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

        // Makes heroes of picture files (or of two samples), checks them and draws them into `folder`.
        // Returns how many checks failed; what was checked is in picture-tests.txt.
        public static int PictureTest(string folder, string[] files)
        {
            Directory.CreateDirectory(folder);
            Assets.Load();
            List<string> checks = new List<string>();
            int failed;
            try
            {
                failed = Pictures.SelfTest(folder, files, checks);
            }
            catch (Exception ex)
            {
                failed = 1;
                checks.Add("FAIL  " + ex);
            }
            checks.Insert(0, failed == 0 ? "all checks passed" : failed + " check(s) FAILED");
            File.WriteAllLines(Path.Combine(folder, "picture-tests.txt"), checks.ToArray());
            return failed;
        }

        private static void Check(List<string> report, ref int failures, string what, bool ok, string got)
        {
            if (!ok) failures++;
            report.Add((ok ? "PASS  " : "FAIL  ") + what + (ok ? "" : ": " + got));
        }

        private static bool Near(Color a, Color b, int reach)
        {
            return a.A > 200 && Math.Abs(a.R - b.R) <= reach && Math.Abs(a.G - b.G) <= reach && Math.Abs(a.B - b.B) <= reach;
        }

        // How many pixels of two pictures of the same size are clearly not the same.
        private static int Apart(Bitmap a, Bitmap b)
        {
            int n = 0;
            for (int y = 0; y < a.Height; y++)
            {
                for (int x = 0; x < a.Width; x++)
                {
                    Color p = a.GetPixel(x, y), q = b.GetPixel(x, y);
                    if (Math.Abs(p.A - q.A) + Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B) > 90) n++;
                }
            }
            return n;
        }

        // Draws the four battery shapes everywhere the app shows them, into shapes-*.png, and checks
        // that each one is itself: that no two of them look alike, that the ring empties clockwise,
        // and that the blocks count the charge. Returns how many checks failed; shape-tests.txt
        // says which.
        public static int ShapeTest(string folder)
        {
            List<string> report = new List<string>();
            int failures = 0;
            try
            {
                Battery[] states = { State(0.6f, true), State(0.92f, false), State(0.65f, false), State(0.35f, false), State(0.16f, false), State(0.05f, false) };
                Color good = ColorTranslator.FromHtml("#2FBF71"), low = ColorTranslator.FromHtml("#E5383B"), track = ColorTranslator.FromHtml("#ECEAF4"), empty = ColorTranslator.FromHtml("#5A5468");
                int shapes = Painter.Styles.Length;
                string[] ids = { "citro", "mocha", "pedal", "kelvin", "glim" };

                // ---- the tray icon, in the sizes Windows asks for, on a dark and a light taskbar
                int[] sizes = { 16, 20, 24, 32, 48 };
                int cell = 58, half = shapes * states.Length * cell;
                using (Bitmap sheet = new Bitmap(half * 2, ids.Length * sizes.Length * cell, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(sheet))
                {
                    g.Clear(Color.FromArgb(0x2B, 0x21, 0x1B));
                    using (SolidBrush light = new SolidBrush(Color.FromArgb(0xF3, 0xF3, 0xF3))) g.FillRectangle(light, half, 0, half, sheet.Height);
                    for (int h = 0; h < ids.Length; h++)
                    {
                        for (int z = 0; z < sizes.Length; z++)
                        {
                            for (int n = 0; n < shapes; n++)
                            {
                                for (int c = 0; c < states.Length; c++)
                                {
                                    using (Bitmap icon = Painter.TrayIcon(sizes[z], Assets.Find(ids[h]), states[c], "auto", Painter.Styles[n][0]))
                                    {
                                        int x = (n * states.Length + c) * cell + 5, y = (h * sizes.Length + z) * cell + 5;
                                        g.DrawImageUnscaled(icon, x, y);
                                        g.DrawImageUnscaled(icon, half + x, y);
                                    }
                                }
                            }
                        }
                    }
                    sheet.Save(Path.Combine(folder, "shapes-tray.png"), ImageFormat.Png);
                }

                foreach (int size in new[] { 16, 24, 32 })
                {
                    Bitmap[] icons = new Bitmap[shapes];
                    try
                    {
                        for (int n = 0; n < shapes; n++) icons[n] = Painter.TrayIcon(size, Assets.Find("citro"), states[2], "auto", Painter.Styles[n][0]);
                        int least = int.MaxValue;
                        string pairs = "";
                        for (int a = 0; a < shapes; a++)
                        {
                            for (int b = a + 1; b < shapes; b++)
                            {
                                int apart = Apart(icons[a], icons[b]);
                                least = Math.Min(least, apart);
                                pairs += " " + apart;
                            }
                        }
                        Check(report, ref failures, "the four shapes are four different tray icons at " + size + " pixels", least >= size * size / 12, "pixels that differ, pair by pair:" + pairs);
                    }
                    finally
                    {
                        foreach (Bitmap icon in icons) if (icon != null) icon.Dispose();
                    }
                }

                // ---- Halo: the ring is full from the top clockwise as far as the charge goes
                foreach (int size in new[] { 16, 32, 48 })
                {
                    float c = size / 2f, r = size * 0.42f;
                    int east = (int)(c + r - 0.5f), west = (int)(c - r), mid = (int)c;
                    using (Bitmap more = Painter.TrayIcon(size, Assets.Find("citro"), State(0.65f, false), "auto", "halo"))
                    using (Bitmap less = Painter.TrayIcon(size, Assets.Find("citro"), State(0.15f, false), "auto", "halo"))
                    using (Bitmap full = Painter.TrayIcon(size, Assets.Find("citro"), State(1f, false), "auto", "halo"))
                    {
                        Check(report, ref failures, "Halo at " + size + " pixels, 65%: the ring is full on the right and empty on the left",
                            Near(more.GetPixel(east, mid), good, 45) && Near(more.GetPixel(west, mid), track, 45), more.GetPixel(east, mid) + " and " + more.GetPixel(west, mid));
                        Check(report, ref failures, "Halo at " + size + " pixels, 15%: empty on the right too", Near(less.GetPixel(east, mid), track, 45), less.GetPixel(east, mid).ToString());
                        Check(report, ref failures, "Halo at " + size + " pixels, 100%: full all round",
                            Near(full.GetPixel(east, mid), good, 45) && Near(full.GetPixel(west, mid), good, 45) && Near(full.GetPixel(mid, (int)(c + r - 0.5f)), good, 45), full.GetPixel(west, mid).ToString());
                    }
                }

                // ---- Health bar: five blocks, and as many of them full as there are fifths of charge
                foreach (int size in new[] { 16, 20, 24, 32, 48 })
                {
                    int[] want = { 5, 3, 1 };
                    float[] levels = { 1f, 0.6f, 0.2f };
                    for (int i = 0; i < levels.Length; i++)
                    {
                        using (Bitmap icon = Painter.TrayIcon(size, Assets.Find("citro"), State(levels[i], false), "auto", "health"))
                        {
                            // read the row through the middle of the blocks: runs of the fill colour, runs of the empty colour
                            int strip = Math.Max(4, (int)Math.Round(size * 0.25f)), pad = Math.Max(1, strip / 4);
                            int y = size - strip + pad + (strip - 2 * pad) / 2;
                            int filled = 0, blocks = 0;
                            bool inBlock = false;
                            for (int x = 0; x < size; x++)
                            {
                                Color p = icon.GetPixel(x, y);
                                bool fill = Near(p, good, 40) || Near(p, low, 40), block = fill || Near(p, empty, 30);
                                if (block && !inBlock)
                                {
                                    blocks++;
                                    if (fill) filled++;
                                }
                                inBlock = block;
                            }
                            Check(report, ref failures, "Health bar at " + size + " pixels, " + (int)(levels[i] * 100) + "%: " + want[i] + " of 5 blocks are full", blocks == 5 && filled == want[i], filled + " of " + blocks + " in row " + y);
                        }
                    }
                }

                // ---- Peekaboo: a battery under the face, full on the left and empty on the right at 35%
                using (Bitmap icon = Painter.TrayIcon(32, Assets.Find("citro"), State(0.35f, false), "auto", "peek"))
                {
                    Color left = icon.GetPixel(6, 25), right = icon.GetPixel(24, 25);
                    Check(report, ref failures, "Peekaboo at 32 pixels, 35%: the small battery is part full", Near(left, ColorTranslator.FromHtml("#FFB703"), 45) && Near(right, Color.White, 20), left + " and " + right);
                }
                using (Bitmap up = Assets.Face(Assets.Find("mocha"), 2))
                using (Bitmap down = Assets.Face(Assets.Find("mocha"), 2, true))
                using (Bitmap same = Assets.Face(Assets.Find("citro"), 2, true))
                using (Bitmap citro = Assets.Face(Assets.Find("citro"), 2))
                {
                    Check(report, ref failures, "Mocha lowers the cup to look over the battery, Citro stands as always", Apart(up, down) > 40 && Apart(same, citro) == 0, Apart(up, down) + " and " + Apart(same, citro));
                }

                // ---- the floating battery
                float k = 1.2f;
                using (Bitmap sheet = new Bitmap(shapes * 310 + 10, ids.Length * 200 + 10, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(sheet))
                {
                    g.Clear(Color.FromArgb(0x4A, 0x6F, 0xA5));
                    for (int h = 0; h < ids.Length; h++)
                    {
                        for (int n = 0; n < shapes; n++)
                        {
                            SizeF units = Painter.SceneSize(Painter.Styles[n][0]);
                            using (Bitmap scene = Painter.Scene(Assets.Find(ids[h]), states[(h + n) % states.Length], h % 2 == 0 ? "auto" : "hero", k, Painter.Styles[n][0]))
                            {
                                g.DrawImageUnscaled(scene, 10 + n * 310, 10 + h * 200);
                                bool sized = scene.Width == (int)Math.Ceiling(units.Width * k) && scene.Height == (int)Math.Ceiling(units.Height * k);
                                int solid = 0;
                                for (int y = 0; y < scene.Height; y += 3) for (int x = 0; x < scene.Width; x += 3) if (scene.GetPixel(x, y).A > 128) solid++;
                                bool clear = scene.GetPixel(0, 0).A == 0 && scene.GetPixel(scene.Width - 1, 0).A == 0;
                                if (h == 0) Check(report, ref failures, "the floating battery as " + Painter.Styles[n][1] + " has its size and its sticker shape", sized && clear && solid > 900, scene.Size + ", " + solid + " pixels");
                            }
                        }
                    }
                    sheet.Save(Path.Combine(folder, "shapes-floating.png"), ImageFormat.Png);
                }

                // ---- the taskbar battery, on a dark and a light taskbar of two heights
                Color[] bars = { Color.FromArgb(0x1C, 0x1C, 0x1C), Color.FromArgb(0xF3, 0xF3, 0xF3) };
                int[] heights = { 48, 72 };
                using (Bitmap sheet = new Bitmap(shapes * 3 * 150 + 10, bars.Length * (48 + 72 + 20) + 10, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(sheet))
                {
                    g.Clear(Color.FromArgb(0x70, 0x70, 0x70));
                    int y = 10;
                    foreach (Color bar in bars)
                    {
                        foreach (int h in heights)
                        {
                            using (SolidBrush strip = new SolidBrush(bar)) g.FillRectangle(strip, 0, y, sheet.Width, h);
                            for (int n = 0; n < shapes; n++)
                            {
                                for (int c = 0; c < 3; c++)
                                {
                                    int wide = 66 * h / 48, narrow = 28 * h / 48, x = 10 + (n * 3 + c) * 150;
                                    using (Bitmap a = Painter.TaskbarBadge(new Size(wide, h), Assets.Find(ids[c]), states[c * 2], "auto", bar, Painter.Styles[n][0]))
                                    using (Bitmap b = Painter.TaskbarBadge(new Size(narrow, h), Assets.Find(ids[c]), states[c * 2 + 1], "auto", bar, Painter.Styles[n][0]))
                                    {
                                        g.DrawImageUnscaled(a, x, y);
                                        g.DrawImageUnscaled(b, x + wide + 8, y);
                                        // the middle band hides the Windows icon: no see-through pixel in it
                                        int top, band, holes = 0;
                                        Painter.BadgeBand(h, out top, out band);
                                        for (int px = 1; px < a.Width - 1; px++) if (a.GetPixel(px, top + band / 2).A < 255) holes++;
                                        if (c == 0) Check(report, ref failures, "the taskbar battery as " + Painter.Styles[n][1] + " covers the Windows icon (" + h + " pixels high)", holes == 0, holes + " see-through pixels");
                                    }
                                }
                            }
                            y += h + 10;
                        }
                    }
                    sheet.Save(Path.Combine(folder, "shapes-badge.png"), ImageFormat.Png);
                }

                // ---- the card
                Size cardSize = new Size(450, 444);
                using (Bitmap sheet = new Bitmap((cardSize.Width + 10) * shapes + 10, cardSize.Height + 20, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(sheet))
                {
                    g.Clear(Color.FromArgb(0x22, 0x22, 0x22));
                    for (int n = 0; n < shapes; n++)
                    {
                        using (Bitmap one = new Bitmap(cardSize.Width, cardSize.Height, PixelFormat.Format32bppArgb))
                        {
                            using (Graphics cg = Graphics.FromImage(one)) Painter.Card(cg, cardSize, Assets.Find(ids[n]), states[n + 1], "auto", Painter.Styles[n][0]);
                            g.DrawImageUnscaled(one, 10 + n * (cardSize.Width + 10), 10);
                        }
                    }
                    sheet.Save(Path.Combine(folder, "shapes-card.png"), ImageFormat.Png);
                }

                Check(report, ref failures, "a shape that is not known is shown as Sidekick", Painter.KnownStyle("ring of fire") == "sidekick" && Painter.KnownStyle("health") == "health", Painter.KnownStyle("ring of fire"));
            }
            catch (Exception ex)
            {
                failures++;
                report.Add("FAIL  " + ex);
            }
            report.Insert(0, failures == 0 ? "all checks passed" : failures + " check(s) FAILED");
            File.WriteAllLines(Path.Combine(folder, "shape-tests.txt"), report.ToArray());
            return failures;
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
                                using (Bitmap icon = Painter.TrayIcon(size, Assets.Heroes[r], states[c], "auto", "sidekick"))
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
                        using (Bitmap scene = Painter.Scene(Assets.Find(ids[i]), states[i % states.Length], palettes[i % palettes.Length], k, "sidekick"))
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
                                Painter.Card(cg, cardSize, Assets.Find(cardIds[i]), cardStates[i], "auto", "sidekick");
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
                                    using (Bitmap badge = Painter.TaskbarBadge(new Size(w, h), Assets.Find(badgeIds[n % badgeIds.Length]), states[n], n % 3 == 2 ? "hero" : "auto", bar, "sidekick"))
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

                // a picture of the person's own as a hero: two samples, checked and drawn
                failed += PictureTest(folder, null);

                // the four battery shapes: in the tray, on the taskbar, floating and on the card
                failed += ShapeTest(folder);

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
            if (args.Length >= 2 && args[0] == "--picture-test")
            {
                string[] files = new string[args.Length - 2];
                Array.Copy(args, 2, files, 0, files.Length);
                return RenderTest.PictureTest(args[1], files) == 0 ? 0 : 2;
            }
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
                    Pictures.Load();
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
