using System;
using System.Collections.Generic;

namespace PKSkinLoader
{
    /// <summary>
    /// The slow, plain-number part of the old-age look: paints the face map, greys the pixels and packs the result for the
    /// graphics card (DXT, with mipmaps). No Unity calls in here, so it can run on a worker thread without the game stopping.
    /// Pictures are RGBA bytes, first row = bottom row, like Unity keeps them.
    /// </summary>
    internal static class AgeBake
    {
        public const int MapSize = 512;

        // ------------------------------------------------------------------ the face map (0 = no grey, 1 = grey first)

        /// <summary>
        /// How soon each point of the body turns grey: the front of the snout and the chin first, then around the eyes, a bit on
        /// the cheeks. The lower jaw and the rest of the snout are each measured along their own line from the head joint to
        /// their own tip, so an open mouth makes no difference.
        /// x, y, z: from the head joint. head, jaw, horn: how much each point hangs on those bones (0..1). Null = no snout found.
        /// </summary>
        public static float[] GreyPoints(float[] x, float[] y, float[] z, float[] head, float[] jaw, float[] horn, List<float[]> eyes)
        {
            int n = x.Length, jawN = 0;
            for (int i = 0; i < n; i++) if (jaw[i] > 0.5f) jawN++;
            bool hasJaw = jawN >= 10;
            var pick = new bool[n];
            float ax = 0, ay = 0, az = 0;
            for (int i = 0; i < n; i++)
            {
                pick[i] = hasJaw ? jaw[i] > 0.5f : head[i] > 0.5f;
                if (pick[i]) { ax += x[i]; ay += y[i]; az += z[i]; }
            }
            var low = new Line(ax, ay, az);
            if (!low.ToTip(x, y, z, pick)) return null;
            var top = low;
            if (hasJaw)
            {
                for (int i = 0; i < n; i++)
                {
                    float along, off;
                    low.Measure(x[i], y[i], z[i], out along, out off);
                    pick[i] = head[i] > 0.6f && jaw[i] < 0.2f && horn[i] < 0.2f && along > 0.3f && off < 0.9f;    // not the crests and frills
                }
                if (!top.ToTip(x, y, z, pick)) top = low;
                top.Length = Math.Min(top.Length, low.Length * 1.5f);      // a trunk goes on much further than the mouth
            }

            var val = new float[n];
            for (int i = 0; i < n; i++)
            {
                float w = Step(0.3f, 0.75f, head[i]) * (1f - Step(0.2f, 0.6f, horn[i]));
                if (w <= 0) continue;
                float la, lo, ta, to, isJaw = Step(0.3f, 0.7f, jaw[i]);
                low.Measure(x[i], y[i], z[i], out la, out lo);
                top.Measure(x[i], y[i], z[i], out ta, out to);
                float v = Math.Max(0.95f * Step(0.3f, 0.75f, la), Front(la, lo)) * isJaw;      // the chin a bit further back
                v = Math.Max(v, Front(ta, to) * (1f - isJaw));                                 // the front of the snout
                foreach (var e in eyes)
                {
                    float dx = x[i] - e[0], dy = y[i] - e[1], dz = z[i] - e[2];
                    v = Math.Max(v, 0.6f * (1f - Step(0.08f, 0.2f, (float)Math.Sqrt(dx * dx + dy * dy + dz * dz) / low.Length)));
                }
                v = Math.Max(v, 0.3f * Math.Max(Cheek(la, lo) * isJaw, Cheek(ta, to) * (1f - isJaw)));      // cheeks and brow, late and light
                val[i] = v * w;
            }
            return val;
        }

        private static float Front(float along, float off) { return Step(0.4f, 0.95f, along) * (1f - Step(0.45f, 0.65f, off)); }
        private static float Cheek(float along, float off) { return Step(0.05f, 0.4f, along) * (1f - Step(0.4f, 0.6f, off)); }

        /// <summary>A line from the head joint to the tip of the lower jaw or the snout.</summary>
        private struct Line
        {
            private float _x, _y, _z;
            public float Length;

