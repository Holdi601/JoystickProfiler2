#if NET
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Linq;

namespace JoyPro.DeviceReference
{
    // Where the keyboard is drawn: the app's canvas or the engine's picture. Colours are 0xAARRGGBB, 0 = none.
    public interface IKeyboardSurface
    {
        double Measure(string text, double size, bool bold);

        // (x, y): the top left corner of the text's line.
        void Text(string text, double x, double y, double size, bool bold, uint color);

        // Closed, with rounded corners: one radius per point.
        void Polygon(double[] points, double[] radii, uint fill, uint stroke, double thickness, bool dashed);

        void Line(double x1, double y1, double x2, double y2, uint color, double thickness);
    }

    public sealed class KeyboardPalette
    {
        public uint Key, KeyBorder, Label, Muted, Text;
        public uint Profile, ProfileBorder, Game, GameBorder, GameText, Conflict, ConflictBorder, ConflictText;
        public uint Held, HeldBorder, HeldText, Selected, Hover, Body, BodyBorder;

        // The cheat sheets' colours (the app takes its theme's).
        public static KeyboardPalette Sheet(bool dark)
        {
            return dark
                ? new KeyboardPalette
                {
                    Key = 0xFF1B2742, KeyBorder = 0xFF33476E, Label = 0xFFE5ECF6, Muted = 0xFF93A4BF, Text = 0xFFF1F5FB, Profile = 0xFF1D3F7C, ProfileBorder = 0xFF5B93F5,
                    Game = 0xFF1B2742, GameBorder = 0xFF93A4BF, GameText = 0xFFB9C6DA, Conflict = 0xFF5A3413, ConflictBorder = 0xFFF59E0B, ConflictText = 0xFFFDE68A,
                    Held = 0xFF3D3A1E, HeldBorder = 0xFFFCD34D, HeldText = 0xFFFDE68A, Selected = 0xFFFFFFFF, Hover = 0xFF93C5FD, Body = 0xFF16223A, BodyBorder = 0xFF3A4D75
                }
                : new KeyboardPalette
                {
                    Key = 0xFFFFFFFF, KeyBorder = 0xFFB8C4D6, Label = 0xFF0F172A, Muted = 0xFF4B5A70, Text = 0xFF0F172A, Profile = 0xFFDBE8FE, ProfileBorder = 0xFF2563EB,
                    Game = 0xFFFFFFFF, GameBorder = 0xFF64748B, GameText = 0xFF475569, Conflict = 0xFFFFEDD5, ConflictBorder = 0xFFC2620A, ConflictText = 0xFF7C2D12,
                    Held = 0xFFFEF3C7, HeldBorder = 0xFFB45309, HeldText = 0xFF92400E, Selected = 0xFF0F172A, Hover = 0xFF2563EB, Body = 0xFFF1F5FA, BodyBorder = 0xFFB8C4D6
                };
        }
    }

    // Draws a board: the same drawing in the app, in its PNG and in the engine's cheat sheets. A bound key is filled and
    // has a bar at its lower edge, a key of the game has a dashed edge, a conflict has a warning triangle: the states can
    // be told apart without the colours.
    public sealed class KeyboardPainter
    {
        private const double LineHeight = 1.18;

        private readonly IKeyboardSurface surface;
        private readonly KeyboardPalette palette;
        // Pixels per key unit, the place of the board's corner.
        private readonly double unit, left, top;

        // The smallest text of an action on a key.
        public double MinText = 9;
        public double MaxText = 14;
        public string Selected = string.Empty;
        public string Hover = string.Empty;

        public KeyboardPainter(IKeyboardSurface surface, KeyboardPalette palette, double unit, double left, double top)
        {
            this.surface = surface;
            this.palette = palette;
            this.unit = unit;
            this.left = left;
            this.top = top;
        }

