using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RevitCDE.Core.Models;

namespace RevitCDE.Plugin.Services
{
    /// <summary>
    /// Extrae automáticamente una paleta corporativa armónica (Primario, Secundario, Acento y Fondos)
    /// a partir de una imagen corporativa (.png, .jpg, .bmp) usando WPF BitmapSource nativo.
    /// </summary>
    public static class BrandingPaletteExtractor
    {
        public static BrandingPalette ExtractFromImageFile(string filePath)
        {
            var fallback = new BrandingPalette();
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return fallback;

            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            if (ext == ".svg") return fallback;

            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 96;
                bmp.UriSource = new Uri(filePath, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();

                var converted = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
                int w = converted.PixelWidth;
                int h = converted.PixelHeight;
                int stride = w * 4;
                byte[] pixels = new byte[h * stride];
                converted.CopyPixels(pixels, stride, 0);

                var buckets = new Dictionary<string, (double score, double rSum, double gSum, double bSum, int count)>();

                for (int i = 0; i < pixels.Length; i += 4)
                {
                    byte b = pixels[i];
                    byte g = pixels[i + 1];
                    byte r = pixels[i + 2];
                    byte a = pixels[i + 3];
                    if (a < 140) continue;

                    double max = Math.Max(r, Math.Max(g, b));
                    double min = Math.Min(r, Math.Min(g, b));
                    double sat = max <= 0 ? 0 : (max - min) / max;
                    double lum = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;

                    // Ignorar fondos blancos/negros/grises neutros al buscar el color de marca
                    if (lum > 0.92 || lum < 0.08 || sat < 0.16) continue;

                    int qr = (r / 24) * 24;
                    int qg = (g / 24) * 24;
                    int qb = (b / 24) * 24;
                    string key = $"{qr}_{qg}_{qb}";

                    double weight = 1.0 + sat * 2.6;
                    if (buckets.TryGetValue(key, out var cur))
                    {
                        buckets[key] = (cur.score + weight, cur.rSum + r, cur.gSum + g, cur.bSum + b, cur.count + 1);
                    }
                    else
                    {
                        buckets[key] = (weight, r, g, b, 1);
                    }
                }

                if (buckets.Count == 0)
                    return fallback;

                var ordered = buckets.Values.OrderByDescending(v => v.score).ToList();
                var top = ordered[0];
                int r1 = (int)Math.Round(top.rSum / top.count);
                int g1 = (int)Math.Round(top.gSum / top.count);
                int b1 = (int)Math.Round(top.bSum / top.count);

                int r2 = Clamp(r1 + 28);
                int g2 = Clamp(g1 + 42);
                int b2 = Clamp(b1 + 52);

                foreach (var cand in ordered.Skip(1))
                {
                    int cr = (int)Math.Round(cand.rSum / cand.count);
                    int cg = (int)Math.Round(cand.gSum / cand.count);
                    int cb = (int)Math.Round(cand.bSum / cand.count);
                    double dist = Math.Sqrt(Math.Pow(cr - r1, 2) + Math.Pow(cg - g1, 2) + Math.Pow(cb - b1, 2));
                    if (dist > 68)
                    {
                        r2 = cr; g2 = cg; b2 = cb;
                        break;
                    }
                }

                int ar = Clamp((int)(r1 * 0.78));
                int ag = Clamp((int)(g1 * 0.78));
                int ab = Clamp((int)(b1 * 0.78));

                // Superficie cálida minimalista ligeramente teñida con el color de marca
                int dr = Clamp((int)(r1 * 0.05 + 225));
                int dg = Clamp((int)(g1 * 0.05 + 225));
                int db = Clamp((int)(b1 * 0.05 + 220));

                double primaryLum = (0.299 * r1 + 0.587 * g1 + 0.114 * b1) / 255.0;

                return new BrandingPalette
                {
                    PrimaryColor = ToHex(r1, g1, b1),
                    SecondaryColor = ToHex(r2, g2, b2),
                    AccentColor = ToHex(ar, ag, ab),
                    SurfaceDark = ToHex(dr, dg, db),
                    SurfaceCard = "#FFFFFF",
                    TextOnPrimary = primaryLum > 0.65 ? "#181C1B" : "#FFFFFF",
                    IsCustomFromLogo = true
                };
            }
            catch
            {
                return fallback;
            }
        }

        private static int Clamp(int v) => Math.Max(0, Math.Min(255, v));
        private static string ToHex(int r, int g, int b) => $"#{r:X2}{g:X2}{b:X2}";
    }
}
