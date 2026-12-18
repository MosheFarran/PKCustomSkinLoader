using PrehistoricKingdom;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace PKSkinLoader
{
    /// <summary>
    /// Fur maps for winter fuzz on normally bald species, made from the skeleton: fuzz grows on the body, neck, tail and
    /// upper legs; the head (eyes, horns, beak, mouth), hands and feet (claws, toes) stay bare. Also bare: whatever the game
    /// leaves untinted (mouth, claws, teeth) and the eyes. Artists can override it with UserData/PKSkinLoader/WinterFuzz/&lt;Species&gt;.png.
    /// </summary>
    internal static class ColdFuzz
    {
        private const int Size = 512;
        private static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();

        // Bones whose skin stays bare: names starting with these (head, eyes, ears, mouth, hands, feet)...
        private static readonly string[] BareStart = { "head", "jaw", "tongue", "orbit", "eye", "ear", "nose", "mouth", "food", "palm", "hand", "foot", "heel", "claw", "horn", "beak" };
        // ...or ending with these (toes, fingers, lips).
        private static readonly string[] BareEnd = { "toe", "finger", "lip" };

        public static void Forget() { Cache.Clear(); Mixed.Clear(); Sparse.Clear(); Stepped.Clear(); }

        private static readonly Dictionary<string, Texture2D> Mixed = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, bool> Sparse = new Dictionary<string, bool>();
        private static readonly Dictionary<string, int> _maxOwn = new Dictionary<string, int>();

        /// <summary>Reads a fur mask as it is (linear), or null.</summary>
        internal static Color32[] ReadLinear(Texture src, int w, int h)
        {
            if (src == null) return null;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var prev = RenderTexture.active;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            try
            {
                Graphics.Blit(src, rt);
                RenderTexture.active = rt;
                t.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                t.Apply(false, false);
                return t.GetPixels32();
            }
            catch { return null; }
            finally { RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt); UnityEngine.Object.Destroy(t); }
        }

        /// <summary>
        /// For furry species whose own coat covers only a little (Sinotherium, Paraceratherium): their own mask plus winter
        /// fuzz where they have none, at one of 4 strengths. Null if the species is properly furry already (nothing to add).
        /// </summary>
        private static readonly Dictionary<string, Texture2D> Stepped = new Dictionary<string, Texture2D>();

        /// <summary>A fur map at one of 4 strengths (grows in as it gets colder).</summary>
        public static Texture2D Steps(Texture src, float amount)
        {
            if (src == null || amount <= 0) return null;
            int level = Mathf.Clamp(Mathf.CeilToInt(amount * 4f), 1, 4);
            string key = src.name + "|" + level;
            Texture2D t;
            if (Stepped.TryGetValue(key, out t)) return t;
            t = null;
            var o = ReadLinear(src, Size, Size);
            if (o != null)
            {
                var px = new Color32[o.Length];
                for (int i = 0; i < px.Length; i++) px[i] = new Color32((byte)(o[i].r * level / 4), 255, 255, 255);
                t = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true) { name = "PKSkin winter coat " + src.name + " " + level };
                t.SetPixels32(px);
                t.Apply(true, true);
                if (level == 4) SkinModBase.Log.Msg("[Fur] Scaly skins grow the coat of '" + src.name + "' in the cold.");
            }
            Stepped[key] = t;
            return t;
        }

        public static Texture2D Mixed4(Texture own, Texture2D fuzz, float amount)
        {
            if (own == null || fuzz == null || amount <= 0) return null;
            int level = Mathf.Clamp(Mathf.CeilToInt(amount * 4f), 1, 4);
            string key = own.name + "|" + fuzz.name + "|" + level;
            Texture2D t;
            if (Mixed.TryGetValue(key, out t)) return t;
            t = null;
            try
            {
                var o = ReadLinear(own, Size, Size);
                var f = ReadLinear(fuzz, Size, Size);
                if (o != null && f != null)
                {
                    bool sparse;
                    string sk = own.name + "|" + fuzz.name;
                    if (!Sparse.TryGetValue(sk, out sparse))
                    {
                        int want = 0, have = 0, maxO = 0;
                        for (int i = 0; i < o.Length; i++) if (o[i].r > maxO) maxO = o[i].r;
                        int thr = Mathf.Max(2, maxO / 4);
                        for (int i = 0; i < f.Length; i++) if (f[i].r > 10) { want++; if (o[i].r >= thr) have++; }
                        _maxOwn[sk] = maxO;
                        sparse = maxO >= 2 && want > 0 && have < want * 0.6f;
                        Sparse[sk] = sparse;
                        SkinModBase.Log.Msg("[Fur] '" + own.name + "' covers " + (want > 0 ? have * 100 / want : 0) + "% of the body - "
                            + (sparse ? "winter fuzz fills the rest." : "already furry, only the length changes."));
                    }
                    if (sparse)
                    {
                        var px = new Color32[o.Length];
                        for (int i = 0; i < px.Length; i++)
                        {
                            int add = Mathf.RoundToInt(f[i].r * 0.5f * level / 4f);   // a woolly winter coat
                            px[i] = new Color32((byte)Mathf.Max(o[i].r, add), 255, 255, 255);
                        }
                        t = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true) { name = "PKSkin winter mix " + own.name + " " + level };
                        t.SetPixels32(px);
                        t.Apply(true, true);
                    }
                }
            }
            catch (Exception ex) { SkinModBase.ErrorOnce("mix-" + own.name, "[Fur] Winter coat mix failed: " + ex.Message); }
            Mixed[key] = t;
            return t;
        }

        private static bool Bare(string bone)
        {
            // "MiddleToe.L.001" -> "middletoe", "HandIK.R" -> "hand"
            string n = bone.ToLowerInvariant();
            int dot = n.IndexOf('.'); if (dot > 0) n = n.Substring(0, dot);
            if (n.EndsWith("ik")) n = n.Substring(0, n.Length - 2);
            foreach (var k in BareStart) if (n.StartsWith(k)) return true;
            foreach (var k in BareEnd) if (n.EndsWith(k)) return true;
            return false;
        }

        internal static string Safe(string n)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
            return n;
        }

        /// <summary>Hand-painted maps that come with the mod (Mods/WinterFuzz).</summary>
        public static string ShippedDir { get { return Path.Combine(MelonLoader.Utils.MelonEnvironment.ModsDirectory, "WinterFuzz"); } }

        public static string OverrideDir { get { return Path.Combine(Path.Combine(Path.Combine(Directory.GetCurrentDirectory(), "UserData"), "PKSkinLoader"), "WinterFuzz"); } }

        /// <summary>The fuzz map for this animal (cached per body mesh), or null if it can't be made.</summary>
        public static Texture2D For(IAnimal animal, BaseAnimalData species, AnimalSkinVariationAsset v)
        {
            SkinnedMeshRenderer body = null;
            foreach (var r in SkinApplier.GetAnimalRenderers(animal))
            {
                var s = r as SkinnedMeshRenderer;
                if (s != null && s.sharedMesh != null && (body == null || s.sharedMesh.vertexCount > body.sharedMesh.vertexCount)) body = s;
            }
            if (body == null) return null;
            string key = body.sharedMesh.name;
            Texture2D t;
            if (Cache.TryGetValue(key, out t)) return t;
            t = null;
            try { t = LoadOverride(species) ?? Make(body, v, species); }
            catch (Exception ex) { SkinModBase.ErrorOnce("coldfuzz-" + key, "[Fur] Winter fuzz map for '" + key + "' failed: " + ex.Message); }
            Cache[key] = t;
            return t;
        }

        /// <summary>A black-and-white map painted by the player: UserData/PKSkinLoader/WinterFuzz/&lt;species&gt;.png (white = fuzz).</summary>
        private static Texture2D LoadOverride(BaseAnimalData species)
        {
            if (species == null) return null;
            var files = new List<string>();
            foreach (var d in new[] { OverrideDir, ShippedDir })
                if (Directory.Exists(d)) files.AddRange(Directory.GetFiles(d, "*.png"));   // yours first, then the ones that come with the mod
            foreach (var f in files)
            {
                if (!SkinScanner.FolderMatchesSpecies(Path.GetFileNameWithoutExtension(f), species)) continue;
                var src = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                if (!PngLoad.Into(src, File.ReadAllBytes(f), false)) { UnityEngine.Object.Destroy(src); continue; }
                var px = src.GetPixels32();
                for (int i = 0; i < px.Length; i++)
                {
                    int lum = (px[i].r * 299 + px[i].g * 587 + px[i].b * 114) / 1000;
                    px[i] = new Color32((byte)(lum * TextureStore.FurWhite / 255), 255, 255, 255);
                }
                var t = new Texture2D(src.width, src.height, TextureFormat.RGBA32, true, true) { name = "PKSkin winter fuzz (yours)" };
                t.SetPixels32(px);
                t.Apply(true, true);
                UnityEngine.Object.Destroy(src);
                SkinModBase.Log.Msg("[Fur] Using your winter fuzz map " + Path.GetFileName(f) + " for " + species.name + ".");
                return t;
            }
            return null;
        }

        private static Texture2D Make(SkinnedMeshRenderer body, AnimalSkinVariationAsset v, BaseAnimalData species)
        {
            var bones = body.bones;
            if (bones == null || bones.Length == 0) return null;
            var bonePos = new List<Vector3>(); var boneBare = new List<bool>();
            foreach (var b in bones)
            {
                if (b == null) continue;
                bonePos.Add(b.position); boneBare.Add(Bare(b.name));
            }
            if (!boneBare.Contains(true) || !boneBare.Contains(false)) return null;

            // The whole head: everything past the head joint (looking along the neck), within reach of the head's own
            // bones. Long snouts reach further from the "Head" joint than the last neck bone, so distance alone isn't enough.
            Transform head = bones.FirstOrDefault(b => b != null && b.name.StartsWith("Head", StringComparison.OrdinalIgnoreCase)
                                                        && !b.name.ToLowerInvariant().Contains("ik"));
            Vector3 headPos = Vector3.zero, headDir = Vector3.zero; float headReach = 0, headBack = 0;
            Transform up1 = head != null ? head.parent : null;
            while (up1 != null && head != null && (head.position - up1.position).sqrMagnitude < 1e-4f) up1 = up1.parent;
            if (head != null && up1 != null)
            {
                headPos = head.position;
                headDir = (head.position - up1.position);
                float neckSeg = headDir.magnitude;
                headDir = neckSeg > 1e-4f ? headDir / neckSeg : Vector3.zero;
                foreach (var d in head.GetComponentsInChildren<Transform>(true))
                    headReach = Mathf.Max(headReach, (d.position - headPos).magnitude);
                headReach = Mathf.Max(headReach * 1.6f, neckSeg * 0.5f);
                headBack = Mathf.Min(neckSeg * 0.35f, headReach * 0.25f);   // a little behind the joint too (the back of the skull)
            }

            var mesh = new Mesh();
            float[] val;
            Vector2[] uv;
            int[] tris;
            try
            {
                body.BakeMesh(mesh, true);
                var m = Matrix4x4.TRS(body.transform.position, body.transform.rotation, Vector3.one);
                var vs = mesh.vertices;
                uv = mesh.uv;
                tris = mesh.triangles;
                if (uv == null || uv.Length != vs.Length) return null;
                val = new float[vs.Length];
                BoneWeight[] bw = null;
                try { bw = body.sharedMesh.boneWeights; if (bw != null && bw.Length != vs.Length) bw = null; } catch { bw = null; }
                var headSet = new bool[bones.Length];
                var bareSet = new bool[bones.Length];
                var headTs = head != null ? new HashSet<Transform>(head.GetComponentsInChildren<Transform>(true)) : new HashSet<Transform>();
                for (int b = 0; b < bones.Length; b++)
                {
                    if (bones[b] == null) continue;
                    headSet[b] = headTs.Contains(bones[b]);
                    bareSet[b] = Bare(bones[b].name);
                }
                var wp = new Vector3[vs.Length];
                var nearest = new int[vs.Length];
                var reach = new float[vs.Length];
                float minY = float.MaxValue, maxY = float.MinValue;
                for (int i = 0; i < vs.Length; i++)
                {
                    wp[i] = m.MultiplyPoint3x4(vs[i]);
                    if (wp[i].y < minY) minY = wp[i].y;
                    if (wp[i].y > maxY) maxY = wp[i].y;
                }
                float height = Mathf.Max(0.01f, maxY - minY);
                for (int i = 0; i < vs.Length; i++)
                {
                    var p = wp[i];
                    float dBare = float.MaxValue, dFur = float.MaxValue, dMin = float.MaxValue; int jMin = 0;
                    for (int j = 0; j < bonePos.Count; j++)
                    {
                        float d = (p - bonePos[j]).sqrMagnitude;
                        if (boneBare[j]) { if (d < dBare) dBare = d; } else if (d < dFur) dFur = d;
                        if (d < dMin) { dMin = d; jMin = j; }
                    }
                    nearest[i] = jMin; reach[i] = Mathf.Sqrt(dMin);
                    dBare = Mathf.Sqrt(dBare); dFur = Mathf.Sqrt(dFur);
                    float tt = dBare / Mathf.Max(1e-5f, dBare + dFur);          // 0 = at a bare bone, 1 = at a furry one
                    val[i] = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.6f, tt));
                    if (headDir != Vector3.zero)
                    {
                        var rel = p - headPos;
                        float along = Vector3.Dot(rel, headDir);
                        if (rel.magnitude < headReach)
                            val[i] *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-headBack * 1.6f, -headBack * 0.4f, along));
                    }
                    // Skin that moves with the head (snout, beak, jaw, eyes, horns) or with bare bones stays bare - from the
                    // mesh's own skin weights, the most reliable signal there is.
                    if (bw != null && i < bw.Length)
                    {
                        var w = bw[i];
                        float hw = W(headSet, w.boneIndex0, w.weight0) + W(headSet, w.boneIndex1, w.weight1)
                                 + W(headSet, w.boneIndex2, w.weight2) + W(headSet, w.boneIndex3, w.weight3);
                        float bwt = W(bareSet, w.boneIndex0, w.weight0) + W(bareSet, w.boneIndex1, w.weight1)
                                  + W(bareSet, w.boneIndex2, w.weight2) + W(bareSet, w.boneIndex3, w.weight3);
                        val[i] *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.35f, hw));
                        val[i] *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.65f, bwt));
                    }
                    // Feet stay bare even when the rig has no foot/toe bones (sauropods: Leg.002-004): the lowest part.
                    float up = (p.y - minY) / height;
                    val[i] *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.07f, 0.14f, up));
                }
                // Things that stick far out of the body - quills, spikes, plates, sail tips, frills - stay bare: skin much further
                // from its nearest bone than the rest of the skin around that bone.
                var perBone = new Dictionary<int, List<float>>();
                for (int i = 0; i < vs.Length; i++)
                {
                    List<float> l;
                    if (!perBone.TryGetValue(nearest[i], out l)) perBone[nearest[i]] = l = new List<float>();
                    l.Add(reach[i]);
                }
                var median = new Dictionary<int, float>();
                foreach (var kv in perBone) { kv.Value.Sort(); median[kv.Key] = kv.Value[kv.Value.Count / 2]; }
                int sticking = 0;
                for (int i = 0; i < vs.Length; i++)
                {
                    float med = median[nearest[i]];
                    if (med <= 1e-5f) continue;
                    float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.7f, 2.3f, reach[i] / med));
                    if (k > 0.5f) sticking++;
                    val[i] *= 1f - k;
                }
                if (sticking > 0) SkinModBase.Log.Msg("[Fur] " + (species != null ? species.name : "") + ": " + sticking + " points sticking out (quills, spikes, plates) kept bare.");
            }
            finally { UnityEngine.Object.Destroy(mesh); }

            // Paint the triangles into the texture (UV space).
            var buf = new float[Size * Size];
            for (int i = 0; i < buf.Length; i++) buf[i] = -1f;
            Color32[] difA = v != null && v.adultDiffuseMap != null ? TextureStore.ReadBase(v.adultDiffuseMap, Size, Size, "fur", "diffuse") : null;
            int cards = 0;
            for (int k = 0; k + 2 < tris.Length; k += 3)
            {
                float va = val[tris[k]], vb = val[tris[k + 1]], vc = val[tris[k + 2]];
                if (difA != null && HasCutout(difA, uv[tris[k]], uv[tris[k + 1]], uv[tris[k + 2]])) { va = vb = vc = 0; cards++; }
                Raster(buf, uv[tris[k]], uv[tris[k + 1]], uv[tris[k + 2]], va, vb, vc);
            }
            if (cards > 0) SkinModBase.Log.Msg("[Fur] " + (species != null ? species.name : "") + ": " + cards + " see-through triangles (quills, feather cards) kept bare.");
            for (int pass = 0; pass < 4; pass++) Dilate(buf);   // no seams at the UV island edges
            for (int i = 0; i < buf.Length; i++) if (buf[i] < 0) buf[i] = 0;

            // Also bare: untinted parts (mouth, claws, teeth) and the eyes, like the whole-body coat.
            Color32[] pat = v != null && v.adultPatternMap != null ? TextureStore.ReadBase(v.adultPatternMap, Size, Size, "fur", "pattern") : null;
            Color32[] extra = v != null && v.adultExtraMap != null ? TextureStore.ReadBase(v.adultExtraMap, Size, Size, "fur", "extra map") : null;
            for (int i = 0; i < buf.Length; i++)
                if ((pat != null && pat[i].r < 12) || (extra != null && extra[i].r > 240)) buf[i] = 0;

            // And see-through parts of the skin: quills, bristles and frills made of cut-out cards (diffuse alpha), grown a little.
            Color32[] dif = v != null && v.adultDiffuseMap != null ? TextureStore.ReadBase(v.adultDiffuseMap, Size, Size, "fur", "diffuse") : null;
            if (dif != null)
            {
                var cut = new bool[buf.Length];
                for (int i = 0; i < buf.Length; i++) cut[i] = dif[i].a < 128;
                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                    {
                        bool c = false;
                        for (int dy = -3; dy <= 3 && !c; dy++)
                            for (int dx = -3; dx <= 3; dx++)
                            {
                                int xx = x + dx, yy = y + dy;
                                if (xx >= 0 && yy >= 0 && xx < Size && yy < Size && cut[yy * Size + xx]) { c = true; break; }
                            }
                        if (c) buf[y * Size + x] = 0;
                    }
            }

            // The species' own baby fuzz map, painted by the devs, already leaves spikes, plates and osteoderms bare:
            // where it says bare, stay bare too (if it covers a fair part of the body).
            try
            {
                var baby = FurStore.Baby(v);
                var bp = baby != null ? ReadLinear(baby, Size, Size) : null;
                if (bp != null)
                {
                    int maxB = 0;
                    for (int i = 0; i < bp.Length; i++) if (bp[i].r > maxB) maxB = bp[i].r;
                    int want = 0, have = 0;
                    for (int i = 0; i < buf.Length; i++) if (buf[i] > 0.5f) { want++; if (bp[i].r > maxB / 4) have++; }
                    if (maxB >= 2 && want > 0 && have > want * 0.4f)
                    {
                        for (int i = 0; i < buf.Length; i++) buf[i] = Mathf.Min(buf[i], Mathf.Clamp01(bp[i].r / (maxB * 0.5f)));
                        SkinModBase.Log.Msg("[Fur] " + (species != null ? species.name : "") + ": using the baby fuzz map to keep spikes and plates bare.");
                    }
                }
            }
            catch { }

            var px = new Color32[Size * Size];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(buf[i]) * TextureStore.FurWhite), 255, 255, 255);
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true) { name = "PKSkin winter fuzz " + body.sharedMesh.name };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            Save(buf, v, species, body.sharedMesh.name);
            return tex;
        }

        /// <summary>True if the triangle covers see-through pixels of the diffuse (a quill or feather card).</summary>
        private static bool HasCutout(Color32[] dif, Vector2 a, Vector2 b, Vector2 c)
        {
            a *= Size; b *= Size; c *= Size;
            int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))));
            int maxX = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
            int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))));
            int maxY = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
            if (maxX - minX > Size / 2 || maxY - minY > Size / 2) return false;
            float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
            if (Mathf.Abs(area) < 1e-8f) return false;
            for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float w0 = ((b.x - px) * (c.y - py) - (c.x - px) * (b.y - py)) / area;
                    float w1 = ((c.x - px) * (a.y - py) - (a.x - px) * (c.y - py)) / area;
                    if (w0 < 0 || w1 < 0 || 1 - w0 - w1 < 0) continue;
                    if (dif[y * Size + x].a < 128) return true;
                }
            return false;
        }

        private static float W(bool[] set, int idx, float w) { return idx >= 0 && idx < set.Length && set[idx] ? w : 0f; }

        private static void Raster(float[] buf, Vector2 a, Vector2 b, Vector2 c, float va, float vb, float vc)
        {
            a *= Size; b *= Size; c *= Size;
            int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))));
            int maxX = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
            int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))));
            int maxY = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
            float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
            if (Mathf.Abs(area) < 1e-8f || maxX - minX > Size / 2 || maxY - minY > Size / 2) return;
            for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float w0 = ((b.x - px) * (c.y - py) - (c.x - px) * (b.y - py)) / area;
                    float w1 = ((c.x - px) * (a.y - py) - (a.x - px) * (c.y - py)) / area;
                    float w2 = 1f - w0 - w1;
                    if (w0 < -0.01f || w1 < -0.01f || w2 < -0.01f) continue;
                    float val = w0 * va + w1 * vb + w2 * vc;
                    int i = y * Size + x;
                    if (buf[i] < 0 || val < buf[i]) buf[i] = val;   // where islands overlap, bare wins
                }
        }

        private static void Dilate(float[] buf)
        {
            var copy = (float[])buf.Clone();
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    int i = y * Size + x;
                    if (copy[i] >= 0) continue;
                    float sum = 0; int n = 0;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int xx = x + dx, yy = y + dy;
                            if (xx < 0 || yy < 0 || xx >= Size || yy >= Size) continue;
                            float c = copy[yy * Size + xx];
                            if (c >= 0) { sum += c; n++; }
                        }
                    if (n > 0) buf[i] = sum / n;
                }
        }

        /// <summary>Saves the map (white = fuzz) and a guide on the skin to Dump/GeneratedFur, to check or touch up.</summary>
        private static void Save(float[] buf, AnimalSkinVariationAsset v, BaseAnimalData species, string meshName)
        {
            try
            {
                string dir = Path.Combine(SkinDumper.DumpDir, "GeneratedFur");
                Directory.CreateDirectory(dir);
                string name = Safe(species != null ? species.name : meshName);
                Color32[] diff = v != null && v.adultDiffuseMap != null ? TextureStore.ReadBase(v.adultDiffuseMap, Size, Size, "fur", "diffuse") : null;
                var bw = new Color32[Size * Size];
                var guide = new Color32[Size * Size];
                for (int i = 0; i < bw.Length; i++)
                {
                    byte g = (byte)Mathf.RoundToInt(Mathf.Clamp01(buf[i]) * 255);
                    bw[i] = new Color32(g, g, g, 255);
                    var d = diff != null ? diff[i] : new Color32(128, 128, 128, 255);
                    float f = Mathf.Clamp01(buf[i]);
                    guide[i] = new Color32((byte)Mathf.Lerp(d.r / 3 + 120, d.r, f), (byte)Mathf.Lerp(d.g / 3, d.g, f), (byte)Mathf.Lerp(d.b / 3, d.b, f), 255);
                }
                var tmp = new Texture2D(Size, Size, TextureFormat.RGBA32, false, false);
                tmp.SetPixels32(bw); tmp.Apply(false);
                File.WriteAllBytes(Path.Combine(dir, name + "_winterfuzz.png"), ImageConversion.EncodeToPNG(tmp));
                tmp.SetPixels32(guide); tmp.Apply(false);
                File.WriteAllBytes(Path.Combine(dir, name + "_winterfuzz_guide.png"), ImageConversion.EncodeToPNG(tmp));
                UnityEngine.Object.Destroy(tmp);
                SkinModBase.Log.Msg("[Fur] Winter fuzz map for " + name + " saved to Dump/GeneratedFur (" + name + "_winterfuzz.png). "
                    + "To change it, paint it (white = fuzz) and save it as UserData/PKSkinLoader/WinterFuzz/" + name + ".png.");
            }
            catch (Exception ex) { SkinModBase.Log.Warning("[Fur] Could not save the winter fuzz map: " + ex.Message); }
        }
    }
}
