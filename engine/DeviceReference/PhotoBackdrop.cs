#if NET
#nullable disable
#endif
using System;
using System.Collections.Generic;

namespace JoyPro.DeviceReference
{
    // (2.7.7) A maker's product photo on a plain light studio backdrop (white, light grey) shown on a dark page sat in a
    // big white rectangle. On a dark page the backdrop is keyed out: a flood fill from the photo's border over the pixels
    // close to the backdrop colour (the product's own light parts inside its outline stay), soft edges ramp the alpha
    // and lose the backdrop's tint (no light halo). Photos with a dark, busy or already transparent border stay as they
    // are. Pixels: 32 bit, 4 bytes per pixel, alpha at offset 3; the colour channel order does not matter.
    public static class PhotoBackdrop
    {
        // Colour distance (RGB, Euclidean) up to which a pixel is the backdrop / from which it is the product.
        private const double Inside = 18, Edge = 46;

        // Backdrop pixels: opaque, neutral (no colour cast) and light. A studio backdrop may be graded (a vignette, a
        // light grey floor fading to white) or letterboxed (a grey photo band between white bars); each of these counts.
        private const int LightLevel = 150, NeutralSpread = 30;
        // Colour distance up to which the fill follows a graded backdrop (the backdrop colour moves along with it).
        private const double Follow = 7;

        // The backdrop colour (the median of the border) when the border is a plain light backdrop: most border pixels
        // opaque, neutral and light, the median light. null otherwise.
        public static int[] PlainLightBorder(byte[] px, int width, int height, int stride)
        {
            List<int[]> border = BorderPixels(px, width, height, stride);
            if (border.Count == 0)
                return null;
            int[] median = new int[3];
            for (int c = 0; c < 3; c++)
            {
                List<int> values = new List<int>(border.Count);
                foreach (int[] p in border)
                    values.Add(p[c]);
                values.Sort();
                median[c] = values[values.Count / 2];
            }
            if (median[0] + median[1] + median[2] < 3 * 200)
                return null;
            int plain = 0;
            foreach (int[] p in border)
            {
                if (IsBackdrop(p[0], p[1], p[2], p[3]))
                    plain++;
            }
            return plain >= border.Count * 0.75 ? median : null;
        }

        private static bool IsBackdrop(int r, int g, int b, int a)
        {
            return a >= 250 && r + g + b >= 3 * LightLevel && Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) <= NeutralSpread;
        }

        // The share of the border that is opaque and near white (the test of "a white block on a dark page").
        public static double LightBorderShare(byte[] px, int width, int height, int stride)
        {
            List<int[]> border = BorderPixels(px, width, height, stride);
            if (border.Count == 0)
                return 0;
            int light = 0;
            foreach (int[] p in border)
            {
                if (p[3] >= 200 && p[0] + p[1] + p[2] >= 3 * 215)
                    light++;
            }
            return (double)light / border.Count;
        }