        // A small key in a state's look, for a legend.
        public static void Swatch(IKeyboardSurface surface, KeyboardPalette palette, KeyState state, double x, double y, double size)
        {
            KeyboardPainter painter = new KeyboardPainter(surface, palette, size, x, y);
            KeyCell cell = new KeyCell { State = state };
            double edge = size - 2;
            surface.Polygon(Rectangle(x + 1, y + 1, edge, edge), Radii(3.5), painter.FillOf(cell), painter.BorderOf(cell), state == KeyState.Free ? 1 : 1.4, state == KeyState.Game);
            if (state == KeyState.Profile)
                surface.Polygon(Rectangle(x + size * 0.25, y + size * 0.68, size * 0.5, 2), Radii(1), painter.BorderOf(cell), 0, 0, false);
            if (state == KeyState.Conflict)
                painter.Warning(x + size * 0.22, y + size * 0.24, size * 0.56);
        }

        public void Draw(KeyboardBoard board, IList<KeyCell> cells)
        {
            if (board.IsMouse)
                DrawMouse(board, cells);
            foreach (KeyCell cell in cells)
                DrawKey(cell, board.IsMouse);
        }

        private void DrawMouse(KeyboardBoard board, IList<KeyCell> cells)
        {
            foreach (KeyCell cell in cells.Where(c => c.Part.HasSpot))
            {
                KeyPart p = cell.Part;
                bool onLeft = p.X < board.Width / 2;
                double x = onLeft ? p.X + p.W : p.X, y = p.Y + p.H / 2, bend = onLeft ? x + 0.35 : x - 0.35;
                uint color = cell.State == KeyState.Free ? palette.KeyBorder : BorderOf(cell);
                // Lines first: the mouse lies over their ends.
                surface.Line(X(x), Y(y), X(bend), Y(y), color, 1.2);
                surface.Line(X(bend), Y(y), X(p.SpotX), Y(p.SpotY), color, 1.2);
            }
            foreach (MouseShape shape in board.Shapes)
            {
                KeyCell cell = cells.FirstOrDefault(c => c.Part.Id == shape.Part);
                bool marked = shape.Part.Length > 0 && (shape.Part == Selected || shape.Part == Hover);
                uint fill = cell == null ? palette.Body : cell.State == KeyState.Free ? palette.Key : FillOf(cell);
                uint border = cell == null ? palette.BodyBorder : marked ? palette.Hover : cell.State == KeyState.Free ? palette.BodyBorder : BorderOf(cell);
                Box(shape.X, shape.Y, shape.W, shape.H, shape.Radii.Select(r => r * unit).ToArray(), fill, border, marked ? 2 : 1.2, !marked && cell != null && cell.State == KeyState.Game);
            }
            // The end of each line, over the mouse.
            foreach (KeyCell cell in cells.Where(c => c.Part.HasSpot))
            {
                double r = Math.Max(2.2, unit * 0.055), x = X(cell.Part.SpotX), y = Y(cell.Part.SpotY);
                surface.Polygon(new[] { x - r, y - r, x + r, y - r, x + r, y + r, x - r, y + r }, new[] { r, r, r, r }, cell.State == KeyState.Free ? palette.Muted : BorderOf(cell), 0, 0, false);
            }
        }

