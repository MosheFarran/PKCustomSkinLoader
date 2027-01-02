using System;
using System.Collections.Generic;

namespace PKSkinLoader
{
    /// <summary>
    /// Works out how long the fur should be on each point of an animal, for the automatic coats (Whole body, winter fuzz).
    /// Plain maths on the animal's shape, no Unity calls, so it can be tested outside the game. Positions are in metres, Y is up.
    /// - one even coat, a little shorter where the body gets thin (legs, neck, tail tip) and underneath
    /// - gets shorter bit by bit towards the feet, face and armour, measured along the skin, instead of stopping at a line
    /// - slightly uneven hairs, made in 3D so there are no seams between the parts of the texture
    /// - armour (shells, scutes) and loose parts (claws, teeth, eyes, quill cards) stay bare
    /// </summary>
    internal sealed class CoatMaker
    {
        // in: the animal
        public float[] X, Y, Z, NX, NY, NZ;      // per vertex
        public float[] U, V;
        public int[] Tris;
        public float[] BX, BY, BZ;               // per bone
        public int[] Parent;                     // bone index, or -1
        public bool[] BareBone;                  // head, hands, feet
        public bool[] LimbBone;                  // legs and arms: never armour
        public float[] HeadBare;                 // per vertex: 1 = part of the head
        public bool[] BareTri;                   // per triangle: see-through cards (quills, feathers), or null
        public float ArmourUp = 2f;              // skin on the body facing up more than this is armour (2 = no armour)
        public bool WholeShell;                  // a shell: the texture part that makes the top of the back, and the tail, are armour down to their edges
        public bool[] TailBone;

        // out
        public float[] Fur;                      // per vertex, before the tufts
        public float[] Skin;                     // per vertex: 0 on spikes, plates and loose parts, 1 on normal skin
        public float Length;                     // body length
        public int Sticking, Loose;

        public const float Even = 0.87f;         // the longest fur on the map before it gets uneven, so the longest hairs still fit

        private int _n;
        private int[] _weld;                     // vertex -> welded point
        private int _points;
        private bool[] _loose;