            public Line(float x, float y, float z) { _x = _y = _z = 0; Length = 0; Aim(x, y, z); }

            private void Aim(float x, float y, float z)
            {
                float l = (float)Math.Sqrt(x * x + y * y + z * z);
                if (l > 1e-9f) { _x = x / l; _y = y / l; _z = z / l; }
            }

            private float Along(float x, float y, float z) { return x * _x + y * _y + z * _z; }

            /// <summary>Both as a part of the line's length.</summary>
            public void Measure(float x, float y, float z, out float along, out float off)
            {
                float a = Along(x, y, z), dx = x - _x * a, dy = y - _y * a, dz = z - _z * a;
                off = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz) / Length;
                along = a / Length;
            }

            /// <summary>Turns the line to the far end of the picked points, in a few rounds. False = there is no far end.</summary>
            public bool ToTip(float[] x, float[] y, float[] z, bool[] pick)
            {
                for (int pass = 0; ; pass++)
                {
                    float len = 0;
                    for (int i = 0; i < x.Length; i++) if (pick[i]) len = Math.Max(len, Along(x[i], y[i], z[i]));
                    if (!(len > 1e-4f)) return false;
                    Length = len;
                    if (pass == 3) return true;
                    float sx = 0, sy = 0, sz = 0;
                    for (int i = 0; i < x.Length; i++)
                    {
                        if (!pick[i]) continue;
                        float along, off;
                        Measure(x[i], y[i], z[i], out along, out off);
                        if (along > 0.9f && off < 0.75f) { sx += x[i]; sy += y[i]; sz += z[i]; }
                    }
                    Aim(sx, sy, sz);
                }
            }
        }

        /// <summary>Paints one value per mesh point into the texture's layout.</summary>
        public static float[] PaintMap(float[] val, float[] u, float[] v, int[] tris)
        {
            const int S = MapSize;
            var buf = new float[S * S];
            for (int i = 0; i < buf.Length; i++) buf[i] = -1f;
            for (int k = 0; k + 2 < tris.Length; k += 3)
            {
                int a = tris[k], b = tris[k + 1], c = tris[k + 2];
                Raster(buf, u[a] * S, v[a] * S, u[b] * S, v[b] * S, u[c] * S, v[c] * S, val[a], val[b], val[c]);
            }
            for (int pass = 0; pass < 4; pass++) Dilate(buf);   // no seams at the edges of the texture's islands
            for (int i = 0; i < buf.Length; i++) if (buf[i] < 0) buf[i] = 0;
            return buf;
        }

