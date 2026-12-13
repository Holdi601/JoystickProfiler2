using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Text;
using JoyPro.DeviceReference;

namespace JoyPro.Engine
{
    public sealed class CalloutRenderOptions
    {
        public bool Dark = true;
        // The width of the written picture in pixels (A4 landscape at 300 dpi = 3508); 0 = the sheet's own size.
        public int PrintWidth = 3508;
        // GAME / PLANE header band (JoyPro 1's look); empty game = no header.
        public string Game = string.Empty;
        public string Plane = string.Empty;
        public string Device = string.Empty;
        // The leader lines' colour (#RRGGBB; empty = the palette's): the drawing style's accent on JoyPro's drawings.
        public string LineColor = string.Empty;
        // The sheet style (colours, font, size, weight, modifier colours; null = the base palette of Dark): the
        // global style of the run (--sheet-style and the single options) or the device's own (its sheet's "style").
        public SheetStyle Style;
        // (2.7.7) The small drawing of a sheet with tables beside a photo (CalloutSheet.InsetX..., CalloutBeside).
        public Image Inset;
    }

    // Draws a callout sheet (docs/device-reference.md, "Tables and lines") like JoyPro 1's cheat sheets: the device
    // picture, a table per control group with the bound command and the modifier bind, thin orthogonal leader lines,
    // and a GAME / PLANE band. The same sheet the Layout page shows (CalloutSheet, shared code), so the GUI's cheat
    // sheets and "engine layout render" / "engine layout callouts" give the same picture.
    internal static class EngineCalloutRenderer
    {
        private sealed class Palette
        {
            public Color Page, Table, Title, TitleText, Mod, Border, Grid, Text, Faint, Line, LineGlow, Header, HeaderText, HeaderBox, HeaderBoxText, PictureBack, OtherText;
        }

        // The colours of a sheet: the base palette (dark: JoyPro 1's grey page; light: the white page) with the sheet
        // style over it (SheetStyle.Resolve, the same palette the Layout page's canvas draws with).
        private static Palette PaletteOf(bool dark, SheetStyle style = null)
        {
            SheetPalette p = style == null ? SheetPalette.Base(dark) : style.Resolve(dark);
            return new Palette
            {
                Page = C(p.Page), Table = C(p.Table), Title = C(p.Title), TitleText = C(p.TitleText), Mod = C(p.Mod), Border = C(p.Border),
                Grid = C(p.Grid), Text = C(p.Text), Faint = C(p.Faint), Line = C(p.Line), LineGlow = C(p.LineGlow), Header = C(p.Band),
                HeaderText = C(p.BandText), HeaderBox = C(p.BandBox), HeaderBoxText = C(p.BandBoxText), PictureBack = C(p.PictureBack), OtherText = C(p.OtherText)
            };
        }

        // The background under the device picture of a sheet (the wizard's numbered picture keeps it).
        internal static Color PictureBackOf(bool dark)
        {
            return PaletteOf(dark).PictureBack;
        }

        internal static Color C(uint argb)
        {
            return Color.FromArgb(unchecked((int)argb));
        }

        // The font of the tables: JoyPro 1's narrow look where Windows has it.
        private static FontFamily TextFamily(SheetStyle style = null)
        {
            List<string> names = new List<string> { "Bahnschrift SemiCondensed", "Bahnschrift", "Segoe UI" };
            if (style != null && style.FontFamily.Trim().Length > 0)
                names.Insert(0, style.FontFamily.Trim());
            foreach (string name in names)
            {
                try
                {
                    return new FontFamily(name);
                }
                catch (ArgumentException)
                {
                }
            }
            return FontFamily.GenericSansSerif;
        }

        // The background of a sheet (a page with several views uses it between the views).
        public static Color PageColor(bool dark, SheetStyle style = null)
        {
            return PaletteOf(dark, style).Page;
        }

        public static double HeaderHeight(CalloutSheet sheet)
        {
            return Math.Round(sheet.RowHeight * 1.6);
        }

        // text(input, modifier) = what a row shows; "" = nothing (an unbound input).
        public static Bitmap Render(CalloutSheet sheet, Image picture, Func<string, bool, string> text, CalloutRenderOptions options)
        {
            Func<string, int, string> byColumn = text == null ? (Func<string, int, string>)null : (input, column) => text(input, column > 0);
            return Render(sheet, picture, byColumn, options);
        }

