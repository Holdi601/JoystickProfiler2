using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using JoyPro.DeviceReference;

namespace JoyPro.Engine
{
    // The cheat sheet of the keyboard or the mouse ("layout render --device Keyboard", "layout kneeboard --device Mouse"):
    // drawn like the Layout page's keyboard (DeviceReference/KeyboardPainter.cs), one keyboard per modifier combination
    // with enough binds, the other binds as a list below. It needs no layout file and is only made when the device is asked for.
    internal static class EngineKeyboardSheet
    {
        // A combination gets a keyboard of its own from this many binds on, at most MostBoards of them.
        private const int EnoughBinds = 4, MostBoards = 4;

        // The keyboard as the user picked it on the Layout page (--keyboard-size, --keyboard-labels, --keyboard-shape).
        internal static string Size = "full";
        internal static string LabelsOf = KeyboardBoards.Automatic;
        internal static string Shape = KeyboardBoards.Automatic;

        // Takes the options; the text is the error ("" = fine).
        internal static string TakeOptions(string size, string labels, string shape)
        {
            if (!string.IsNullOrWhiteSpace(size))
            {
                Size = size.Trim().ToLowerInvariant();
                if (KeyboardBoards.Sizes.All(s => s.Key != Size))
                    return "Invalid --keyboard-size value '" + size + "'. Use " + string.Join(", ", KeyboardBoards.Sizes.Select(s => s.Key)) + ".";
            }
            if (!string.IsNullOrWhiteSpace(labels))
            {
                LabelsOf = labels.Trim().ToLowerInvariant();
                if (LabelsOf != KeyboardBoards.Automatic && KeyboardBoards.Layouts.All(l => l.Key != LabelsOf))
                    return "Invalid --keyboard-labels value '" + labels + "'. Use auto, " + string.Join(", ", KeyboardBoards.Layouts.Select(l => l.Key)) + ".";
            }
            if (!string.IsNullOrWhiteSpace(shape))
            {
                Shape = shape.Trim().ToLowerInvariant();
                if (Shape != KeyboardBoards.Automatic && Shape != "iso" && Shape != "ansi")
                    return "Invalid --keyboard-shape value '" + shape + "'. Use auto, iso or ansi.";
            }
            return string.Empty;
        }

        internal static KeyLabels Labels()
        {
            return KeyboardBoards.Labels(LabelsOf);
        }