        private static void Raster(float[] buf, float ax, float ay, float bx, float by, float cx, float cy, float va, float vb, float vc)
        {
            const int S = MapSize;
            int minX = Math.Max(0, (int)Math.Floor(Math.Min(ax, Math.Min(bx, cx)))), maxX = Math.Min(S - 1, (int)Math.Ceiling(Math.Max(ax, Math.Max(bx, cx))));
            int minY = Math.Max(0, (int)Math.Floor(Math.Min(ay, Math.Min(by, cy)))), maxY = Math.Min(S - 1, (int)Math.Ceiling(Math.Max(ay, Math.Max(by, cy))));
            float area = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay);
            if (Math.Abs(area) < 1e-8f || maxX - minX > S / 2 || maxY - minY > S / 2) return;
            for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float w0 = ((bx - px) * (cy - py) - (cx - px) * (by - py)) / area;
                    float w1 = ((cx - px) * (ay - py) - (ax - px) * (cy - py)) / area;
                    float w2 = 1f - w0 - w1;
                    if (w0 < -0.01f || w1 < -0.01f || w2 < -0.01f) continue;
                    float val = w0 * va + w1 * vb + w2 * vc;
                    int i = y * S + x;
                    if (buf[i] < 0 || val < buf[i]) buf[i] = val;   // where islands overlap, the one without grey wins
                }
        }

        private static void Dilate(float[] buf)
        {
            const int S = MapSize;
            var copy = (float[])buf.Clone();
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int i = y * S + x;
                    if (copy[i] >= 0) continue;
                    float sum = 0; int n = 0;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int xx = x + dx, yy = y + dy;
                            if (xx < 0 || yy < 0 || xx >= S || yy >= S) continue;
                            float c = copy[yy * S + xx];
                            if (c >= 0) { sum += c; n++; }
                        }
                    if (n > 0) buf[i] = sum / n;
                }
        }

        /// <summary>
        /// Where the skin may change at all (1) and what stays as it is (0): eyes (extra map), and mouth, claws and teeth (black in
        /// the pattern). Both pictures are MapSize square, or null. A picture that would leave out most of the animal is ignored.
        /// </summary>
        public static float[] SkinArea(byte[] pattern, byte[] extra)
        {
            const int S = MapSize;
            var keep = new bool[S * S];
            Exclude(keep, pattern, p => p < 12, 0.35f);
            Exclude(keep, extra, p => p > 230, 0.1f);
            var area = new float[S * S];
            // grow by 2 and soften, so eyes keep their rim
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int n = 0, all = 0;
                    for (int dy = -2; dy <= 2; dy++)
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            int xx = x + dx, yy = y + dy;
                            if (xx < 0 || yy < 0 || xx >= S || yy >= S) continue;
                            all++;
                            if (keep[yy * S + xx]) n++;
                        }
                    area[y * S + x] = Math.Max(0f, 1f - 2.5f * n / all);
                }
            return area;
        }

        private static void Exclude(bool[] keep, byte[] px, Func<byte, bool> test, float most)
        {
            if (px == null) return;
            int n = 0;
            for (int i = 0; i < keep.Length; i++) if (test(px[i * 4])) n++;
            if (n > keep.Length * most) return;
            for (int i = 0; i < keep.Length; i++) if (test(px[i * 4])) keep[i] = true;
        }

        // ------------------------------------------------------------------ greying

        private const int N = 256;
        private static float[] _noise;

        /// <summary>A soft, tiling random pattern, 0..1.</summary>
        private static float[] Noise()
        {
            if (_noise != null) return _noise;
            var rng = new Random(4711);
            var sum = new float[N * N];
            float amp = 1f, total = 0;
            for (int cell = 32; cell >= 1; cell /= 2)
            {
                int g = N / cell;
                var grid = new float[g * g];
                for (int i = 0; i < grid.Length; i++) grid[i] = (float)rng.NextDouble();
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        int gx = x / cell, gy = y / cell;
                        float tx = Smooth((x % cell) / (float)cell), ty = Smooth((y % cell) / (float)cell);
                        float a = grid[gy * g + gx], b = grid[gy * g + (gx + 1) % g];
                        float c = grid[(gy + 1) % g * g + gx], d = grid[(gy + 1) % g * g + (gx + 1) % g];
                        sum[y * N + x] += amp * ((a + (b - a) * tx) * (1 - ty) + (c + (d - c) * tx) * ty);
                    }
                total += amp;
                amp *= 0.7f;
            }
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < sum.Length; i++) { sum[i] /= total; if (sum[i] < lo) lo = sum[i]; if (sum[i] > hi) hi = sum[i]; }
            for (int i = 0; i < sum.Length; i++) sum[i] = (sum[i] - lo) / (hi - lo);
            return _noise = sum;
        }

        private static float Smooth(float t) { return t * t * (3f - 2f * t); }
        internal static float Step(float a, float b, float x) { float t = (x - a) / (b - a); return t <= 0 ? 0 : t >= 1 ? 1 : Smooth(t); }

        /// <summary>Reads a MapSize map at a pixel of a bigger picture, smoothly.</summary>
        private static float Sample(float[] map, int x, int y, int w, int h)
        {
            const int S = MapSize;
            float fx = (x + 0.5f) * S / w - 0.5f, fy = (y + 0.5f) * S / h - 0.5f;
            if (fx < 0) fx = 0; if (fy < 0) fy = 0;
            int x0 = (int)fx, y0 = (int)fy;
            int x1 = x0 + 1 < S ? x0 + 1 : x0, y1 = y0 + 1 < S ? y0 + 1 : y0;
            float tx = fx - x0, ty = fy - y0;
            float a = map[y0 * S + x0], b = map[y0 * S + x1], c = map[y1 * S + x0], d = map[y1 * S + x1];
            return (a + (b - a) * tx) * (1 - ty) + (c + (d - c) * tx) * ty;
        }

        /// <summary>How grey the face is at a pixel (0..1): the map's strongest places first, broken up like single hairs or scales.</summary>
        private static float Grey(float map, float strength, float soft, float fine)
        {
            if (map <= 0.01f) return 0f;
            // the grey starts at the chin and lips and creeps up the face with age
            float reach = map * (0.55f + 0.75f * strength) + (soft - 0.5f) * 0.3f * Math.Min(1f, map * 3f);
            float g = Step(0.3f, 0.85f, reach);
            g *= 0.72f + 0.5f * fine;
            return Math.Min(1f, g) * Math.Min(1f, 0.45f + 0.55f * strength);
        }

        /// <summary>
        /// The diffuse, aged in place. strength 0..1 (a bit more is allowed). face / area: MapSize maps, face may be null.
        /// Alpha is never touched: it hides model parts.
        /// </summary>
        public static void AgeDiffuse(byte[] px, int w, int h, float[] face, float[] area, float strength)
        {
            var noise = Noise();
            for (int y = 0; y < h; y++)
            {
                // the same picture size on every texture: noise in steps of 1/2048 of the texture
                int ny = (int)((long)y * 2048 / h);
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    float ok = Sample(area, x, y, w, h);
                    if (ok <= 0.004f) continue;
                    int nx = (int)((long)x * 2048 / w);
                    float soft = noise[(ny >> 1) % N * N + (nx >> 1) % N];
                    float fine = noise[(ny * 3 + 77) % N * N + (nx * 3 + 31) % N];
                    float r = px[i], g = px[i + 1], b = px[i + 2];
                    float lum = 0.299f * r + 0.587f * g + 0.114f * b;

                    // the whole coat: less colour, a little paler, not perfectly even
                    float fade = strength * ok * (0.75f + 0.5f * soft);
                    float ds = Math.Min(0.8f, 0.42f * fade);
                    r += (lum - r) * ds; g += (lum - g) * ds; b += (lum - b) * ds;
                    float lift = 0.085f * fade;
                    r += (215f - r) * lift; g += (212f - g) * lift; b += (206f - b) * lift;

                    if (face != null)
                    {
                        float k = Grey(Sample(face, x, y, w, h), strength, soft, fine) * ok;
                        if (k > 0f)
                        {
                            // light grey that keeps the drawing underneath; already light skin never gets darker
                            float t = Math.Max(lum, 118f + 0.42f * lum);
                            if (t > 238f) t = Math.Max(lum, 238f);
                            r += (t * 1.005f - r) * k; g += (t - g) * k; b += (t * 0.975f - b) * k;
                        }
                    }
                    px[i] = B(r); px[i + 1] = B(g); px[i + 2] = B(b);
                }
            }
        }

        /// <summary>The pattern mask with the grey part of the face taken out, so colour sliders and mutations don't tint it.</summary>
        public static void AgePattern(byte[] px, int w, int h, float[] face, float[] area, float strength)
        {
            var noise = Noise();
            for (int y = 0; y < h; y++)
            {
                int ny = (int)((long)y * 2048 / h);
                for (int x = 0; x < w; x++)
                {
                    float m = Sample(face, x, y, w, h);
                    if (m <= 0.01f) continue;
                    int nx = (int)((long)x * 2048 / w);
                    float k = Grey(m, strength, noise[(ny >> 1) % N * N + (nx >> 1) % N], noise[(ny * 3 + 77) % N * N + (nx * 3 + 31) % N]) * Sample(area, x, y, w, h);
                    if (k <= 0f) continue;
                    int i = (y * w + x) * 4;
                    px[i] = B(px[i] * (1f - Step(0.05f, 0.6f, k)));
                }
            }
        }

        private static byte B(float v) { return v <= 0 ? (byte)0 : v >= 255 ? (byte)255 : (byte)(v + 0.5f); }

        // ------------------------------------------------------------------ packing for the graphics card

        public static int MipCount(int w, int h)
        {
            int n = 1;
            for (int m = Math.Max(w, h); m > 1; m >>= 1) n++;
            return n;
        }

        public static int PackedSize(int w, int h, bool alpha)
        {
            int total = 0, n = MipCount(w, h);
            for (int i = 0; i < n; i++)
            {
                total += Math.Max(1, (w + 3) / 4) * Math.Max(1, (h + 3) / 4) * (alpha ? 16 : 8);
                w = Math.Max(1, w / 2); h = Math.Max(1, h / 2);
            }
            return total;
        }

        /// <summary>DXT5 (alpha) or DXT1 with all mipmaps, ready for Texture2D.LoadRawTextureData. Uses px as scratch space.</summary>
        public static byte[] Pack(byte[] px, int w, int h, bool alpha)
        {
            var o = new byte[PackedSize(w, h, alpha)];
            int at = 0, n = MipCount(w, h);
            var rgb = new int[48];
            var a = new byte[16];
            for (int mip = 0; mip < n; mip++)
            {
                for (int by = 0; by < h; by += 4)
                    for (int bx = 0; bx < w; bx += 4)
                    {
                        for (int y = 0; y < 4; y++)
                        {
                            int row = Math.Min(by + y, h - 1) * w;
                            for (int x = 0; x < 4; x++)
                            {
                                int s = (row + Math.Min(bx + x, w - 1)) * 4, k = y * 4 + x;
                                rgb[k * 3] = px[s]; rgb[k * 3 + 1] = px[s + 1]; rgb[k * 3 + 2] = px[s + 2];
                                a[k] = px[s + 3];
                            }
                        }
                        if (alpha) { AlphaBlock(a, o, at); at += 8; }
                        ColourBlock(rgb, o, at); at += 8;
                    }
                if (mip + 1 < n) Half(px, ref w, ref h);
            }
            return o;
        }

        /// <summary>Half the size, in place.</summary>
        internal static void Half(byte[] px, ref int w, ref int h)
        {
            int w2 = Math.Max(1, w / 2), h2 = Math.Max(1, h / 2);
            for (int y = 0; y < h2; y++)
                for (int x = 0; x < w2; x++)
                {
                    int y0 = Math.Min(y * 2, h - 1), y1 = Math.Min(y0 + 1, h - 1), x0 = Math.Min(x * 2, w - 1), x1 = Math.Min(x0 + 1, w - 1);
                    int a = (y0 * w + x0) * 4, b = (y0 * w + x1) * 4, c = (y1 * w + x0) * 4, d = (y1 * w + x1) * 4, o = (y * w2 + x) * 4;
                    for (int k = 0; k < 4; k++) px[o + k] = (byte)((px[a + k] + px[b + k] + px[c + k] + px[d + k] + 2) / 4);
                }
            w = w2; h = h2;
        }

        private static void AlphaBlock(byte[] a, byte[] o, int at)
        {
            int lo = 255, hi = 0;
            for (int i = 0; i < 16; i++) { if (a[i] < lo) lo = a[i]; if (a[i] > hi) hi = a[i]; }
            o[at] = (byte)hi; o[at + 1] = (byte)lo;
            ulong bits = 0;
            if (hi > lo)
                for (int i = 0; i < 16; i++)
                {
                    int q = ((hi - a[i]) * 14 + (hi - lo)) / (2 * (hi - lo));   // 0 = hi .. 7 = lo
                    int idx = q == 0 ? 0 : q >= 7 ? 1 : q + 1;
                    bits |= (ulong)idx << (3 * i);
                }
            for (int i = 0; i < 6; i++) o[at + 2 + i] = (byte)(bits >> (8 * i));
        }

        private static void ColourBlock(int[] c, byte[] o, int at)
        {
            float mr = 0, mg = 0, mb = 0;
            for (int i = 0; i < 48; i += 3) { mr += c[i]; mg += c[i + 1]; mb += c[i + 2]; }
            mr /= 16; mg /= 16; mb /= 16;
            float rr = 0, rg = 0, rb = 0, gg = 0, gb = 0, bb = 0;
            for (int i = 0; i < 48; i += 3)
            {
                float r = c[i] - mr, g = c[i + 1] - mg, b = c[i + 2] - mb;
                rr += r * r; rg += r * g; rb += r * b; gg += g * g; gb += g * b; bb += b * b;
            }
            // the main direction of the colours in this block
            float ax = 0.6f, ay = 0.7f, az = 0.4f;
            if (rr + gg + bb > 0.01f)
                for (int k = 0; k < 4; k++)
                {
                    float x = ax * rr + ay * rg + az * rb, y = ax * rg + ay * gg + az * gb, z = ax * rb + ay * gb + az * bb;
                    float m = Math.Max(Math.Abs(x), Math.Max(Math.Abs(y), Math.Abs(z)));
                    if (m < 1e-6f) break;
                    ax = x / m; ay = y / m; az = z / m;
                }
            float len = ax * ax + ay * ay + az * az;
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < 48; i += 3)
            {
                float t = ((c[i] - mr) * ax + (c[i + 1] - mg) * ay + (c[i + 2] - mb) * az) / len;
                if (t < lo) lo = t; if (t > hi) hi = t;
            }
            float inset = (hi - lo) / 24f;
            lo += inset; hi -= inset;
            int c0 = To565(mr + ax * hi, mg + ay * hi, mb + az * hi), c1 = To565(mr + ax * lo, mg + ay * lo, mb + az * lo);
            if (c0 < c1) { int t = c0; c0 = c1; c1 = t; }
            uint bits = 0;
            if (c0 != c1)
            {
                int r0, g0, b0, r1, g1, b1;
                From565(c0, out r0, out g0, out b0); From565(c1, out r1, out g1, out b1);
                int dr = r0 - r1, dg = g0 - g1, db = b0 - b1;
                float d = dr * dr + dg * dg + db * db;
                for (int i = 0; i < 16; i++)
                {
                    float t = ((c[i * 3] - r1) * dr + (c[i * 3 + 1] - g1) * dg + (c[i * 3 + 2] - b1) * db) / d;   // 1 = c0, 0 = c1
                    uint idx = t > 0.8333f ? 0u : t > 0.5f ? 2u : t > 0.1667f ? 3u : 1u;
                    bits |= idx << (2 * i);
                }
            }
            o[at] = (byte)c0; o[at + 1] = (byte)(c0 >> 8); o[at + 2] = (byte)c1; o[at + 3] = (byte)(c1 >> 8);
            o[at + 4] = (byte)bits; o[at + 5] = (byte)(bits >> 8); o[at + 6] = (byte)(bits >> 16); o[at + 7] = (byte)(bits >> 24);
        }

        private static int To565(float r, float g, float b)
        {
            int R = (int)(Math.Max(0, Math.Min(255, r)) * 31f / 255f + 0.5f), G = (int)(Math.Max(0, Math.Min(255, g)) * 63f / 255f + 0.5f), Bl = (int)(Math.Max(0, Math.Min(255, b)) * 31f / 255f + 0.5f);
            return R << 11 | G << 5 | Bl;
        }

        private static void From565(int c, out int r, out int g, out int b)
        {
            r = c >> 11 & 31; g = c >> 5 & 63; b = c & 31;
            r = r << 3 | r >> 2; g = g << 2 | g >> 4; b = b << 3 | b >> 2;
        }
    }
}