        // text(input, column) = what a row shows in a column (0 = no modifier, 1.. = the sheet's modifier columns,
        // CalloutSheet.ComboOfColumn); "" = nothing (an unbound input).
        public static Bitmap Render(CalloutSheet sheet, Image picture, Func<string, int, string> text, CalloutRenderOptions options)
        {
            options = options ?? new CalloutRenderOptions();
            Palette pal = PaletteOf(options.Dark, options.Style);
            // The drawing's accent on JoyPro's drawings, unless the sheet style names the leader colour.
            if (DrawingStyle.NormalizeColor(options.LineColor).Length > 0 && (options.Style == null || SheetStyle.NormalizeColor(options.Style.LineColor).Length == 0))
                pal.Line = Hex(DrawingStyle.NormalizeColor(options.LineColor));
            bool header = options.Game.Length > 0 || options.Plane.Length > 0;
            double headerH = header ? HeaderHeight(sheet) : 0;
            double sheetW = Math.Max(1, sheet.Width), sheetH = Math.Max(1, sheet.Height + headerH);
            float scale = options.PrintWidth > 0 ? (float)Math.Max(0.25, Math.Min(4.0, options.PrintWidth / sheetW)) : 1f;
            // Exactly the print width when the sheet is scaled to it (float rounding gave 3509 for 3508).
            bool exact = options.PrintWidth > 0 && Math.Abs(scale - options.PrintWidth / sheetW) < 1e-4;
            int w = exact ? options.PrintWidth : Math.Max(1, (int)Math.Ceiling(sheetW * scale - 1e-3)), h = Math.Max(1, (int)Math.Ceiling(sheetH * scale - 1e-3));
            Bitmap output = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            output.SetResolution(300, 300);
            using (Graphics g = Graphics.FromImage(output))
            using (FontFamily family = TextFamily(options.Style))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(pal.Page);
                g.ScaleTransform(scale, scale);

                RectangleF pic = new RectangleF((float)sheet.PictureX, (float)sheet.PictureY, (float)sheet.PictureWidth, (float)sheet.PictureHeight);
                // (2.7.7) A photo on a plain white backdrop on a dark page: the backdrop keyed out (PhotoBackdrop).
                Image keyed = options.Dark && picture != null ? KeyedForDark(picture) : null;
                if (keyed != null)
                {
                    g.DrawImage(keyed, pic);
                    keyed.Dispose();
                }
                else if (picture != null)
                    g.DrawImage(picture, pic);
                else
                    using (SolidBrush back = new SolidBrush(pal.PictureBack))
                        g.FillRectangle(back, pic);

                float rh = (float)sheet.RowHeight;
                // The style's text size scales the text in its cells (never higher than a row); its weight the rows.
                float textScale = options.Style == null ? 1f : (float)options.Style.TextScale;
                FontStyle rowStyle = options.Style != null && options.Style.IsBold ? FontStyle.Bold : FontStyle.Regular;
                using (Font rowFont = new Font(family, Math.Min(rh * 0.8f, rh * 0.5f * textScale), rowStyle, GraphicsUnit.Pixel))
                using (Font titleFont = new Font(family, Math.Min((float)sheet.TitleHeight * 0.8f, rh * 0.42f * textScale), FontStyle.Bold, GraphicsUnit.Pixel))
                using (Font smallFont = new Font(family, Math.Min(rh * 0.6f, rh * 0.36f * textScale), FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    DrawLines(g, sheet, pal);
                    DrawMembers(g, sheet, pal);
                    DrawSpotTags(g, sheet, pal, smallFont);
                    if (sheet.HasInset)
                        DrawInset(g, sheet, options.Inset, pal, titleFont, smallFont);
                    foreach (CalloutTable table in sheet.Tables)
                        DrawTable(g, sheet, table, pal, rowFont, titleFont, smallFont, text, options.Style);
                    if (sheet.OtherY >= 0)
                    {
                        using (SolidBrush brush = new SolidBrush(pal.OtherText))
                            g.DrawString("Other controls (no spot on this picture yet)", titleFont, brush, (float)(sheet.RowHeight * 0.8), (float)sheet.OtherY);
                    }
                    if (header)
                        DrawHeader(g, sheet, pal, family, (float)sheet.Height, (float)headerH, options);
                }
            }
            return output;
        }