        // The binds on the device for one aircraft (game null: every relation by its name).
        internal static List<KeyUse> UsesOf(string device, string game, string plane)
        {
            List<KeyUse> uses = new List<KeyUse>();
            foreach (KeyValuePair<string, Bind> entry in MultiBind.WithActiveExtras(InternalDataManagement.AllBinds))
            {
                Bind bind = entry.Value;
                if (bind == null || bind.Rl == null || !string.Equals((bind.Joystick ?? string.Empty).Trim(), device, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (game != null && !EngineLayoutRenderer.RelationHasActivePlane(bind.Rl, game, plane))
                    continue;
                string input = ((bind.Rl.ISAXIS ? bind.JAxis : bind.JButton) ?? string.Empty).Trim();
                if (input.Length == 0)
                    input = ((string.IsNullOrWhiteSpace(bind.JButton) ? bind.JAxis : bind.JButton) ?? string.Empty).Trim();
                if (input.Length == 0)
                    continue;
                string name = (bind.Rl.NAME ?? entry.Key ?? string.Empty).Trim();
                string title = game == null ? string.Empty : EngineLayoutRenderer.RelationDescriptionForGamePlane(bind.Rl, game, plane);
                uses.Add(new KeyUse
                {
                    Key = input, Relation = name, Title = title.Length > 0 ? title : name,
                    Modifiers = (bind.AllReformers ?? new List<string>()).Select(r => (r ?? string.Empty).Split('\u00A7')[0].Trim()).Where(r => r.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                });
            }
            return uses;
        }

        // The profile's modifiers, and the keys its binds hold.
        internal static KeyboardModifiers Modifiers()
        {
            KeyboardModifiers modifiers = new KeyboardModifiers();
            foreach (KeyValuePair<string, Modifier> entry in InternalDataManagement.AllModifiers ?? new Dictionary<string, Modifier>())
                if (entry.Value != null)
                    modifiers.Add(entry.Key, entry.Value.device, entry.Value.key);
            foreach (KeyValuePair<string, Bind> entry in MultiBind.WithActiveExtras(InternalDataManagement.AllBinds))
            {
                foreach (string reformer in entry.Value == null ? new List<string>() : entry.Value.AllReformers ?? new List<string>())
                {
                    string[] parts = (reformer ?? string.Empty).Split('\u00A7');
                    if (parts.Length >= 3)
                        modifiers.Add(parts[0], parts[1], parts[2]);
                }
            }
            return modifiers;
        }

        internal static Bitmap Render(string device, string game, string plane, bool dark, int printWidth)
        {
            bool mouse = KeyboardBoards.IsMouse(device);
            List<KeyUse> uses = UsesOf(device, game, plane);
            KeyboardModifiers modifiers = Modifiers();
            KeyLabels labels = Labels();
            string shape = Shape == "iso" || Shape == "ansi" ? Shape : labels.Shape;
            KeyboardBoard board = mouse ? KeyboardBoards.MouseBoard(new HashSet<string>(uses.Select(u => KeyboardBoards.Canonical(u.Key)), StringComparer.OrdinalIgnoreCase)) : KeyboardBoards.Board(Size, shape, false);

            List<List<string>> combinations = uses.Select(u => modifiers.SlotsOf(u.Modifiers)).GroupBy(s => string.Join("+", s), StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Key.Length > 0 && g.Count() >= EnoughBinds).OrderByDescending(g => g.Count()).Take(MostBoards - 1).Select(g => g.First()).ToList();
            combinations.Insert(0, new List<string>());
            HashSet<string> shown = new HashSet<string>(combinations.Select(c => string.Join("+", c)), StringComparer.OrdinalIgnoreCase);
            HashSet<string> parts = new HashSet<string>(board.Parts.Select(p => p.Id), StringComparer.OrdinalIgnoreCase);
            // The rest: combinations with few binds, keys this size does not have, further binds of a key.
            List<string> rest = new List<string>();
            foreach (IGrouping<string, KeyUse> key in uses.GroupBy(u => string.Join("+", modifiers.SlotsOf(u.Modifiers)) + "\u001F" + KeyboardBoards.Canonical(u.Key), StringComparer.OrdinalIgnoreCase))
            {
                string id = KeyboardBoards.Canonical(key.First().Key);
                bool drawn = shown.Contains(key.Key.Split('\u001F')[0]) && parts.Contains(id);
                string name = string.Join(" + ", modifiers.SlotsOf(key.First().Modifiers).Select(s => SlotLabel(s, labels)).Concat(new[] { NameOf(id, board, labels) }));
                List<string> titles = key.OrderBy(u => u.Title, StringComparer.OrdinalIgnoreCase).Select(u => u.Title).Distinct().ToList();
                if (!drawn || titles.Count > 1)
                    rest.Add(name + "\u001F" + string.Join(", ", titles));
            }
            rest.Sort(StringComparer.OrdinalIgnoreCase);

            // Drawn on a page of its own size, 100 pixels a key, then put to the print width.
            const float unit = 100, margin = 60, header = 130, caption = 58, line = 38;
            float width = Math.Max(mouse ? 2000 : 1500, (float)board.Width * unit + 2 * margin), left = (width - (float)board.Width * unit) / 2;
            int columns = Math.Max(1, (int)(width / 780));
            int lines = (rest.Count + columns - 1) / columns;
            bool captions = combinations.Count > 1;
            float height = header + combinations.Count * ((float)board.Height * unit + (captions ? caption : 0) + 30) + (rest.Count > 0 ? caption + lines * line : 0) + margin * 0.6f;
            float scale = printWidth > 0 ? printWidth / width : 1;

            KeyboardPalette palette = KeyboardPalette.Sheet(dark);
            Bitmap page = new Bitmap(Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)), PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(page))
            using (Surface surface = new Surface(g))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(dark ? Color.FromArgb(0x0F, 0x18, 0x29) : Color.FromArgb(0xF4, 0xF7, 0xFB));
                g.ScaleTransform(scale, scale);
                string gameName = EngineLayoutRenderer.HeaderGame(game), planeName = EngineLayoutRenderer.HeaderPlane(game, plane);
                string title = game == null ? "All games" : gameName == planeName ? gameName : planeName;
                double titleWidth = surface.Measure(device, 40, true);
                surface.Text(device, width - margin - titleWidth, 38, 40, true, palette.Muted);
                surface.Text(KeyText.Line(title, width - 3 * margin - titleWidth, 48, true, surface), margin, 32, 48, true, palette.Label);

                float y = header;
                foreach (List<string> combination in combinations)
                {
                    if (captions)
                    {
                        surface.Text(combination.Count == 0 ? "Without modifiers" : string.Join(" + ", combination.Select(s => SlotLabel(s, labels))), left, y, 30, true, combination.Count == 0 ? palette.Label : palette.HeldText);
                        y += caption;
                    }
                    List<KeyCell> cells = KeyboardSheet.Build(board, labels, uses, null, modifiers, combination);
                    // A paper says what a key does here; the other combinations have pictures and lines of their own.
                    foreach (KeyCell cell in cells)
                        cell.More = 0;
                    new KeyboardPainter(surface, palette, unit, left, y) { MinText = 11.5, MaxText = 21 }.Draw(board, cells);
                    y += (float)board.Height * unit + 30;
                }
                if (rest.Count > 0)
                {
                    surface.Text("Also", margin, y, 30, true, palette.Label);
                    y += caption;
                    double column = (width - 2 * margin) / columns;
                    for (int i = 0; i < rest.Count; i++)
                    {
                        string[] text = rest[i].Split('\u001F');
                        double x = margin + i / lines * column, top = y + i % lines * line;
                        string key = KeyText.Line(text[0], column * 0.5, 24, true, surface);
                        surface.Text(key, x, top, 24, true, palette.HeldText);
                        double used = surface.Measure(key, 24, true) + 18;
                        surface.Text(KeyText.Line(text[1], column - used - 24, 24, false, surface), x + used, top, 24, false, palette.Text);
                    }
                }
            }
            return page;
        }