        private void DrawKey(KeyCell cell, bool row)
        {
            KeyPart p = cell.Part;
            double gap = Math.Max(1.2, unit * 0.035), radius = Math.Max(3, unit * 0.1);
            double x = X(p.X) + gap, y = Y(p.Y) + gap, w = p.W * unit - 2 * gap, h = p.H * unit - 2 * gap;
            bool selected = p.Id == Selected, hover = p.Id == Hover;
            uint fill = FillOf(cell), border = selected ? palette.Selected : hover ? palette.Hover : BorderOf(cell);
            double thickness = selected ? 2.4 : hover ? 2 : cell.State == KeyState.Free && !cell.Held ? 1 : 1.4;
            bool dashed = cell.State == KeyState.Game && !selected && !hover && !cell.Held;
            if (p.HasSecond)
            {
                double x2 = X(p.X2) + gap, bottom = Y(p.Y2 + p.H2) - gap;
                surface.Polygon(new[] { x, y, x + w, y, x + w, bottom, x2, bottom, x2, y + h, x, y + h }, new[] { radius, radius, radius, radius, 2, radius }, fill, border, thickness, dashed);
            }
            else
            {
                Box(p.X + gap / unit, p.Y + gap / unit, w / unit, h / unit, new[] { radius, radius, radius, radius }, fill, border, thickness, dashed);
            }

            uint text = TextOf(cell), label = cell.State == KeyState.Free && !cell.Held ? palette.Muted : text;
            double pad = Math.Max(3, unit * 0.09), labelSize = row ? Clamp(unit * 0.25, 12, 17) : Clamp(unit * 0.2, 8, 17);
            double textLeft = x + pad, textWidth = w - 2 * pad, textTop = y + pad * 0.7;
            double right = x + w - pad;

            // The marks in the upper right corner: more binds, conflict.
            double markSize = Clamp(unit * (row ? 0.2 : 0.16), 7.5, 12), markTop = y + pad * 0.7;
            if (cell.More > 0 && w > 26)
            {
                string more = "+" + cell.More;
                double width = surface.Measure(more, markSize, true) + markSize * 0.6, height = markSize * 1.3;
                right -= width;
                surface.Polygon(Rectangle(right, markTop, width, height), Radii(height / 2), palette.Key, cell.State == KeyState.Free ? palette.KeyBorder : BorderOf(cell), 1, false);
                surface.Text(more, right + markSize * 0.3, markTop + markSize * 0.05, markSize, true, palette.Label);
                right -= 3;
            }
            if (cell.State == KeyState.Conflict)
            {
                double size = markSize * 1.35;
                right -= size;
                Warning(right, markTop, size);
                right -= 3;
            }

            // A bound key: the bar at its lower edge.
            double barHeight = 0;
            if (cell.State == KeyState.Profile || cell.State == KeyState.Conflict)
            {
                barHeight = Math.Max(2, unit * 0.04);
                double barX = p.HasSecond ? X(p.X2) + gap : x, barWidth = p.HasSecond ? p.W2 * unit - 2 * gap : w, barY = (p.HasSecond ? Y(p.Y2 + p.H2) - gap : y + h) - barHeight - pad * 0.45;
                surface.Polygon(Rectangle(barX + pad, barY, barWidth - 2 * pad, barHeight), Radii(barHeight / 2), cell.Dim ? Pale(BorderOf(cell)) : BorderOf(cell), 0, 0, false);
                barHeight += pad * 0.6;
            }

            double labelRoom = right - textLeft;
            double fitted = labelSize;
            while (fitted > 6.5 && surface.Measure(cell.Label, fitted, true) > labelRoom)
                fitted -= 0.5;
            if (row)
            {
                // The mouse's boxes: the part's name above, what it does below.
                string name = KeyText.Line(cell.Label, labelRoom, fitted, true, surface);
                surface.Text(name, textLeft, textTop, fitted, true, cell.Dim ? Pale(label) : label);
            }
            else
            {
                surface.Text(cell.Label, textLeft, textTop + (labelSize - fitted) * 0.5, fitted, true, cell.Dim ? Pale(label) : label);
            }

            string shown = cell.Text.Length > 0 ? (cell.Combination.Length > 0 ? cell.Combination + ": " : string.Empty) + cell.Text : cell.ModifierName;
            double bodyTop = textTop + labelSize * LineHeight;
            double bodyHeight = y + h - barHeight - pad * 0.4 - bodyTop;
            if (shown.Length == 0 || textWidth < 24 || bodyHeight < 8)
                return;
            double size0 = Clamp(unit * (row ? 0.24 : 0.17), row ? Math.Max(MinText, 11.5) : MinText, row ? Math.Max(MaxText, 15) : MaxText);
            KeyText fit = KeyText.Fit(shown, textWidth, bodyHeight, size0, MinText, LineHeight, surface);
            for (int i = 0; i < fit.Lines.Count; i++)
                surface.Text(fit.Lines[i], textLeft, bodyTop + i * fit.Size * LineHeight, fit.Size, false, cell.Dim ? Pale(text) : text);
        }