        // The inset of a sheet beside a photo: JoyPro's drawing with a numbered mark at each control the tables list.
        private static void DrawInset(Graphics g, CalloutSheet sheet, Image inset, Palette pal, Font titleFont, Font smallFont)
        {
            RectangleF box = new RectangleF((float)sheet.InsetX, (float)sheet.InsetY, (float)sheet.InsetWidth, (float)sheet.InsetHeight);
            using (SolidBrush back = new SolidBrush(pal.PictureBack))
                g.FillRectangle(back, box);
            if (inset != null)
                g.DrawImage(inset, box);
            using (Pen border = new Pen(pal.Border, Math.Max(1f, (float)sheet.RowHeight * 0.04f)))
                g.DrawRectangle(border, box.X, box.Y, box.Width, box.Height);
            if (sheet.InsetTitle.Length > 0)
            {
                using (SolidBrush brush = new SolidBrush(pal.OtherText))
                    g.DrawString(sheet.InsetTitle, titleFont, brush, new RectangleF(box.X, box.Y - (float)sheet.TitleHeight, Math.Max(box.Width, (float)sheet.PictureWidth), (float)sheet.TitleHeight));
            }
            float r = (float)sheet.RowHeight * 0.36f;
            using (StringFormat center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            // (the header band's colours: readable on the light and the dark drawing)
            using (SolidBrush fill = new SolidBrush(pal.Header))
            using (SolidBrush textBrush = new SolidBrush(pal.HeaderText))
            using (Pen ring = new Pen(pal.Page, Math.Max(1f, r * 0.18f)))
            {
                foreach (CalloutBadge badge in sheet.Badges)
                {
                    RectangleF dot = new RectangleF((float)badge.X - r, (float)badge.Y - r, 2 * r, 2 * r);
                    g.FillEllipse(fill, dot);
                    g.DrawEllipse(ring, dot);
                    g.DrawString(badge.Number.ToString(System.Globalization.CultureInfo.InvariantCulture), smallFont, textBrush, dot, center);
                    // (2.7.10) a hat's letters beside its number: which hat is which on the drawing too
                    CalloutTable table = sheet.Tables.FirstOrDefault(t => t.Id == badge.Table);
                    string tag = CalloutLayouter.SpotTag(table);
                    if (tag.Length > 0)
                        DrawTag(g, tag, smallFont, pal, dot.Right + r * 0.25f, dot.Top + r * 0.1f, r);
                }
            }
        }

        // (2.7.10) The letters of each hat ("TMS", "H3") printed right at its spot on the picture, so the user sees which
        // hat a table means without following its line: on the side of the spot its line does not leave from.
        private static void DrawSpotTags(Graphics g, CalloutSheet sheet, Palette pal, Font font)
        {
            float r = (float)(sheet.RowHeight * 0.13);
            using (Font tagFont = new Font(font.FontFamily, (float)(sheet.RowHeight * 0.46), FontStyle.Bold, GraphicsUnit.Pixel))
            {
                foreach (CalloutTable table in sheet.Tables)
                {
                    string tag = CalloutLayouter.SpotTag(table);
                    if (tag.Length == 0 || !table.Known)
                        continue;
                    CalloutLine line = sheet.LineOf(table.Id);
                    double[] spot = line != null && line.Points.Count > 0 ? line.Points[0] : sheet.SpotOf(table);
                    double[] next = line != null && line.Points.Count > 1 ? line.Points[1] : null;
                    SizeF size = g.MeasureString(tag, tagFont);
                    float w = size.Width + tagFont.Size * 0.3f, h = size.Height + tagFont.Size * 0.05f;
                    double[] at = CalloutLayouter.TagCorner(spot, next, w, h, r * 1.8f);
                    DrawTag(g, tag, tagFont, pal, (float)at[0], (float)at[1], h / 2);
                }
            }
        }

        // A small label (header colours, readable on light and dark pictures) with its top-left corner at x / y.
        private static void DrawTag(Graphics g, string tag, Font font, Palette pal, float x, float y, float radius)
        {
            SizeF size = g.MeasureString(tag, font);
            RectangleF box = new RectangleF(x, y, size.Width + font.Size * 0.3f, size.Height + font.Size * 0.05f);
            using (System.Drawing.Drawing2D.GraphicsPath path = new System.Drawing.Drawing2D.GraphicsPath())
            using (SolidBrush fill = new SolidBrush(pal.Header))
            using (SolidBrush text = new SolidBrush(pal.HeaderText))
            using (Pen ring = new Pen(pal.Page, Math.Max(1f, font.Size * 0.08f)))
            using (StringFormat center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                float c = Math.Min(box.Height / 2, Math.Max(1f, radius));
                path.AddArc(box.X, box.Y, c * 2, c * 2, 180, 90);
                path.AddArc(box.Right - c * 2, box.Y, c * 2, c * 2, 270, 90);
                path.AddArc(box.Right - c * 2, box.Bottom - c * 2, c * 2, c * 2, 0, 90);
                path.AddArc(box.X, box.Bottom - c * 2, c * 2, c * 2, 90, 90);
                path.CloseFigure();
                g.FillPath(fill, path);
                g.DrawPath(ring, path);
                g.DrawString(tag, font, text, box, center);
            }
        }

        private static void DrawLines(Graphics g, CalloutSheet sheet, Palette pal)
        {
            float width = (float)Math.Max(1.5, sheet.RowHeight * 0.07);
            using (Pen glow = new Pen(pal.LineGlow, width * 3f) { LineJoin = LineJoin.Miter })
            using (Pen pen = new Pen(pal.Line, width) { LineJoin = LineJoin.Miter })
            using (SolidBrush dot = new SolidBrush(pal.Line))
            using (Pen dotRing = new Pen(pal.Border, width * 0.8f))
            {
                foreach (CalloutLine line in sheet.Lines)
                {
                    if (line.Points.Count < 2)
                        continue;
                    PointF[] points = line.Points.Select(p => new PointF((float)p[0], (float)p[1])).ToArray();
                    if (pal.LineGlow.A > 0)
                        g.DrawLines(glow, points);
                    g.DrawLines(pen, points);
                    float r = (float)(sheet.RowHeight * 0.13);
                    g.FillEllipse(dot, points[0].X - r, points[0].Y - r, r * 2, r * 2);
                    g.DrawEllipse(dotRing, points[0].X - r, points[0].Y - r, r * 2, r * 2);
                }
            }
        }

        // (2.7.7) A copy of a photo with its plain light backdrop keyed out; null when it has none.
        public static Bitmap KeyedForDark(Image picture)
        {
            if (picture == null || picture.Width < 3 || picture.Height < 3)
                return null;
            Bitmap copy = new Bitmap(picture.Width, picture.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(copy))
                g.DrawImage(picture, 0, 0, picture.Width, picture.Height);
            Rectangle all = new Rectangle(0, 0, copy.Width, copy.Height);
            BitmapData data = copy.LockBits(all, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            bool keyed;
            try
            {
                byte[] px = new byte[data.Stride * copy.Height];
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0, px, 0, px.Length);
                keyed = PhotoBackdrop.KeyOut(px, copy.Width, copy.Height, data.Stride);
                if (keyed)
                    System.Runtime.InteropServices.Marshal.Copy(px, 0, data.Scan0, px.Length);
            }
            finally
            {
                copy.UnlockBits(data);
            }
            if (keyed)
                return copy;
            copy.Dispose();
            return null;
        }

        // (2.7.7) The keys of a table that stand apart (a grouped list: a column of option buttons and a row under the
        // display): a small dot on each, joined to the end of the table's line, so the line does not point at one key.
        private static void DrawMembers(Graphics g, CalloutSheet sheet, Palette pal)
        {
            float width = (float)Math.Max(1.0, sheet.RowHeight * 0.045);
            float r = (float)(sheet.RowHeight * 0.1);
            using (Pen pen = new Pen(pal.Line, width))
            using (SolidBrush dot = new SolidBrush(pal.Line))
            using (Pen ring = new Pen(pal.Border, width * 0.8f))
            {
                foreach (CalloutTable t in sheet.Tables.Where(t => t.Members.Count > 1 && t.Known))
                {
                    CalloutLine line = sheet.LineOf(t.Id);
                    if (line == null || line.Points.Count == 0)
                        continue;
                    PointF hub = new PointF((float)line.Points[0][0], (float)line.Points[0][1]);
                    foreach (double[] m in t.Members)
                    {
                        PointF p = new PointF((float)(sheet.PictureX + m[0] * sheet.PictureWidth), (float)(sheet.PictureY + m[1] * sheet.PictureHeight));
                        if (Math.Abs(p.X - hub.X) + Math.Abs(p.Y - hub.Y) > r)
                            g.DrawLine(pen, hub, p);
                        g.FillEllipse(dot, p.X - r, p.Y - r, r * 2, r * 2);
                        g.DrawEllipse(ring, p.X - r, p.Y - r, r * 2, r * 2);
                    }
                }
            }
        }

        // (2.7.7) Texts that did not fit their cell even small and on two lines (the checks of every shipped photo
        // read it; the renderer never cuts an action name with an ellipsis).
        [ThreadStatic]
        public static List<string> Overflow;

        // Text in a cell, left, vertically centred: smaller when it is too long, then on two lines; never cut.
        private static void DrawFit(Graphics g, string value, Font font, Brush brush, RectangleF cell)
        {
            if (string.IsNullOrEmpty(value) || cell.Width <= 2)
                return;
            using (StringFormat one = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            using (StringFormat two = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
            {
                if (g.MeasureString(value, font, PointF.Empty, one).Width <= cell.Width)
                {
                    g.DrawString(value, font, brush, cell, one);
                    return;
                }
                foreach (float f in new[] { 0.9f, 0.8f })
                {
                    using (Font smaller = new Font(font.FontFamily, font.Size * f, font.Style, font.Unit))
                    {
                        if (g.MeasureString(value, smaller, PointF.Empty, one).Width <= cell.Width)
                        {
                            g.DrawString(value, smaller, brush, cell, one);
                            return;
                        }
                    }
                }
                // Two lines: as large as fits the cell's height (at least 55 % of the row text).
                for (float f = 0.72f; f >= 0.5f; f -= 0.04f)
                {
                    using (Font smaller = new Font(font.FontFamily, font.Size * f, font.Style, font.Unit))
                    {
                        SizeF size = g.MeasureString(value, smaller, new SizeF(cell.Width, 10000), two);
                        bool last = f - 0.04f < 0.5f;
                        if (size.Height <= cell.Height * 1.02f && size.Width <= cell.Width + 0.5f || last)
                        {
                            if (last && (size.Height > cell.Height * 1.02f || size.Width > cell.Width + 0.5f) && Overflow != null)
                                Overflow.Add(value);
                            g.DrawString(value, smaller, brush, new RectangleF(cell.X, cell.Y - 1, cell.Width, cell.Height + 2), two);
                            return;
                        }
                    }
                }
            }
        }

        private static void DrawTable(Graphics g, CalloutSheet sheet, CalloutTable table, Palette pal, Font rowFont, Font titleFont, Font smallFont, Func<string, int, string> text, SheetStyle style)
        {
            double[] r = sheet.RectOf(table);
            RectangleF rect = new RectangleF((float)r[0], (float)r[1], (float)r[2], (float)r[3]);
            float th = (float)sheet.TitleHeight, rh = (float)sheet.RowHeight;
            List<CalloutRow> rows = table.VisibleRows();
            using (SolidBrush fill = new SolidBrush(pal.Table))
            using (SolidBrush titleFill = new SolidBrush(pal.Title))
            using (SolidBrush modFill = new SolidBrush(pal.Mod))
            using (SolidBrush textBrush = new SolidBrush(pal.Text))
            using (SolidBrush titleBrush = new SolidBrush(pal.TitleText))
            using (SolidBrush faintBrush = new SolidBrush(pal.Faint))
            using (Pen gridPen = new Pen(pal.Grid, Math.Max(1f, rh * 0.03f)))
            using (Pen borderPen = new Pen(pal.Border, Math.Max(1.5f, rh * 0.07f)))
            using (StringFormat left = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.FillRectangle(fill, rect);
                g.FillRectangle(titleFill, rect.X, rect.Y, rect.Width, th);
                // Several modifier combinations: each column is headed with its combination, the title keeps the main
                // column.
                int columns = sheet.ModColumnCount(table);
                bool headed = columns > 0 && sheet.Combos.Count > 0;
                float titleWidth = headed ? (float)(rect.Width - sheet.ModColumnWidth(table)) : rect.Width;
                // (the control's name in full: smaller when long, never cut)
                DrawFit(g, table.ShownTitle, titleFont, titleBrush, new RectangleF(rect.X + rh * 0.25f, rect.Y, titleWidth - rh * 0.5f, th));
                if (headed)
                {
                    for (int c = 1; c <= columns; c++)
                    {
                        double[] head = sheet.CellOf(table, 0, c);
                        RectangleF headCell = new RectangleF((float)head[0], rect.Y, (float)head[2], th);
                        g.FillRectangle(modFill, headCell);
                        // The modifier's colour (the sheet style's modifier colours) as a bar over its column.
                        uint modArgb;
                        if (style != null && SheetStyle.TryParse(style.ModifierColor(sheet.ComboOfColumn(c)), out modArgb) && (modArgb >> 24) > 0)
                        {
                            using (SolidBrush bar = new SolidBrush(C(modArgb)))
                                g.FillRectangle(bar, headCell.X, headCell.Y, headCell.Width, Math.Max(2f, th * 0.14f));
                        }
                        g.DrawLine(gridPen, headCell.X, headCell.Y, headCell.X, headCell.Bottom);
                        g.DrawString(CalloutCombos.Label(sheet.ComboOfColumn(c)), smallFont, faintBrush, new RectangleF(headCell.X + rh * 0.12f, headCell.Y, headCell.Width - rh * 0.2f, th), left);
                    }
                }
                g.DrawLine(gridPen, rect.X, rect.Y + th, rect.Right, rect.Y + th);
                for (int i = 0; i < rows.Count; i++)
                {
                    CalloutRow row = rows[i];
                    double[] main = sheet.CellOf(table, i, false);
                    RectangleF cell = new RectangleF((float)main[0], (float)main[1], (float)main[2], (float)main[3]);
                    if (table.IsGrid)
                    {
                        string value = row.Input.Length > 0 && text != null ? (text(row.Input, 0) ?? string.Empty) : string.Empty;
                        string label = row.Label + ":";
                        // A grouped list (one key per line): the labels in a column of their own, the names aligned.
                        float labelWidth = table.Columns == 1 ? rows.Max(x => g.MeasureString(x.Label + ":", smallFont).Width) : g.MeasureString(label, smallFont).Width;
                        labelWidth = Math.Min(labelWidth, cell.Width * 0.55f);
                        DrawFit(g, label, smallFont, faintBrush, new RectangleF(cell.X + rh * 0.15f, cell.Y, labelWidth + 2, cell.Height));
                        // (2.7.7) a control whose input number is not known says so
                        if (row.NoNumber)
                            DrawFit(g, CalloutRow.NoNumberText, smallFont, faintBrush, new RectangleF(cell.X + rh * 0.2f + labelWidth, cell.Y, cell.Width - labelWidth - rh * 0.3f, cell.Height));
                        else
                            DrawFit(g, value, rowFont, textBrush, new RectangleF(cell.X + rh * 0.2f + labelWidth, cell.Y, cell.Width - labelWidth - rh * 0.3f, cell.Height));
                        // A key's cell (its lines together: a switch's up and down), lines of one key parted faintly.
                        if (sheet.FirstLineOfCell(table, rows, i))
                        {
                            double[] box = sheet.KeyCellOf(table, i);
                            g.DrawRectangle(gridPen, (float)box[0], (float)box[1], (float)box[2], (float)box[3]);
                        }
                        else
                        {
                            using (Pen faintPen = new Pen(Color.FromArgb(90, pal.Grid), Math.Max(0.8f, rh * 0.02f)))
                                g.DrawLine(faintPen, cell.X + rh * 0.3f, cell.Y, cell.Right - rh * 0.3f, cell.Y);
                        }
                        continue;
                    }
                    if (i > 0)
                        g.DrawLine(gridPen, rect.X, cell.Y, rect.Right, cell.Y);
                    RectangleF icon = new RectangleF(cell.X, cell.Y, rh, rh);
                    DrawIcon(g, row.Icon, row.Label, icon, pal, smallFont);
                    string mainText = row.Input.Length > 0 && text != null ? (text(row.Input, 0) ?? string.Empty) : string.Empty;
                    // (2.7.7) a number from binds, its control not confirmed: "not confirmed" at the cell's end
                    float tag = 0;
                    if (row.Unsure)
                    {
                        tag = g.MeasureString(CalloutRow.UnsureText, smallFont).Width + rh * 0.15f;
                        using (StringFormat right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                            g.DrawString(CalloutRow.UnsureText, smallFont, faintBrush, new RectangleF(cell.Right - tag - rh * 0.1f, cell.Y, tag, cell.Height), right);
                    }
                    DrawFit(g, mainText, rowFont, textBrush, new RectangleF(cell.X + rh * 1.08f, cell.Y, cell.Width - rh * 1.2f - tag, cell.Height));
                    if (row.Icon == "zone")
                        g.DrawString(row.Label, rowFont, faintBrush, new RectangleF(cell.X + rh * 1.08f, cell.Y, cell.Width - rh * 1.2f, cell.Height), left);
                    else if (row.NoNumber)
                        DrawFit(g, row.Label + ": " + CalloutRow.NoNumberText, smallFont, faintBrush, new RectangleF(cell.X + rh * 1.08f, cell.Y, cell.Width - rh * 1.2f, cell.Height));
                    for (int c = 1; c <= columns; c++)
                    {
                        double[] mod = sheet.CellOf(table, i, c);
                        RectangleF modCell = new RectangleF((float)mod[0], (float)mod[1], (float)mod[2], (float)mod[3]);
                        g.FillRectangle(modFill, modCell);
                        g.DrawLine(gridPen, modCell.X, modCell.Y, modCell.X, modCell.Bottom);
                        string modText = row.Input.Length > 0 && text != null ? (text(row.Input, c) ?? string.Empty) : string.Empty;
                        DrawFit(g, modText, rowFont, textBrush, new RectangleF(modCell.X + rh * 0.15f, modCell.Y, modCell.Width - rh * 0.25f, modCell.Height));
                    }
                }
                if (!table.IsGrid)
                    g.DrawLine(gridPen, rect.X + rh, rect.Y + th, rect.X + rh, rect.Bottom);
                g.DrawRectangle(borderPen, rect.X, rect.Y, rect.Width, rect.Height);
            }
        }

        // The row icons of JoyPro 1: a button cap, an arrow in a ring for a direction, a four-way ring for an axis.
        private static void DrawIcon(Graphics g, string icon, string label, RectangleF cell, Palette pal, Font smallFont)
        {
            float cx = cell.X + cell.Width / 2, cy = cell.Y + cell.Height / 2, r = cell.Height * 0.34f;
            using (Pen ring = new Pen(pal.Text, Math.Max(1.2f, cell.Height * 0.07f)))
            using (SolidBrush ink = new SolidBrush(pal.Text))
            {
                switch (icon)
                {
                    case "button":
                        g.FillEllipse(ink, cx - r, cy - r * 0.55f, r * 2, r * 1.1f);
                        break;
                    case "zone":
                        g.FillRectangle(ink, cx - r, cy - r * 0.18f, r * 2, r * 0.36f);
                        break;
                    case "mid":
                        g.DrawEllipse(ring, cx - r, cy - r, r * 2, r * 2);
                        g.FillEllipse(ink, cx - r * 0.35f, cy - r * 0.35f, r * 0.7f, r * 0.7f);
                        break;
                    case "pos":
                        g.DrawEllipse(ring, cx - r, cy - r, r * 2, r * 2);
                        using (StringFormat center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                            g.DrawString(label, smallFont, ink, new RectangleF(cx - r, cy - r, r * 2, r * 2), center);
                        break;
                    case "axis":
                        g.DrawEllipse(ring, cx - r, cy - r, r * 2, r * 2);
                        foreach (float angle in new[] { 0f, 90f, 180f, 270f })
                            g.FillPolygon(ink, Arrow(cx, cy, r * 0.75f, angle, r * 0.42f));
                        break;
                    default:
                        float a = AngleOf(icon);
                        if (float.IsNaN(a))
                            goto case "button";
                        g.DrawEllipse(ring, cx - r, cy - r, r * 2, r * 2);
                        g.FillPolygon(ink, Arrow(cx, cy, r * 0.72f, a, r * 0.7f));
                        using (Pen stem = new Pen(pal.Text, Math.Max(1.2f, cell.Height * 0.08f)))
                        {
                            double rad = a * Math.PI / 180;
                            g.DrawLine(stem, cx - (float)Math.Cos(rad) * r * 0.55f, cy - (float)Math.Sin(rad) * r * 0.55f, cx + (float)Math.Cos(rad) * r * 0.1f, cy + (float)Math.Sin(rad) * r * 0.1f);
                        }
                        break;
                }
            }
        }

        // Screen angle in degrees (0 = right, 90 = down) of a direction icon; NaN for other icons.
        internal static float AngleOf(string icon)
        {
            switch (icon)
            {
                case "right": return 0;
                case "downright": return 45;
                case "down": return 90;
                case "downleft": return 135;
                case "left": return 180;
                case "upleft": return 225;
                case "up": return 270;
                case "upright": return 315;
            }
            return float.NaN;
        }

        // A triangle whose tip is `reach` from the centre in the direction `angle`.
        private static PointF[] Arrow(float cx, float cy, float reach, float angle, float size)
        {
            double a = angle * Math.PI / 180;
            float tx = cx + (float)Math.Cos(a) * reach, ty = cy + (float)Math.Sin(a) * reach;
            float bx = cx + (float)Math.Cos(a) * (reach - size), by = cy + (float)Math.Sin(a) * (reach - size);
            float nx = -(float)Math.Sin(a) * size * 0.6f, ny = (float)Math.Cos(a) * size * 0.6f;
            return new[] { new PointF(tx, ty), new PointF(bx + nx, by + ny), new PointF(bx - nx, by - ny) };
        }

        private static void DrawHeader(Graphics g, CalloutSheet sheet, Palette pal, FontFamily family, float top, float height, CalloutRenderOptions options)
        {
            float w = (float)sheet.Width, pad = height * 0.18f;
            using (SolidBrush band = new SolidBrush(pal.Header))
            using (SolidBrush box = new SolidBrush(pal.HeaderBox))
            using (SolidBrush label = new SolidBrush(pal.HeaderText))
            using (SolidBrush value = new SolidBrush(pal.HeaderBoxText))
            using (Font big = new Font(family, height * 0.56f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font boxFont = new Font(family, height * 0.42f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (StringFormat center = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.FillRectangle(band, 0, top, w, height);
                List<KeyValuePair<string, string>> fields = new List<KeyValuePair<string, string>>
                {
                    new KeyValuePair<string, string>("GAME:", options.Game),
                    new KeyValuePair<string, string>("PLANE:", options.Plane)
                };
                if (options.Device.Length > 0)
                    fields.Add(new KeyValuePair<string, string>("DEVICE:", options.Device));
                float slot = w / fields.Count, x = pad;
                // (2.7.7) A narrow page (a small photo with few tables): the labels get smaller so the value boxes keep
                // room, the values shrink or wrap (DrawFit), never an ellipsis.
                float widest = 0;
                foreach (KeyValuePair<string, string> field in fields)
                    widest = Math.Max(widest, g.MeasureString(field.Key, big).Width);
                float labelScale = widest > slot * 0.4f ? Math.Max(0.45f, slot * 0.4f / widest) : 1f;
                // (a header that cannot hold all three on one line - a narrow sheet with a tall band - gets smaller
                // labels and values together first, down to 60 %)
                float textSum = fields.Sum(f => g.MeasureString(f.Key, big).Width * labelScale + g.MeasureString(f.Value ?? string.Empty, boxFont).Width);
                float room = w - pad * 2 - fields.Count * pad * 3.5f;
                float fit = textSum > room && room > 0 ? Math.Max(0.6f, room / textSum) : 1f;
                using (Font labelFont = new Font(family, height * 0.56f * labelScale * fit, FontStyle.Regular, GraphicsUnit.Pixel))
                using (Font valueFont = new Font(family, height * 0.42f * fit, FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    // (a value that does not fit its equal share - the device name on a small photo's page - gets the room
                    // the short values leave: the shares follow what each field needs)
                    float[] labelW = fields.Select(f => g.MeasureString(f.Key, labelFont).Width).ToArray();
                    float[] valueW = fields.Select(f => g.MeasureString(f.Value ?? string.Empty, valueFont).Width).ToArray();
                    float[] need = fields.Select((f, i) => labelW[i] + valueW[i] + pad * 3.5f).ToArray();
                    // (when all does not fit, the short values - the game, the plane - keep one line at the smallest
                    // one-line size (80 %), the longest value takes the rest and wraps: a proportional cut squeezed
                    // "DCS World" to three lines that overflowed on narrow sheets)
                    float equal = slot;
                    float[] share;
                    if (!need.Any(n => n > equal))
                        share = need.Select(n => equal).ToArray();
                    else if (need.Sum() <= w)
                        share = need.Select(n => n + (w - need.Sum()) / need.Length).ToArray();
                    else
                    {
                        int longest = Array.IndexOf(valueW, valueW.Max());
                        float[] small = fields.Select((f, i) => labelW[i] + valueW[i] * 0.8f + pad * 3.6f).ToArray();
                        float rest = w - small.Where((s, i) => i != longest).Sum();
                        share = rest >= labelW[longest] + valueW[longest] * 0.3f + pad * 3.5f
                            ? small.Select((s, i) => i == longest ? rest : s).ToArray()
                            : need.Select(n => w * n / need.Sum()).ToArray();
                    }
                    int index = 0;
                    foreach (KeyValuePair<string, string> field in fields)
                    {
                        slot = share[index++];
                        SizeF size = g.MeasureString(field.Key, labelFont);
                        g.DrawString(field.Key, labelFont, label, new RectangleF(x, top, size.Width + 4, height), center);
                        RectangleF valueBox = new RectangleF(x + size.Width + pad * 0.5f, top + pad, Math.Max(10, slot - size.Width - pad * 2.5f), height - pad * 2);
                        g.FillRectangle(box, valueBox);
                        DrawFit(g, field.Value, valueFont, value, new RectangleF(valueBox.X + pad * 0.5f, valueBox.Y, valueBox.Width - pad, valueBox.Height));
                        x += slot;
                    }
                }
            }
        }

        // ------------------------------------------------------------------ callout layout files

        // A JoyPro device layout (joypro-device-layout JSON) that carries tables and lines.
        public static bool IsCalloutLayout(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
                return false;
            try
            {
                string head = File.ReadAllText(path, Encoding.UTF8);
                return head.IndexOf(DeviceLayoutSet.FormatName, StringComparison.Ordinal) >= 0 && head.IndexOf("\"callouts\"", StringComparison.Ordinal) >= 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // The drawing style of exports: the --drawing-* options of this run, else the user's choice in the GUI's
        // settings (ExportDrawingStyle, else DrawingStyle), else JoyPro's default.
        internal static DrawingStyle ExportStyle;

        internal static DrawingStyle CurrentStyle()
        {
            return ExportStyle ?? DrawingStyle.FromSettings(DeviceCatalog.DataRoot(), true);
        }

        // The leader colour of a sheet on JoyPro's drawing: the style's accent; empty for photos (the palette's).
        internal static void ApplyStyle(CalloutRenderOptions options, DeviceLayoutSet set)
        {
            if (options != null && set != null && set.PhotoKind == "lineart")
                options.LineColor = CurrentStyle().Resolve(options.Dark).Accent;
        }

        // The picture of a device layout: the user's photo inside the file, its local copy, or JoyPro's drawing of the
        // model. A maker's photo is never downloaded here: the GUI keeps a local copy when it saves the sheet.
        public static Bitmap LoadPicture(DeviceLayoutSet set, CalloutSheet sheet, string pictureOverride, bool dark, List<string> warnings)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(pictureOverride))
                    return LoadBitmap(pictureOverride);
                if (set.PhotoFileBase64.Length > 0)
                {
                    using (MemoryStream stream = new MemoryStream(Convert.FromBase64String(set.PhotoFileBase64)))
                    using (Image image = Image.FromStream(stream))
                        return new Bitmap(image);
                }
                if (set.LocalPhotoFile.Length > 0 && File.Exists(set.LocalPhotoFile))
                    return LoadBitmap(set.LocalPhotoFile);
                if (set.PhotoKind == "lineart")
                {
                    // JoyPro's line drawing of the photo the positions belong to: shipped, nothing to download.
                    // The set names the photo's hash, or the drawing's own key when JoyPro does not know the photo's.
                    List<DeviceLineArt> arts = DeviceLineArtDb.Cached(DeviceLineArtDb.FolderOf(DeviceCatalog.CatalogFolder(MainStructure.PROGPATH)));
                    DeviceLineArt art = DeviceLineArtDb.OfPhoto(arts, set.Model, set.PhotoSha256) ??
                                        arts.FirstOrDefault(a => string.Equals(a.Model, set.Model, StringComparison.OrdinalIgnoreCase) && string.Equals(a.Key, set.PhotoSha256, StringComparison.OrdinalIgnoreCase));
                    if (art != null)
                        return EngineLineArtBitmap.Render(art, (int)Math.Max(1, Math.Round(sheet.PictureWidth)), CurrentStyle().Resolve(dark));
                    if (warnings != null)
                        warnings.Add("layout: JoyPro has no line drawing of '" + set.Model + "' for this picture.");
                    return null;
                }
                if (set.PhotoKind == "drawing" || set.PhotoKind == "schematic")
                {
                    DeviceCatalog catalog = Program.LoadReferenceCatalog();
                    RefDevice model = catalog.Find(set.Model);
                    if (model != null)
                    {
                        // (only the controls a table with a line names: the rest are listed under "Other controls")
                        DeviceSchematic schematic = SchematicBuilder.Build(model, catalog.BaseOf(model)).ShownBy(sheet);
                        return EngineSchematicBitmap.Render(schematic, (int)Math.Max(1, Math.Round(sheet.PictureWidth)), dark);
                    }
                    if (warnings != null)
                        warnings.Add("layout: the model '" + set.Model + "' is not in the device catalog; the sheet has no picture.");
                    return null;
                }
                if (warnings != null)
                    warnings.Add("layout: no local copy of the picture of '" + set.Model + "' (" + (set.PhotoUrl.Length > 0 ? set.PhotoUrl : set.PhotoKind) +
                                 "); open the device on the Layout page once, or pass --picture <file>.");
            }
            catch (Exception ex)
            {
                if (warnings != null)
                    warnings.Add("layout: the picture of '" + set.Model + "' could not be read: " + WriteProblems.Text(ex));
            }
            return null;
        }

        private static Bitmap LoadBitmap(string file)
        {
            using (FileStream stream = File.OpenRead(file))
            using (Image image = Image.FromStream(stream))
                return new Bitmap(image);
        }

        // The sheet of a layout: the saved one, else arranged from the layout's positions on the model's parts.
        public static CalloutSheet SheetOf(DeviceLayoutSet set, bool arrange, List<string> warnings)
        {
            DeviceCatalog catalog = Program.LoadReferenceCatalog();
            RefDevice model = catalog.Find(set.Model);
            if (set.Callouts != null && set.Callouts.Tables.Count > 0 && !arrange)
            {
                // (2.7.10) a sheet saved before the base got a sheet of its own: the base's buttons are on that one
                if (model != null)
                {
                    CalloutLayouter.DropBaseTables(set.Callouts, model, catalog);
                    CalloutLayouter.NameGenericTitles(set.Callouts, SchematicBuilder.ForSheet(model, catalog));
                }
                return set.Callouts;
            }
            if (model == null)
            {
                if (warnings != null)
                    warnings.Add("layout: the model '" + set.Model + "' is not in the device catalog.");
                return set.Callouts;
            }
            DeviceSchematic schematic = SchematicBuilder.ForSheet(model, catalog);
            double pw = set.Callouts != null ? set.Callouts.PictureWidth : schematic.Width;
            double ph = set.Callouts != null ? set.Callouts.PictureHeight : schematic.Height;
            return CalloutLayouter.Arrange(schematic, set.Markers, pw, ph, set.Callouts);
        }

        // Several sheets on one page, one under the other (multi-device pages).
        public static Bitmap Combine(IList<string> files, bool dark, SheetStyle style = null)
        {
            List<Image> images = new List<Image>();
            try
            {
                foreach (string file in files)
                    images.Add(LoadBitmap(file));
                int gap = 24;
                int width = images.Max(i => i.Width);
                int height = images.Sum(i => i.Height) + gap * (images.Count - 1);
                Bitmap page = new Bitmap(width, height, PixelFormat.Format32bppArgb);
                page.SetResolution(300, 300);
                using (Graphics g = Graphics.FromImage(page))
                {
                    g.Clear(PaletteOf(dark, style).Page);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    int y = 0;
                    foreach (Image image in images)
                    {
                        g.DrawImage(image, (width - image.Width) / 2, y, image.Width, image.Height);
                        y += image.Height + gap;
                    }
                }
                return page;
            }
            finally
            {
                foreach (Image image in images)
                    image.Dispose();
            }
        }

        private static Color Hex(string hex)
        {
            return ColorTranslator.FromHtml(hex);
        }
    }
}