        // Keys the plain light backdrop out (in place). False when the photo has none. The fill starts at every backdrop
        // pixel of the border and carries the local backdrop colour along, so a graded backdrop is followed while the
        // product's outline (a jump in colour) stops it.
        public static bool KeyOut(byte[] px, int width, int height, int stride)
        {
            if (PlainLightBorder(px, width, height, stride) == null)
                return false;
            int[] local = new int[width * height];
            bool[] seen = new bool[width * height];
            Queue<int> queue = new Queue<int>();
            Action<int, int, int> visit = (x, y, from) =>
            {
                int k = y * width + x;
                if (seen[k])
                    return;
                int o = y * stride + x * 4;
                int back = from;
                if (back < 0)
                {
                    if (!IsBackdrop(px[o], px[o + 1], px[o + 2], px[o + 3]))
                        return;
                    back = Pack(px, o);
                }
                double d = Distance(px, o, back);
                if (d > Edge)
                    return;
                // A pixel close to the backdrop colour becomes the backdrop colour from here on (a graded backdrop).
                local[k] = d <= Follow && IsBackdrop(px[o], px[o + 1], px[o + 2], 255) ? Pack(px, o) : back;
                seen[k] = true;
                queue.Enqueue(k);
            };
            int[] box = OpaqueBox(px, width, height, stride);
            for (int x = box[0]; x <= box[2]; x++)
            {
                visit(x, box[1], -1);
                visit(x, box[3], -1);
            }
            for (int y = box[1]; y <= box[3]; y++)
            {
                visit(box[0], y, -1);
                visit(box[2], y, -1);
            }
            List<int> keyed = new List<int>();
            while (queue.Count > 0)
            {
                int k = queue.Dequeue();
                keyed.Add(k);
                int x = k % width, y = k / width;
                int o = y * stride + x * 4;
                // Only pixels that are (nearly) the backdrop spread the fill: the product's outline stops it.
                if (Distance(px, o, local[k]) <= Inside + (Edge - Inside) * 0.5)
                {
                    if (x > 0) visit(x - 1, y, local[k]);
                    if (x < width - 1) visit(x + 1, y, local[k]);
                    if (y > 0) visit(x, y - 1, local[k]);
                    if (y < height - 1) visit(x, y + 1, local[k]);
                }
            }
            // Alpha after the fill (the fill reads the original colours).
            foreach (int k in keyed)
            {
                int x = k % width, y = k / width;
                int o = y * stride + x * 4;
                int back = local[k];
                double d = Distance(px, o, back);
                double a = d <= Inside ? 0 : Math.Min(1, (d - Inside) / (Edge - Inside));
                if (a <= 0)
                {
                    px[o] = px[o + 1] = px[o + 2] = 0;
                    px[o + 3] = 0;
                    continue;
                }
                // The edge pixel without the backdrop's share (colour = a * product + (1 - a) * backdrop).
                for (int c = 0; c < 3; c++)
                {
                    int bc = (back >> (16 - 8 * c)) & 255;
                    double v = (px[o + c] - (1 - a) * bc) / a;
                    px[o + c] = (byte)Math.Max(0, Math.Min(255, Math.Round(v)));
                }
                px[o + 3] = (byte)Math.Round(a * px[o + 3]);
            }
            return true;
        }

        private static int Pack(byte[] px, int o)
        {
            return (px[o] << 16) | (px[o + 1] << 8) | px[o + 2];
        }

        private static List<int[]> BorderPixels(byte[] px, int width, int height, int stride)
        {
            List<int[]> list = new List<int[]>();
            if (px == null || width < 3 || height < 3 || stride < width * 4 || px.Length < stride * height)
                return list;
            int[] box = OpaqueBox(px, width, height, stride);
            int step = Math.Max(1, (width + height) / 600);
            for (int x = box[0]; x <= box[2]; x += step)
            {
                list.Add(Pixel(px, box[1] * stride + x * 4));
                list.Add(Pixel(px, box[3] * stride + x * 4));
            }
            for (int y = box[1]; y <= box[3]; y += step)
            {
                list.Add(Pixel(px, y * stride + box[0] * 4));
                list.Add(Pixel(px, y * stride + box[2] * 4));
            }
            return list;
        }

        // (2.7.7, PFC Cirrus pedals) A photo with a transparent margin around its white studio backdrop: the border is the
        // edge of the opaque part (left, top, right, bottom; the whole picture when it is opaque to its edge).
        private static int[] OpaqueBox(byte[] px, int width, int height, int stride)
        {
            int x0 = width, y0 = height, x1 = -1, y1 = -1;
            for (int y = 0; y < height; y++)
            {
                int row = y * stride;
                for (int x = 0; x < width; x++)
                {
                    if (px[row + x * 4 + 3] < 8)
                        continue;
                    if (x < x0) x0 = x;
                    if (x > x1) x1 = x;
                    if (y < y0) y0 = y;
                    if (y > y1) y1 = y;
                }
            }
            return x1 < 0 || x1 - x0 < 2 || y1 - y0 < 2 ? new[] { 0, 0, width - 1, height - 1 } : new[] { x0, y0, x1, y1 };
        }

        private static int[] Pixel(byte[] px, int o)
        {
            return new int[] { px[o], px[o + 1], px[o + 2], px[o + 3] };
        }

        private static double Distance(byte[] px, int o, int back)
        {
            if (px[o + 3] < 8)
                return 0;
            double r = px[o] - ((back >> 16) & 255), g = px[o + 1] - ((back >> 8) & 255), b = px[o + 2] - (back & 255);
            return Math.Sqrt(r * r + g * g + b * b);
        }
    }
}