        private void Warning(double x, double y, double size)
        {
            double h = size * 0.9;
            surface.Polygon(new[] { x + size / 2, y, x + size, y + h, x, y + h }, new[] { size * 0.12, size * 0.12, size * 0.12 }, palette.ConflictBorder, 0, 0, false);
            double line = Math.Max(1.2, size * 0.12);
            surface.Line(x + size / 2, y + h * 0.36, x + size / 2, y + h * 0.66, palette.Conflict, line);
            surface.Line(x + size / 2, y + h * 0.78, x + size / 2, y + h * 0.86, palette.Conflict, line);
        }

        private uint FillOf(KeyCell cell)
        {
            uint fill = cell.Held ? palette.Held : cell.State == KeyState.Profile ? palette.Profile : cell.State == KeyState.Conflict ? palette.Conflict : cell.State == KeyState.Game ? palette.Game : palette.Key;
            return cell.Dim ? Pale(fill) : fill;
        }

        private uint BorderOf(KeyCell cell)
        {
            uint border = cell.Held ? palette.HeldBorder : cell.State == KeyState.Profile ? palette.ProfileBorder : cell.State == KeyState.Conflict ? palette.ConflictBorder
                : cell.State == KeyState.Game ? palette.GameBorder : palette.KeyBorder;
            return cell.Dim ? Pale(border) : border;
        }

        private uint TextOf(KeyCell cell)
        {
            return cell.Held ? palette.HeldText : cell.State == KeyState.Conflict ? palette.ConflictText : cell.State == KeyState.Game ? palette.GameText : palette.Text;
        }

        // Half way to the empty key's colour: what the search does not ask for.
        private uint Pale(uint color)
        {
            uint result = 0xFF000000;
            for (int shift = 0; shift < 24; shift += 8)
                result |= (((color >> shift) & 0xFF) * 38 + ((palette.Key >> shift) & 0xFF) * 62) / 100 << shift;
            return result;
        }

        private void Box(double x, double y, double w, double h, double[] radii, uint fill, uint stroke, double thickness, bool dashed)
        {
            surface.Polygon(Rectangle(X(x), Y(y), w * unit, h * unit), radii, fill, stroke, thickness, dashed);
        }

        private static double[] Rectangle(double x, double y, double w, double h)
        {
            return new[] { x, y, x + w, y, x + w, y + h, x, y + h };
        }

        private static double[] Radii(double r)
        {
            return new[] { r, r, r, r };
        }

        private double X(double units)
        {
            return left + units * unit;
        }

        private double Y(double units)
        {
            return top + units * unit;
        }

        private static double Clamp(double value, double low, double high)
        {
            return Math.Max(low, Math.Min(high, value));
        }
    }

    // A text broken into the lines of a key, as large as it fits.
    public sealed class KeyText
    {
        public double Size;
        public List<string> Lines = new List<string>();
        // Words were left out (the last line ends in "...").
        public bool Shortened;

        private const string Dots = "\u2026";

        public static KeyText Fit(string text, double width, double height, double largest, double smallest, double lineHeight, IKeyboardSurface surface)
        {
            // First whole words in every size, then long words broken, then without what stands in brackets, then cut.
            string clean = (text ?? string.Empty).Trim();
            string shorter = System.Text.RegularExpressions.Regex.Replace(clean, @"\s*(\([^)]*\)|\[[^\]]*\])", string.Empty).Trim();
            foreach (string candidate in shorter.Length > 0 && shorter != clean ? new[] { clean, shorter } : new[] { clean })
            {
                foreach (bool split in new[] { false, true })
                {
                    for (double size = largest; size >= smallest - 0.01; size -= 0.5)
                    {
                        List<string> lines = Wrap(candidate, width, size, split, surface);
                        if (lines != null && lines.Count * size * lineHeight <= height + 0.5)
                            return new KeyText { Size = size, Lines = lines };
                    }
                }
            }
            List<string> all = Wrap(shorter.Length > 0 ? shorter : clean, width, smallest, true, surface) ?? new List<string> { clean };
            int room = Math.Max(1, (int)Math.Floor((height + 0.5) / (smallest * lineHeight)));
            // "Countermeasures Management Switch - Aft": what comes after the last dash tells the actions of one switch apart,
            // so it stays and the beginning is cut.
            string whole = shorter.Length > 0 ? shorter : clean;
            int dash = whole.LastIndexOf(" - ", StringComparison.Ordinal);
            if (all.Count > room && room > 1 && dash > 0)
            {
                List<string> end = Wrap("- " + whole.Substring(dash + 3), width, smallest, true, surface);
                List<string> start = Wrap(whole.Substring(0, dash), width, smallest, true, surface);
                if (end != null && start != null && end.Count < room)
                {
                    int left = room - end.Count;
                    List<string> lines = start.Take(left).ToList();
                    if (start.Count > left)
                        lines[left - 1] = Line(lines[left - 1].TrimEnd('-') + Dots, width, smallest, false, surface);
                    return new KeyText { Size = smallest, Lines = lines.Concat(end).ToList(), Shortened = start.Count > left };
                }
            }
            KeyText cut = new KeyText { Size = smallest, Lines = all.Take(room).ToList(), Shortened = all.Count > room };
            if (cut.Shortened)
                cut.Lines[room - 1] = Line(cut.Lines[room - 1].TrimEnd('-') + Dots, width, smallest, false, surface);
            return cut;
        }

