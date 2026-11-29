namespace FlowState;

/// <summary>
/// Android ana ekran widget'ının arka planı: vaktin gökyüzü geçişi, güneşin çevresinde hâle, gece yıldızlar.
/// Güneş saat, süre, yazılar ve düğmeler üstüne ayrıca konur.
/// </summary>
public static class WidgetScene
{
    /// <param name="w">Genişlik (dp = tampon pikseli).</param>
    /// <param name="sunX">Güneşin merkezi ve yarıçapı (dp); hâle buraya çizilir.</param>
    public static uint[] Sky(int w, int h, SkyPalette p, int sunX, int sunY, int sunR)
    {
        var px = new uint[w * h];
        uint top = p.SkyTop | 0xFF000000u, bottom = p.SkyBottom | 0xFF000000u, glow = p.Glow;
        double glowA = (glow >> 24) / 255.0;
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int bayer = ((x & 1) * 2 + (y & 1) * 3) % 4;               // 2×2 titreme: bantlar piksel piksel karışır
            double t = Math.Floor(Math.Clamp((double)y / Math.Max(1, h - 1) * 7 + (bayer - 1.5) * 0.18, 0, 6.99)) / 6;
            uint c = PixelArt.Mix(top, bottom, t);
            double dx = x - sunX, dy = y - sunY, d = Math.Sqrt(dx * dx + dy * dy) / (sunR * 1.55);
            if (d < 1)
            {
                double k = Math.Floor((1 - d) * 4 + (bayer - 1.5) * 0.2) / 4;   // basamaklı hâle
                if (k > 0) c = PixelArt.Mix(c, glow | 0xFF000000u, Math.Clamp(k, 0, 1) * glowA * 1.3);
            }
            px[y * w + x] = c;
        }

        // Gece yıldızları: sabit tohumla, güneşin uzağında, gökyüzünün üst üçte ikisinde.
        if (p.Stars > 0.05)
        {
            var rnd = new Random(7);
            int n = (int)(w * h / 260.0 * p.Stars);
            for (int i = 0; i < n; i++)
            {
                int x = rnd.Next(w), y = rnd.Next(Math.Max(1, h * 2 / 3));
                double dx = x - sunX, dy = y - sunY;
                if (dx * dx + dy * dy < sunR * sunR * 2.6) continue;
                uint s = PixelArt.Mix(px[y * w + x], 0xFFFFFFFF, (0.45 + 0.5 * rnd.NextDouble()) * p.Stars);
                px[y * w + x] = s;
                if (rnd.Next(5) == 0 && x + 1 < w && y + 1 < h)             // birkaç iri yıldız
                { px[y * w + x + 1] = s; px[(y + 1) * w + x] = s; px[(y + 1) * w + x + 1] = s; }
            }
        }

        Round(px, w, h, Math.Min(22, h / 3));
        return px;
    }

    /// <summary>Piksel basamaklı yuvarlak köşeler (saydam).</summary>
    static void Round(uint[] px, int w, int h, int r)
    {
        for (int y = 0; y < r; y++)
        for (int x = 0; x < r; x++)
        {
            double dx = r - x - 0.5, dy = r - y - 0.5;
            if (dx * dx + dy * dy <= r * r) continue;
            px[y * w + x] = px[y * w + w - 1 - x] = px[(h - 1 - y) * w + x] = px[(h - 1 - y) * w + w - 1 - x] = 0;
        }
    }
}
