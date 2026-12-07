#if NET
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Linq;

namespace JoyPro.DeviceReference
{
    // (2.7.7) The maker's photo of a device whose controls JoyPro has no spots for on that photo (a Warthog stick photo):
    // the function tables must not vanish. Guessed marks on a photo are worse than none (owner rule), so the tables stand
    // beside the photo, numbered, and a small JoyPro drawing of the device (the inset) carries the same numbers at the
    // controls' real spots - like the Setup wizard's review. Made from the sheet JoyPro arranges on its drawing.
    public static class CalloutBeside
    {
        public const string DefaultInsetTitle = "Where each number is (JoyPro's drawing)";

        // drawing: the sheet on JoyPro's drawing (tables with their spots, Known); photoWidth / photoHeight: the photo's
        // pixel size (its aspect is kept). The result has no leader lines; the tables are numbered in reading order of
        // their spots (top to bottom, left to right), the ones without a spot after them.
        public static CalloutSheet Arrange(CalloutSheet drawing, double photoWidth, double photoHeight, string insetTitle = null)
        {
            CalloutSheet sheet = drawing.Clone();
            sheet.Lines.Clear();
            sheet.Badges.Clear();
            sheet.OtherY = -1;
            double rh = sheet.RowHeight;
            double margin = Math.Round(rh * 0.8), gap = Math.Round(rh * 0.8);
            double aspect = photoWidth > 0 && photoHeight > 0 ? photoWidth / photoHeight : 1;

            double pw = rh * 26, ph = pw / aspect;
            if (ph > rh * 30)
            {
                ph = rh * 30;
                pw = ph * aspect;
            }
            sheet.PictureX = margin;
            sheet.PictureY = margin;
            sheet.PictureWidth = pw;
            sheet.PictureHeight = ph;

            double drawingAspect = drawing.PictureWidth > 0 && drawing.PictureHeight > 0 ? drawing.PictureWidth / drawing.PictureHeight : 1;
            double iw = Math.Min(pw * 0.7, rh * 17), ih = iw / drawingAspect;
            if (ih > rh * 15)
            {
                ih = rh * 15;
                iw = ih * drawingAspect;
            }
            sheet.InsetTitle = string.IsNullOrEmpty(insetTitle) ? DefaultInsetTitle : insetTitle;
            sheet.InsetX = margin + Math.Max(0, (pw - iw) / 2);
            sheet.InsetY = margin + ph + gap + sheet.TitleHeight;
            sheet.InsetWidth = iw;
            sheet.InsetHeight = ih;
            double leftBottom = sheet.InsetY + ih;

            List<CalloutTable> known = sheet.Tables.Where(t => t.Known).OrderBy(t => Math.Floor(t.SpotY * 8)).ThenBy(t => t.SpotX).ThenBy(t => t.SpotY).ToList();
            List<CalloutTable> ordered = known.Concat(sheet.Tables.Where(t => !t.Known)).ToList();
            int number = 0;
            foreach (CalloutTable table in ordered)
            {
                table.Number = ++number;
                if (table.Known)
                    sheet.Badges.Add(new CalloutBadge { Number = number, Table = table.Id, X = sheet.InsetX + table.SpotX * iw, Y = sheet.InsetY + table.SpotY * ih });
                // No spot on this picture: no line, no ring (the inset shows where it is).
                table.Known = false;
                table.NoLine = true;
                table.Side = "right";
            }
            sheet.Tables = ordered;

            // The tables in columns to the right of the photo, about as high as the photo and the inset together (more
            // when there are many: at most four columns).
            double total = ordered.Sum(t => sheet.HeightOf(t) + gap * 0.5);
            double limit = Math.Max(leftBottom, margin + total / 4);
            double x = margin + pw + gap * 1.5, y = margin, columnWidth = 0, bottom = margin;
            foreach (CalloutTable table in ordered)
            {
                double w = sheet.WidthOf(table), h = sheet.HeightOf(table);
                if (y > margin && y + h > limit)
                {
                    x += columnWidth + gap;
                    y = margin;
                    columnWidth = 0;
                }
                table.X = x;
                table.Y = y;
                y += h + gap * 0.5;
                columnWidth = Math.Max(columnWidth, w);
                bottom = Math.Max(bottom, y);
            }
            sheet.Width = Math.Ceiling((ordered.Count > 0 ? x + columnWidth : margin + pw) + margin);
            sheet.Height = Math.Ceiling(Math.Max(leftBottom, bottom) + margin);
            return sheet;
        }
    }
}