        public void Run()
        {
            _n = X.Length;
            float minX = Min(X), maxX = Max(X), minY = Min(Y), maxY = Max(Y), minZ = Min(Z), maxZ = Max(Z);
            Length = Math.Max(0.05f, Math.Max(maxX - minX, maxZ - minZ));
            float height = Math.Max(0.01f, maxY - minY);
            Weld();
            var loose = _loose = LooseParts();

            var near = new int[_n];
            var reach = new float[_n];
            var over = new float[_n];                // height above the bone
            var foot = new bool[_n];                 // on a hand or foot
            for (int i = 0; i < _n; i++)
            {
                float best = float.MaxValue;
                int from = 0;
                for (int j = 0; j < BX.Length; j++)
                {
                    int p = Parent[j] >= 0 ? Parent[j] : j;
                    float h, s = ToSegment(i, j, p, out h);      // the bone itself, not only its joint
                    if (s < best) { best = s; near[i] = j; from = p; over[i] = h; }
                }
                reach[i] = (float)Math.Sqrt(best);
                foot[i] = LimbBone[near[i]] && BareBone[from] && LimbBone[from];
            }

            var shell = WholeShell ? Shell(near, maxY, height) : null;
            var deep = Thickness();
            var feet = new bool[_points]; var head = new bool[_points]; var spikes = new bool[_points];
            for (int i = 0; i < _n; i++)
            {
                int p = _weld[i];
                // Spikes, plates, sails: thin, and away from the bone. Skin that goes around its bone is always thicker than that.
                // Only above the bone: the underside of a tail can be thin too, and that is just skin.
                // Sails and plates face sideways: thin places facing up have a fold or a hollow under them.
                if (!LimbBone[near[i]] && over[i] > 0f && Math.Abs(NY[i]) < 0.55f && reach[i] > Length * 0.02f && deep[i] < reach[i] * 0.4f) { spikes[p] = true; Sticking++; }
                if (shell != null && shell[i]) spikes[p] = true;
                if (foot[i] && deep[i] < Length * 0.05f) feet[p] = true;      // not the chest behind a hand
                if (HeadBare[i] > 0.7f) head[p] = true;
            }
            var bumps = Bumps(near);

            // a lone point is a fold in the skin, not a spike
            Neighbours();
            var lone = new List<int>();
            for (int p = 0; p < _points; p++)
            {
                if (!spikes[p]) continue;
                int same = 0, all = _start[p + 1] - _start[p];
                for (int k = _start[p]; k < _start[p + 1]; k++) if (spikes[_next[k]]) same++;
                if (same * 2 < all) lone.Add(p);
            }
            foreach (int p in lone) spikes[p] = false;

            var toFeet = DistanceFrom(feet);
            var toHead = DistanceFrom(head);
            var toSpikes = DistanceFrom(spikes);
            var toBumps = DistanceFrom(bumps);
            var radius = Relax(PerPoint(reach), 12);
            var ny = Relax(PerPoint(NY), 6);
            var up = ArmourUp < 1.5f && !WholeShell ? Relax(PerPoint(NY), 16) : null;
            var isLimb = new float[_n];
            for (int i = 0; i < _n; i++) isLimb[i] = LimbBone[near[i]] ? 1f : 0f;
            var leg = Relax(PerPoint(isLimb), 16);
            // how far up the legs the coat gets shorter: most of a long leg, but not the flanks of an animal with short ones
            var legs = new List<float>();
            for (int p = 0; p < _points; p++) if (leg[p] > 0.9f && toFeet[p] > 0f && toFeet[p] < Length) legs.Add(toFeet[p]);
            legs.Sort();
            float shin = legs.Count > 10 ? Math.Min(Length * 0.09f, legs[(int)(legs.Count * 0.9f)] * 0.75f) : Length * 0.05f;
            // the thick part of the body: only a few thin limbs above this
            var sorted = (float[])radius.Clone();
            Array.Sort(sorted);
            float thick = Math.Max(1e-4f, sorted[(int)(sorted.Length * 0.9f)]);

            // One even coat, like the baby fuzz the game's own artists painted: nearly the same length everywhere, a bit shorter on
            // thin parts and underneath, and getting shorter bit by bit towards the feet, the face and any armour.
            var fur = new float[_points];
            var smooth = new float[_points];         // 0 on spikes, plates and loose parts, 1 on the skin between them
            for (int p = 0; p < _points; p++)
            {
                if (loose[p]) continue;
                smooth[p] = Smooth(0f, Length * 0.025f, toSpikes[p]) * Smooth(0f, Length * 0.008f, toBumps[p]);
                float size = 0.68f + 0.32f * (float)Math.Sqrt(Clamp01(radius[p] / thick));
                float under = 1f - 0.2f * Smooth(0.3f, 0.9f, -ny[p]);
                float fade = Mix(1f, Smooth(0f, shin, toFeet[p]), Smooth(0f, 0.5f, leg[p])) * Smooth(0f, Length * 0.05f, toHead[p]) * smooth[p];
                if (up != null) fade *= 1f - Smooth(ArmourUp - 0.3f, ArmourUp + 0.25f, up[p]);
                fur[p] = size * under * fade;
            }
            fur = Relax(fur, 4);
            for (int p = 0; p < _points; p++) if (loose[p] || feet[p] || head[p] || spikes[p] || bumps[p]) fur[p] = 0f;
            Fur = new float[_n];
            Skin = new float[_n];
            for (int i = 0; i < _n; i++) { Fur[i] = fur[_weld[i]]; Skin[i] = smooth[_weld[i]]; }
        }