        internal static string NameOf(string key, KeyboardBoard board, KeyLabels labels)
        {
            KeyPart part = board == null || !board.IsMouse ? null : board.Part(key);
            return part != null ? part.Name : labels.LongOf(key, null);
        }

        internal static string SlotLabel(string slot, KeyLabels labels)
        {
            switch (slot)
            {
                case KeyboardModifiers.Ctrl: return labels.Of("LeftControl");
                case KeyboardModifiers.Shift: return labels.Of("LeftShift");
                case KeyboardModifiers.Alt: return labels.Of("LeftAlt");
                case KeyboardModifiers.Win: return labels.Of("LeftWindowsKey");
                default: return slot;
            }
        }

        private sealed class Surface : IKeyboardSurface, IDisposable
        {
            private static readonly string Family = new[] { "Bahnschrift SemiCondensed", "Bahnschrift", "Segoe UI", "Arial" }.FirstOrDefault(Installed) ?? "Arial";
            private readonly Graphics graphics;
            private readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
            private readonly StringFormat format = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoClip | StringFormatFlags.NoWrap };

            public Surface(Graphics graphics)
            {
                this.graphics = graphics;
            }

            private static bool Installed(string name)
            {
                using (Font font = new Font(name, 10))
                    return string.Equals(font.OriginalFontName ?? font.Name, font.Name, StringComparison.OrdinalIgnoreCase);
            }

            private Font FontOf(double size, bool bold)
            {
                string key = size.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + (bold ? "b" : string.Empty);
                Font font;
                if (!fonts.TryGetValue(key, out font))
                    fonts[key] = font = new Font(Family, (float)size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
                return font;
            }

            public double Measure(string text, double size, bool bold)
            {
                return text.Length == 0 ? 0 : graphics.MeasureString(text, FontOf(size, bold), PointF.Empty, format).Width;
            }

            public void Text(string text, double x, double y, double size, bool bold, uint color)
            {
                using (SolidBrush brush = new SolidBrush(Color.FromArgb(unchecked((int)color))))
                    graphics.DrawString(text, FontOf(size, bold), brush, (float)x, (float)y, format);
            }

            public void Line(double x1, double y1, double x2, double y2, uint color, double thickness)
            {
                using (Pen pen = new Pen(Color.FromArgb(unchecked((int)color)), (float)thickness) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    graphics.DrawLine(pen, (float)x1, (float)y1, (float)x2, (float)y2);
            }

            public void Polygon(double[] points, double[] radii, uint fill, uint stroke, double thickness, bool dashed)
            {
                int count = points.Length / 2;
                using (GraphicsPath path = new GraphicsPath())
                {
                    for (int i = 0; i < count; i++)
                    {
                        PointF p = At(points, i, count), from = Toward(p, At(points, i - 1, count), radii[i]), to = Toward(p, At(points, i + 1, count), radii[i]);
                        const float k = 0.5523f;
                        path.AddBezier(from, new PointF(from.X + (p.X - from.X) * k, from.Y + (p.Y - from.Y) * k), new PointF(to.X + (p.X - to.X) * k, to.Y + (p.Y - to.Y) * k), to);
                    }
                    path.CloseFigure();
                    if (fill != 0)
                        using (SolidBrush brush = new SolidBrush(Color.FromArgb(unchecked((int)fill))))
                            graphics.FillPath(brush, path);
                    if (stroke != 0 && thickness > 0)
                        using (Pen pen = new Pen(Color.FromArgb(unchecked((int)stroke)), (float)thickness))
                        {
                            if (dashed)
                                pen.DashPattern = new[] { 3f, 2.2f };
                            graphics.DrawPath(pen, path);
                        }
                }
            }

            private static PointF At(double[] points, int i, int count)
            {
                int n = (i + count) % count;
                return new PointF((float)points[n * 2], (float)points[n * 2 + 1]);
            }

            private static PointF Toward(PointF p, PointF other, double radius)
            {
                double dx = other.X - p.X, dy = other.Y - p.Y, length = Math.Sqrt(dx * dx + dy * dy);
                if (length < 0.01)
                    return p;
                double part = Math.Min(radius, length / 2) / length;
                return new PointF((float)(p.X + dx * part), (float)(p.Y + dy * part));
            }

            public void Dispose()
            {
                foreach (Font font in fonts.Values)
                    font.Dispose();
                format.Dispose();
            }
        }
    }
}
