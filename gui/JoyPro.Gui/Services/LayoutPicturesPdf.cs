using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SkiaSharp;

namespace JoyPro.Gui.Services;

// The setup's "One PDF" (SetupWizardViewModel.Onboarding.cs): the layout pictures (PNG files of engine setup render), one
// per page, each page as wide as A4 landscape and as high as its picture needs. (2.7.6) The document has a title, and a
// first page lists what each page shows (device and aircraft, by name) with a link to it, so a reader finds the page of
// the throttle for the F-16 without scrolling through images.
public static class LayoutPicturesPdf
{
    private const float PageWidth = 842f; // A4 landscape, in points
    private const float PageHeight = 595f;

    // One picture and what it shows ("Thrustmaster HOTAS Warthog Throttle - F-16C Block 50/52").
    public sealed record Page(string File, string Caption);

    public static void Write(IReadOnlyList<Page> pictures, string pdfFile, string title, string pageWord = "Page {0}")
    {
        if (pictures.Count == 0)
            throw new InvalidOperationException("No pictures to write.");
        List<(Page Page, SKBitmap Bitmap)> pages = [];
        try
        {
            foreach (Page picture in pictures)
            {
                SKBitmap? bitmap = SKBitmap.Decode(picture.File);
                if (bitmap == null || bitmap.Width <= 0 || bitmap.Height <= 0)
                {
                    bitmap?.Dispose();
                    continue;
                }
                pages.Add((picture, bitmap));
            }
            string? folder = Path.GetDirectoryName(Path.GetFullPath(pdfFile));
            if (!string.IsNullOrEmpty(folder))
                Directory.CreateDirectory(folder);
            string temp = pdfFile + ".tmp";
            using (FileStream stream = File.Create(temp))
            using (SKDocument document = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
                   {
                       Title = title, Creator = "JoyPro 2", Producer = "JoyPro 2", Creation = DateTime.Now, Modified = DateTime.Now
                   }))
            {
                WriteContents(document, pages, title, pageWord);
                for (int i = 0; i < pages.Count; i++)
                {
                    SKBitmap bitmap = pages[i].Bitmap;
                    float height = PageWidth * bitmap.Height / bitmap.Width;
                    SKCanvas canvas = document.BeginPage(PageWidth, height);
                    canvas.DrawNamedDestinationAnnotation(new SKPoint(0, 0), "p" + (i + 1).ToString(CultureInfo.InvariantCulture));
                    using SKPaint paint = new() { IsAntialias = true, FilterQuality = SKFilterQuality.High };
                    canvas.DrawBitmap(bitmap, new SKRect(0, 0, PageWidth, height), paint);
                    document.EndPage();
                }
                document.Close();
            }
            File.Move(temp, pdfFile, overwrite: true);
        }
        finally
        {
            foreach ((Page _, SKBitmap bitmap) in pages)
                bitmap.Dispose();
        }
    }

    // The first page: the title and one line per page (its number and what it shows), each line a link to its page.
    private static void WriteContents(SKDocument document, List<(Page Page, SKBitmap Bitmap)> pages, string title, string pageWord)
    {
        const float margin = 48f, lineHeight = 17f;
        int perPage = (int)((PageHeight - margin * 2 - 50) / lineHeight);
        int contentPages = Math.Max(1, (pages.Count + perPage - 1) / perPage);
        using SKTypeface face = SKTypeface.FromFamilyName("Segoe UI") ?? SKTypeface.Default;
        using SKFont titleFont = new(face, 22f);
        using SKFont lineFont = new(face, 11.5f);
        using SKPaint ink = new() { IsAntialias = true, Color = new SKColor(0x20, 0x20, 0x20) };
        using SKPaint faint = new() { IsAntialias = true, Color = new SKColor(0x70, 0x70, 0x70) };
        for (int start = 0; start < pages.Count || start == 0; start += perPage)
        {
            SKCanvas canvas = document.BeginPage(PageWidth, PageHeight);
            float y = margin + 22;
            if (start == 0)
            {
                canvas.DrawText(title, margin, y, titleFont, ink);
                canvas.DrawText(DateTime.Now.ToString("d", CultureInfo.CurrentCulture), margin, y + 20, lineFont, faint);
            }
            y += 50;
            for (int i = start; i < pages.Count && i < start + perPage; i++)
            {
                string number = string.Format(CultureInfo.CurrentCulture, pageWord, contentPages + i + 1);
                canvas.DrawText(number, margin, y, lineFont, faint);
                canvas.DrawText(pages[i].Page.Caption, margin + 70, y, lineFont, ink);
                canvas.DrawLinkDestinationAnnotation(new SKRect(margin, y - lineHeight + 4, PageWidth - margin, y + 4), "p" + (i + 1).ToString(CultureInfo.InvariantCulture));
                y += lineHeight;
            }
            document.EndPage();
            if (pages.Count == 0)
                break;
        }
    }
}