        /// <summary>Fur at one spot: the smooth value, a little uneven. 0..1.</summary>
        public static float Tufts(float fur, float x, float y, float z, float length)
        {
            if (fur <= 0.004f) return 0f;
            float k = 1f / Math.Max(0.05f, length);
            x *= k; y *= k; z *= k;
            float big = Noise(x * 14f, y * 14f, z * 14f);
            float mid = Noise(x * 38f + 7f, y * 38f, z * 38f);
            float small = Noise(x * 105f, y * 105f + 3f, z * 105f);
            float tiny = Noise(x * 260f, y * 260f, z * 260f + 5f);
            float n = big * 0.3f + mid * 0.32f + small * 0.23f + tiny * 0.15f;      // about 0.25..0.75
            float uneven = 0.86f + 0.28f * Clamp01((n - 0.25f) * 2f);               // 0.86..1.14: hairs differ a little, no patches
            return Clamp01(fur * uneven * Even);
        }

        /// <summary>The coat as a texture (0..1, size x size), with the edges of each part grown a little so no seams show.</summary>
        public float[] Paint(int size)
        {
            var buf = new float[size * size];
            for (int i = 0; i < buf.Length; i++) buf[i] = -1f;
            for (int pass = 0; pass < 2; pass++)          // the body first, then loose parts where the body left room
            for (int k = 0; k + 2 < Tris.Length; k += 3)
            {
                int a = Tris[k], b = Tris[k + 1], c = Tris[k + 2];
                if (_loose[_weld[a]] != (pass == 1)) continue;
                // the texture repeats: some species have parts laid out next to it instead of on it
                float tu = (float)Math.Floor((U[a] + U[b] + U[c]) / 3f), tv = (float)Math.Floor((V[a] + V[b] + V[c]) / 3f);
                float ax = (U[a] - tu) * size, ay = (V[a] - tv) * size, bx = (U[b] - tu) * size, by = (V[b] - tv) * size, cx = (U[c] - tu) * size, cy = (V[c] - tv) * size;
                int x0 = Math.Max(0, (int)Math.Floor(Math.Min(ax, Math.Min(bx, cx)))), x1 = Math.Min(size - 1, (int)Math.Ceiling(Math.Max(ax, Math.Max(bx, cx))));
                int y0 = Math.Max(0, (int)Math.Floor(Math.Min(ay, Math.Min(by, cy)))), y1 = Math.Min(size - 1, (int)Math.Ceiling(Math.Max(ay, Math.Max(by, cy))));
                float area = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay);
                if (Math.Abs(area) < 1e-8f || x1 - x0 > size / 2 || y1 - y0 > size / 2) continue;
                bool none = (BareTri != null && BareTri[k / 3]) || (Fur[a] <= 0f && Fur[b] <= 0f && Fur[c] <= 0f);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = x + 0.5f, py = y + 0.5f;
                        float w0 = ((bx - px) * (cy - py) - (cx - px) * (by - py)) / area;
                        float w1 = ((cx - px) * (ay - py) - (ax - px) * (cy - py)) / area;
                        float w2 = 1f - w0 - w1;
                        if (w0 < -0.01f || w1 < -0.01f || w2 < -0.01f) continue;
                        float v = none ? 0f : Tufts(w0 * Fur[a] + w1 * Fur[b] + w2 * Fur[c],
                            w0 * X[a] + w1 * X[b] + w2 * X[c], w0 * Y[a] + w1 * Y[b] + w2 * Y[c], w0 * Z[a] + w1 * Z[b] + w2 * Z[c], Length);
                        int i = y * size + x;
                        if (buf[i] < 0f || (pass == 0 && v < buf[i])) buf[i] = v;      // where parts share texture, bare wins
                    }
            }
            for (int grow = 0; grow < size / 128; grow++) Grow(buf, size);
            for (int i = 0; i < buf.Length; i++) if (buf[i] < 0f) buf[i] = 0f;
            return buf;
        }

        private static void Grow(float[] buf, int size)
        {
            var copy = (float[])buf.Clone();
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    if (copy[y * size + x] >= 0f) continue;
                    float sum = 0f; int n = 0;
                    for (int yy = Math.Max(0, y - 1); yy <= Math.Min(size - 1, y + 1); yy++)
                        for (int xx = Math.Max(0, x - 1); xx <= Math.Min(size - 1, x + 1); xx++)
                        {
                            float c = copy[yy * size + xx];
                            if (c >= 0f) { sum += c; n++; }
                        }
                    if (n > 0) buf[y * size + x] = sum / n;
                }
        }

        // ------------------------------------------------------------------ the skin as one surface

        private void Weld()
        {
            // the same point can be there several times (texture seams, hard edges)
            float cell = Length * 1e-4f;
            var map = new Dictionary<long, int>(_n);
            _weld = new int[_n];
            for (int i = 0; i < _n; i++)
            {
                long key = ((long)Math.Round(X[i] / cell) & 0x1FFFFF) | (((long)Math.Round(Y[i] / cell) & 0x1FFFFF) << 21)
                         | (((long)Math.Round(Z[i] / cell) & 0x1FFFFF) << 42);
                int p;
                if (!map.TryGetValue(key, out p)) map[key] = p = map.Count;
                _weld[i] = p;
            }
            _points = map.Count;
        }

        /// <summary>Parts that aren't joined to the body and are small: claws, teeth, eyes, quill cards.</summary>
        private bool[] LooseParts()
        {
            var root = new int[_points];
            for (int p = 0; p < _points; p++) root[p] = p;
            for (int k = 0; k + 2 < Tris.Length; k += 3)
            {
                int a = Find(root, _weld[Tris[k]]);
                root[Find(root, _weld[Tris[k + 1]])] = a;
                root[Find(root, _weld[Tris[k + 2]])] = a;
            }
            var area = new float[_points];
            float all = 0;
            for (int k = 0; k + 2 < Tris.Length; k += 3)
            {
                int a = Tris[k], b = Tris[k + 1], c = Tris[k + 2];
                float ux = X[b] - X[a], uy = Y[b] - Y[a], uz = Z[b] - Z[a], vx = X[c] - X[a], vy = Y[c] - Y[a], vz = Z[c] - Z[a];
                float s = 0.5f * (float)Math.Sqrt(Sq(uy * vz - uz * vy) + Sq(uz * vx - ux * vz) + Sq(ux * vy - uy * vx));
                area[Find(root, _weld[a])] += s;
                all += s;
            }
            var loose = new bool[_points];
            for (int p = 0; p < _points; p++) if (area[Find(root, p)] < all * 0.02f) { loose[p] = true; Loose++; }
            return loose;
        }

        /// <summary>The texture parts that reach the top of the back, and the tail's.</summary>
        private bool[] Shell(int[] near, float top, float height)
        {
            var root = new int[_n];
            for (int i = 0; i < _n; i++) root[i] = i;
            for (int k = 0; k + 2 < Tris.Length; k += 3)
            {
                int a = Find(root, Tris[k]);
                root[Find(root, Tris[k + 1])] = a;
                root[Find(root, Tris[k + 2])] = a;
            }
            var all = new int[_n]; var tail = new int[_n]; var high = new float[_n];
            for (int i = 0; i < _n; i++) high[i] = float.MinValue;
            for (int i = 0; i < _n; i++)
            {
                int r = Find(root, i);
                all[r]++;
                if (TailBone[near[i]]) tail[r]++;
                high[r] = Math.Max(high[r], Y[i]);
            }
            var shell = new bool[_n];
            for (int i = 0; i < _n; i++) { int r = Find(root, i); shell[i] = high[r] > top - height * 0.1f || tail[r] * 2 > all[r]; }
            return shell;
        }

        /// <summary>Small spines and knobs: they stick out of the skin around them, which faces another way. Long fur on them turns into flat shards.</summary>
        private bool[] Bumps(int[] near)
        {
            var limb = new bool[_points];
            for (int i = 0; i < _n; i++) if (LimbBone[near[i]]) limb[_weld[i]] = true;
            var px = PerPoint(X); var py = PerPoint(Y); var pz = PerPoint(Z);
            var nx = PerPoint(NX); var ny = PerPoint(NY); var nz = PerPoint(NZ);
            var sx = Relax(px, 10); var sy = Relax(py, 10); var sz = Relax(pz, 10);
            var mx = Relax(nx, 10); var my = Relax(ny, 10); var mz = Relax(nz, 10);
            var bump = new bool[_points];
            for (int p = 0; p < _points; p++)
            {
                float m = (float)Math.Sqrt(Sq(mx[p]) + Sq(my[p]) + Sq(mz[p])), n = (float)Math.Sqrt(Sq(nx[p]) + Sq(ny[p]) + Sq(nz[p]));
                if (m < 1e-4f || n < 1e-4f || limb[p]) continue;
                float outwards = ((px[p] - sx[p]) * mx[p] + (py[p] - sy[p]) * my[p] + (pz[p] - sz[p]) * mz[p]) / m;
                // the size of the mesh here: the spines are modelled finely, the smooth body isn't
                float edge = 0f, turned = (nx[p] * mx[p] + ny[p] * my[p] + nz[p] * mz[p]) / (m * n); int c = 0;
                for (int k = _start[p]; k < _start[p + 1]; k++)
                {
                    int q = _next[k];
                    edge += (float)Math.Sqrt(Sq(px[p] - px[q]) + Sq(py[p] - py[q]) + Sq(pz[p] - pz[q])); c++;
                    turned = Math.Min(turned, (nx[q] * mx[p] + ny[q] * my[p] + nz[q] * mz[p]) / m);
                }
                edge /= Math.Max(1, c);
                if (edge < Length * 0.006f && turned < 0.75f && outwards > Length * 0.0012f && outwards > edge * 0.6f) bump[p] = true;
            }
            var wide = (bool[])bump.Clone();        // and the skin right around them
            for (int p = 0; p < _points; p++)
                if (bump[p]) { Sticking++; for (int k = _start[p]; k < _start[p + 1]; k++) wide[_next[k]] = true; }
            return wide;
        }

        /// <summary>How thick the animal is under each point: straight in along the skin's normal, until the skin on the other side.</summary>
        private float[] Thickness()
        {
            float cell = Length * 0.015f;
            float x0 = Min(X), y0 = Min(Y), z0 = Min(Z);
            var grid = new Dictionary<int, List<int>>();
            for (int k = 0; k + 2 < Tris.Length; k += 3)
            {
                int a = Tris[k], b = Tris[k + 1], c = Tris[k + 2];
                int ax = Cell(Math.Min(X[a], Math.Min(X[b], X[c])) - x0, cell), bx = Cell(Math.Max(X[a], Math.Max(X[b], X[c])) - x0, cell);
                int ay = Cell(Math.Min(Y[a], Math.Min(Y[b], Y[c])) - y0, cell), by = Cell(Math.Max(Y[a], Math.Max(Y[b], Y[c])) - y0, cell);
                int az = Cell(Math.Min(Z[a], Math.Min(Z[b], Z[c])) - z0, cell), bz = Cell(Math.Max(Z[a], Math.Max(Z[b], Z[c])) - z0, cell);
                for (int x = ax; x <= bx; x++) for (int y = ay; y <= by; y++) for (int z = az; z <= bz; z++)
                {
                    int key = x | (y << 10) | (z << 20);
                    List<int> l;
                    if (!grid.TryGetValue(key, out l)) grid[key] = l = new List<int>();
                    l.Add(k);
                }
            }
            var r = new float[_n];
            float far = Length * 0.3f, skip = Length * 0.0005f;
            for (int i = 0; i < _n; i++)
            {
                float dx = -NX[i], dy = -NY[i], dz = -NZ[i], best = far;
                int last = -1;
                for (float t = 0f; t < best + cell; t += cell * 0.5f)
                {
                    float px = X[i] + dx * t - x0, py = Y[i] + dy * t - y0, pz = Z[i] + dz * t - z0;
                    if (px < 0f || py < 0f || pz < 0f) break;
                    int key = Cell(px, cell) | (Cell(py, cell) << 10) | (Cell(pz, cell) << 20);
                    if (key == last) continue;
                    last = key;
                    List<int> l;
                    if (!grid.TryGetValue(key, out l)) continue;
                    foreach (int k in l)
                    {
                        float h = Hit(i, dx, dy, dz, Tris[k], Tris[k + 1], Tris[k + 2]);
                        if (h > skip && h < best) best = h;
                    }
                }
                r[i] = best;
            }
            return r;
        }

        private static int Cell(float v, float cell) { return Math.Min(1023, (int)(v / cell)); }

        /// <summary>Where the line from point i meets a triangle that faces away from it, or -1.</summary>
        private float Hit(int i, float dx, float dy, float dz, int a, int b, int c)
        {
            if (NX[a] * dx + NY[a] * dy + NZ[a] * dz <= 0f) return -1f;
            float ux = X[b] - X[a], uy = Y[b] - Y[a], uz = Z[b] - Z[a], vx = X[c] - X[a], vy = Y[c] - Y[a], vz = Z[c] - Z[a];
            float px = dy * vz - dz * vy, py = dz * vx - dx * vz, pz = dx * vy - dy * vx;
            float det = ux * px + uy * py + uz * pz;
            if (Math.Abs(det) < 1e-14f) return -1f;
            float tx = X[i] - X[a], ty = Y[i] - Y[a], tz = Z[i] - Z[a];
            float u = (tx * px + ty * py + tz * pz) / det;
            if (u < 0f || u > 1f) return -1f;
            float qx = ty * uz - tz * uy, qy = tz * ux - tx * uz, qz = tx * uy - ty * ux;
            float w = (dx * qx + dy * qy + dz * qz) / det;
            if (w < 0f || u + w > 1f) return -1f;
            return (vx * qx + vy * qy + vz * qz) / det;
        }

        private static int Find(int[] root, int p)
        {
            while (root[p] != p) { root[p] = root[root[p]]; p = root[p]; }
            return p;
        }

        private int[] _start, _next;   // neighbours of each point

        private void Neighbours()
        {
            if (_start != null) return;
            var count = new int[_points + 1];
            for (int k = 0; k + 2 < Tris.Length; k += 3)
                for (int e = 0; e < 3; e++) { count[_weld[Tris[k + e]]] += 1; count[_weld[Tris[k + (e + 1) % 3]]] += 1; }
            _start = new int[_points + 1];
            for (int p = 0; p < _points; p++) _start[p + 1] = _start[p] + count[p];
            _next = new int[_start[_points]];
            var at = (int[])_start.Clone();
            for (int k = 0; k + 2 < Tris.Length; k += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = _weld[Tris[k + e]], b = _weld[Tris[k + (e + 1) % 3]];
                    _next[at[a]++] = b; _next[at[b]++] = a;
                }
        }

        private float[] _px, _py, _pz;

        /// <summary>Distance along the skin to the nearest bare point.</summary>
        private float[] DistanceFrom(bool[] bare)
        {
            Neighbours();
            _px = PerPoint(X); _py = PerPoint(Y); _pz = PerPoint(Z);
            var d = new float[_points];
            var queue = new Queue<int>();
            var waiting = new bool[_points];
            for (int p = 0; p < _points; p++)
            {
                d[p] = bare[p] ? 0f : float.MaxValue;
                if (bare[p]) { queue.Enqueue(p); waiting[p] = true; }
            }
            while (queue.Count > 0)
            {
                int p = queue.Dequeue();
                waiting[p] = false;
                for (int k = _start[p]; k < _start[p + 1]; k++)
                {
                    int q = _next[k];
                    float s = d[p] + (float)Math.Sqrt(Sq(_px[p] - _px[q]) + Sq(_py[p] - _py[q]) + Sq(_pz[p] - _pz[q]));
                    if (s >= d[q] - 1e-6f) continue;
                    d[q] = s;
                    if (!waiting[q]) { waiting[q] = true; queue.Enqueue(q); }
                }
            }
            return d;
        }

        private float[] PerPoint(float[] v)
        {
            var r = new float[_points]; var c = new int[_points];
            for (int i = 0; i < _n; i++) { r[_weld[i]] += v[i]; c[_weld[i]]++; }
            for (int p = 0; p < _points; p++) r[p] /= Math.Max(1, c[p]);
            return r;
        }

        private float[] Relax(float[] v, int rounds)
        {
            Neighbours();
            for (int n = 0; n < rounds; n++)
            {
                var r = new float[_points];
                for (int p = 0; p < _points; p++)
                {
                    float s = v[p]; int c = 1;
                    for (int k = _start[p]; k < _start[p + 1]; k++) { s += v[_next[k]]; c++; }
                    r[p] = s / c;
                }
                v = r;
            }
            return v;
        }

        // ------------------------------------------------------------------ small maths

        private float ToSegment(int i, int a, int b, out float over)
        {
            float dx = BX[b] - BX[a], dy = BY[b] - BY[a], dz = BZ[b] - BZ[a];
            float l = dx * dx + dy * dy + dz * dz;
            float t = l < 1e-10f ? 0f : Clamp01(((X[i] - BX[a]) * dx + (Y[i] - BY[a]) * dy + (Z[i] - BZ[a]) * dz) / l);
            over = Y[i] - BY[a] - t * dy;
            float x = X[i] - BX[a] - t * dx, z = Z[i] - BZ[a] - t * dz, d = x * x + over * over + z * z;
            // skin faces away from its own bone: a hand held against the chest isn't the chest's bone
            return x * NX[i] + over * NY[i] + z * NZ[i] < 0f ? d * 9f : d;
        }

        private static float Sq(float v) { return v * v; }
        private static float Clamp01(float v) { return v < 0f ? 0f : v > 1f ? 1f : v; }
        private static float Smooth(float a, float b, float v) { float t = Clamp01((v - a) / (b - a)); return t * t * (3f - 2f * t); }
        private static float Min(float[] v) { float m = float.MaxValue; foreach (var f in v) if (f < m) m = f; return m; }
        private static float Max(float[] v) { float m = float.MinValue; foreach (var f in v) if (f > m) m = f; return m; }

        private static float Noise(float x, float y, float z)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y), zi = (int)Math.Floor(z);
            float fx = x - xi, fy = y - yi, fz = z - zi;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy); fz = fz * fz * (3f - 2f * fz);
            float a = Mix(Mix(Rnd(xi, yi, zi), Rnd(xi + 1, yi, zi), fx), Mix(Rnd(xi, yi + 1, zi), Rnd(xi + 1, yi + 1, zi), fx), fy);
            float b = Mix(Mix(Rnd(xi, yi, zi + 1), Rnd(xi + 1, yi, zi + 1), fx), Mix(Rnd(xi, yi + 1, zi + 1), Rnd(xi + 1, yi + 1, zi + 1), fx), fy);
            return Mix(a, b, fz);
        }

        private static float Mix(float a, float b, float t) { return a + (b - a) * t; }

        private static float Rnd(int x, int y, int z)
        {
            unchecked
            {
                uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)z * 2147483647u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }
    }
}