        // One line, cut with "..." when it is too long.
        public static string Line(string text, double width, double size, bool bold, IKeyboardSurface surface)
        {
            if (surface.Measure(text, size, bold) <= width)
                return text;
            string rest = text.TrimEnd('\u2026');
            while (rest.Length > 1 && surface.Measure(rest.TrimEnd() + Dots, size, bold) > width)
                rest = rest.Substring(0, rest.Length - 1);
            return rest.TrimEnd() + Dots;
        }

        // Null: a word is wider than the line and may not be broken.
        private static List<string> Wrap(string text, double width, double size, bool split, IKeyboardSurface surface)
        {
            List<string> lines = new List<string>();
            string line = string.Empty;
            foreach (string part in text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string word = part;
                if (line.Length > 0 && surface.Measure(line + " " + word, size, false) <= width)
                {
                    line += " " + word;
                    continue;
                }
                if (line.Length > 0)
                    lines.Add(line);
                while (surface.Measure(word, size, false) > width)
                {
                    int at = split ? BreakAt(word, width, size, surface) : -1;
                    if (at < 0)
                        return null;
                    bool own = word[at - 1] == '-' || word[at - 1] == '/';
                    lines.Add(word.Substring(0, at) + (own ? string.Empty : "-"));
                    word = word.Substring(at);
                }
                line = word;
            }
            if (line.Length > 0)
                lines.Add(line);
            return lines;
        }

        // Where a long word is broken: after a "-" or "/" of its own, else between two consonants, else before a consonant.
        private static int BreakAt(string word, double width, double size, IKeyboardSurface surface)
        {
            int most = word.Length - 2;
            while (most > 2 && surface.Measure(word.Substring(0, most) + "-", size, false) > width)
                most--;
            if (most < 2)
                return -1;
            for (int i = most; i >= 2; i--)
                if (word[i - 1] == '-' || word[i - 1] == '/')
                    return i;
            int least = Math.Max(3, most - 5);
            for (int i = most; i >= least; i--)
                if (!IsVowel(word[i - 1]) && !IsVowel(word[i]) && !Together(word, i))
                    return i;
            for (int i = most; i >= least; i--)
                if (IsVowel(word[i - 1]) && !IsVowel(word[i]) && i + 1 < word.Length && IsVowel(word[i + 1]))
                    return i;
            return most;
        }

        private static bool Together(string word, int i)
        {
            string pair = word.Substring(i - 1, 2).ToLowerInvariant();
            return "ch ck sh th ph ng st sp tr br cr dr fr gr pr bl cl fl gl pl qu".IndexOf(pair, StringComparison.Ordinal) >= 0 || !char.IsLetter(word[i]) || !char.IsLetter(word[i - 1]);
        }

        private static bool IsVowel(char c)
        {
            return "aeiouy\u00E4\u00F6\u00FC\u00E9\u00E8".IndexOf(char.ToLowerInvariant(c)) >= 0;
        }
    }
}
