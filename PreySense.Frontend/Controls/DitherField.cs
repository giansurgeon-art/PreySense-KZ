using System;

namespace PreySense.Frontend.Controls
{
    /// <summary>Animated background styles drawn behind an OSD pill.</summary>
    public enum DitherStyle
    {
        None,
        /// <summary>Turbo: a flame rising from the bottom edge, fast flicker.</summary>
        Flame,
        /// <summary>Performance: flat square particles flying left to right; bigger ones are nearer, brighter and faster.</summary>
        Streaks
    }

    /// <summary>
    /// Computes a low-resolution, ordered-dithered (4x4 Bayer) animated field. Each cell is either on or off, so when
    /// scaled up with nearest-neighbor sampling it reads as crisp pixel art. Pure math, no WPF types, so it is cheap
    /// enough to run every frame and easy to test.
    /// </summary>
    public static class DitherField
    {
        private static readonly double[] Bayer4 =
        [
            0, 8, 2, 10,
            12, 4, 14, 6,
            3, 11, 1, 9,
            15, 7, 13, 5
        ];

        private const int StreakParticles = 34;

        /// <summary>Device-independent pixels per cell: the flame is chunky pixel art, particles use full resolution.</summary>
        public static int CellSize(DitherStyle style) => style == DitherStyle.Streaks ? 1 : 2;

        /// <summary>Light blue used for the Performance particles, whatever the mode color.</summary>
        public static readonly (byte R, byte G, byte B) ParticleBlue = (0x5A, 0xB4, 0xFF);

        /// <summary>Opacity the OSD uses for each style.</summary>
        public static double DefaultOpacity(DitherStyle style) => style == DitherStyle.Streaks ? 0.72 : 0.30;

        /// <summary>Intensity 0-1 of the field at a cell (x right, y down) and time in seconds.</summary>
        public static double Intensity(DitherStyle style, int x, int y, int width, int height, double t)
        {
            if (style == DitherStyle.None || width <= 0 || height <= 0) return 0;
            double u = (double)x / width;          // 0 left .. 1 right
            double v = 1 - (double)y / (height - 1); // 0 bottom .. 1 top
            switch (style)
            {
                case DitherStyle.Flame:
                {
                    // Tongues: each column has its own flickering height; turbulence scrolls upward quickly.
                    double reach = 0.30 + 0.55 * Fbm(x * 0.11, t * 1.8, 1.3);
                    double turbulence = Fbm(x * 0.22, y * 0.38 + t * 5.0, t * 0.7) - 0.5;
                    double flame = 1 - v / reach;
                    // Capped below 1 so even the base stays a dither pattern rather than a solid band.
                    return Math.Min(0.82, Clamp(flame * 1.25 + turbulence * 0.7));
                }
                default:
                    return 0;
            }
        }

        /// <summary>True when the cell is lit: intensity against the 4x4 Bayer threshold.</summary>
        public static bool Lit(double intensity, int x, int y) =>
            intensity > (Bayer4[(y & 3) * 4 + (x & 3)] + 0.5) / 16.0;

        /// <summary>
        /// Fills straight-alpha BGRA pixels (top-down rows) with the dithered field in one color at the given opacity.
        /// </summary>
        public static void Render(byte[] bgra, int width, int height, DitherStyle style, double t,
            byte r, byte g, byte b, double opacity)
        {
            if (style == DitherStyle.Streaks)
            {
                RenderParticles(bgra, width, height, t, r, g, b, opacity);
                return;
            }
            byte alpha = (byte)Math.Round(Clamp(opacity) * 255);
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int i = (y * width + x) * 4;
                    bool lit = Lit(Intensity(style, x, y, width, height, t), x, y);
                    bgra[i] = b;
                    bgra[i + 1] = g;
                    bgra[i + 2] = r;
                    bgra[i + 3] = lit ? alpha : (byte)0;
                }
            }
        }

        /// <summary>Flat squares, no dithering: depth 0 (far) is 1 px, dim and slow; depth 1 (near) is 3 px, bright and fast.</summary>
        private static void RenderParticles(byte[] bgra, int width, int height, double t, byte r, byte g, byte b, double opacity)
        {
            Array.Clear(bgra);
            for (int i = 0; i < StreakParticles; i++)
            {
                double depth = Hash(i, 3, 41);
                int size = 1 + (int)(depth * 2.99);
                double speed = 60 + 300 * depth * depth; // pixels per second
                byte alpha = (byte)Math.Round(Clamp(opacity * (0.35 + 0.65 * depth)) * 255);
                // Nearer particles are lightened toward white so they sparkle against the dark pill.
                double lift = 0.25 + 0.4 * depth;
                byte pr = (byte)(r + (255 - r) * lift), pg = (byte)(g + (255 - g) * lift), pb = (byte)(b + (255 - b) * lift);
                int top = (int)(Hash(i, 5, 43) * Math.Max(1, height - size));
                double span = width + size;
                int left = (int)((t * speed + Hash(i, 7, 47) * span) % span) - size;
                for (int y = Math.Max(0, top); y < Math.Min(height, top + size); y++)
                {
                    for (int x = Math.Max(0, left); x < Math.Min(width, left + size); x++)
                    {
                        int p = (y * width + x) * 4;
                        if (bgra[p + 3] >= alpha) continue;
                        bgra[p] = pb;
                        bgra[p + 1] = pg;
                        bgra[p + 2] = pr;
                        bgra[p + 3] = alpha;
                    }
                }
            }
        }

        private static double Clamp(double value) => value < 0 ? 0 : value > 1 ? 1 : value;

        // Two octaves of smooth value noise in 3D (x, y, time), 0-1.
        private static double Fbm(double x, double y, double z) =>
            (ValueNoise(x, y, z) * 0.65 + ValueNoise(x * 2.1, y * 2.1, z * 1.7) * 0.35);

        private static double ValueNoise(double x, double y, double z)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y), zi = (int)Math.Floor(z);
            double xf = x - xi, yf = y - yi, zf = z - zi;
            double u = Smooth(xf), v = Smooth(yf), w = Smooth(zf);
            double Lerp(double a, double b, double f) => a + (b - a) * f;
            double c000 = Hash(xi, yi, zi), c100 = Hash(xi + 1, yi, zi), c010 = Hash(xi, yi + 1, zi), c110 = Hash(xi + 1, yi + 1, zi);
            double c001 = Hash(xi, yi, zi + 1), c101 = Hash(xi + 1, yi, zi + 1), c011 = Hash(xi, yi + 1, zi + 1), c111 = Hash(xi + 1, yi + 1, zi + 1);
            return Lerp(Lerp(Lerp(c000, c100, u), Lerp(c010, c110, u), v),
                        Lerp(Lerp(c001, c101, u), Lerp(c011, c111, u), v), w);
        }

        private static double Smooth(double f) => f * f * (3 - 2 * f);

        private static double Hash(int x, int y, int z)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + z * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535.0;
            }
        }
    }
}
