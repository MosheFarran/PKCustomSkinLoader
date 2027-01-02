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
        private const int MapSize = 1024;   // the generated coats: fine enough for tufts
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
                        for (int i = 0; i < f.Length; i++) if (f[i].r > 4) { want++; if (o[i].r >= thr) have++; }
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
                            int add = Mathf.RoundToInt(f[i].r * 0.8f * level / 4f);   // a woolly winter coat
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

        private static bool Helper(string bone)
        {
            int dot = bone.IndexOf('.');
            string n = dot > 0 ? bone.Substring(0, dot) : bone;
            return n.EndsWith("IK", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Food", StringComparison.OrdinalIgnoreCase);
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

        // Bones of the legs and arms, and of the tail (for armour).
        private static readonly string[] LimbStart = { "femur", "thigh", "calve", "leg", "shoulder", "arm", "forearm", "palm", "hand", "foot", "heel" };

        private static bool Starts(string bone, string[] with)
        {
            foreach (var k in with) if (bone.StartsWith(k, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Armoured species: skin on the back that faces up more than this stays bare. Shell = the whole shell, down to its edge.</summary>
        private static bool Armoured(BaseAnimalData species, out float up, out bool shell)
        {
            up = 2f; shell = false;
            string n = species != null ? species.name : "";
            if (Starts(n, new[] { "Peltephilus", "Sahonachelys" })) { up = -0.35f; shell = true; return true; }
            if (Starts(n, new[] { "Deinosuchus", "Simosuchus" })) { up = 0.35f; return true; }
            if (Starts(n, new[] { "Ankylosaurus", "Scelidosaurus" })) { up = 0.1f; return true; }
            return false;
        }

        private const string PaintedName = "PKSkin winter fuzz (yours)";
        private const string ExactName = "PKSkin winter fuzz (as baby) ";
        private const string BabyKind = "(baby) ";      // made from the species' baby fuzz map
        private static readonly Dictionary<string, Texture2D> LikeBaby = new Dictionary<string, Texture2D>();

        /// <summary>A coat this mod worked out itself (not a painted map).</summary>
        public static bool IsAutomatic(Texture t)
        {
            return t != null && t.name.StartsWith("PKSkin winter fuzz", StringComparison.Ordinal) && t.name != PaintedName;
        }

        /// <summary>Droop for added fur when none is set: painted maps as before, automatic coats lie closer to the body.</summary>
        public static Vector4 DefaultDroop(Texture t)
        {
            return IsAutomatic(t) ? new Vector4(0f, -1f, 1.5f, 0f) : new Vector4(0f, -0.5f, 1f, 0f);
        }

        private static readonly Dictionary<string, float> OwnFur = new Dictionary<string, float>();

        /// <summary>
        /// How much to scale the length for an automatic coat. The game's fur length doesn't follow the animal's size, so a small
        /// animal would turn into a pom-pom. Made from the baby fuzz: as long as the Baby fuzz choice. Species with fur of their own: as long as that fur. Others: by body length.
        /// </summary>
        public static float LengthScale(Renderer r, Texture coat, bool ownSettings)
        {
            if (coat != null && coat.name.StartsWith(ExactName, StringComparison.Ordinal)) return 1f;
            if (ownSettings)
            {
                int id = TexSlots.PropId(TexSlots.Fur);
                var mat = r.sharedMaterial;
                var own = mat != null && mat.HasProperty(id) ? mat.GetTexture(id) : null;
                if (SkinApplier.NoFur(own)) return 1f;
                float f;
                if (OwnFur.TryGetValue(own.name, out f)) return f;
                int max = 0;
                var px = ReadLinear(own, 128, 128);
                if (px != null) for (int i = 0; i < px.Length; i++) if (px[i].r > max) max = px[i].r;
                f = max < 2 ? 1f : Mathf.Clamp(max / (float)TextureStore.FurWhite, 0.2f, 2f);
                OwnFur[own.name] = f;
                return f;
            }
            var s = r as SkinnedMeshRenderer;
            if (s == null || s.sharedMesh == null) return 1f;
            var size = s.sharedMesh.bounds.size;
            return 0.6f * ClimateCoats.SizeScale(Mathf.Max(size.x, Mathf.Max(size.y, size.z)));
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
                var t = new Texture2D(src.width, src.height, TextureFormat.RGBA32, true, true) { name = PaintedName };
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
            // not the helper bones: they float somewhere near the animal
            var bone = bones.Where(b => b != null && !Helper(b.name)).ToList();
            var boneBare = bone.Select(b => Bare(b.name)).ToArray();
            if (!boneBare.Contains(true) || !boneBare.Contains(false)) return null;
            var coat = new CoatMaker
            {
                BX = bone.Select(b => b.position.x).ToArray(),
                BY = bone.Select(b => b.position.y).ToArray(),
                BZ = bone.Select(b => b.position.z).ToArray(),
                BareBone = boneBare,
                LimbBone = bone.Select(b => Starts(b.name, LimbStart) || BareEnd.Any(e => b.name.IndexOf(e, StringComparison.OrdinalIgnoreCase) >= 0)).ToArray(),
                TailBone = bone.Select(b => b.name.StartsWith("Tail", StringComparison.OrdinalIgnoreCase)).ToArray(),
                Parent = bone.Select(b => b.parent != null ? bone.IndexOf(b.parent) : -1).ToArray()
            };
            bool armoured = Armoured(species, out coat.ArmourUp, out coat.WholeShell);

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
                var ns = mesh.normals;
                if (ns == null || ns.Length != vs.Length) { mesh.RecalculateNormals(); ns = mesh.normals; }
                int n = vs.Length;
                coat.X = new float[n]; coat.Y = new float[n]; coat.Z = new float[n];
                coat.NX = new float[n]; coat.NY = new float[n]; coat.NZ = new float[n];
                coat.U = new float[n]; coat.V = new float[n];
                coat.HeadBare = new float[n];
                for (int i = 0; i < n; i++)
                {
                    var p = m.MultiplyPoint3x4(vs[i]);
                    var up = m.MultiplyVector(ns[i]).normalized;
                    coat.X[i] = p.x; coat.Y[i] = p.y; coat.Z[i] = p.z;
                    coat.NX[i] = up.x; coat.NY[i] = up.y; coat.NZ[i] = up.z;
                    coat.U[i] = uv[i].x; coat.V[i] = uv[i].y;
                    float isHead = 0f;
                    if (headDir != Vector3.zero && (p - headPos).magnitude < headReach)
                        isHead = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-headBack * 1.6f, -headBack * 0.4f, Vector3.Dot(p - headPos, headDir)));
                    // Skin that moves with the head (snout, beak, jaw, eyes, horns) or with bare bones stays bare - from the
                    // mesh's own skin weights, when the game lets us read them.
                    if (bw != null)
                    {
                        var w = bw[i];
                        float hw = W(headSet, w.boneIndex0, w.weight0) + W(headSet, w.boneIndex1, w.weight1)
                                 + W(headSet, w.boneIndex2, w.weight2) + W(headSet, w.boneIndex3, w.weight3);
                        float bwt = W(bareSet, w.boneIndex0, w.weight0) + W(bareSet, w.boneIndex1, w.weight1)
                                  + W(bareSet, w.boneIndex2, w.weight2) + W(bareSet, w.boneIndex3, w.weight3);
                        isHead = Mathf.Max(isHead, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.35f, hw)));
                        isHead = Mathf.Max(isHead, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.65f, bwt)));
                    }
                    coat.HeadBare[i] = isHead;
                }
                coat.Tris = tris;
                coat.Run();
                if (coat.Sticking > 0) SkinModBase.Log.Msg("[Fur] " + (species != null ? species.name : "") + ": " + coat.Sticking + " points sticking out (quills, spikes, plates) kept bare.");
            }
            finally { UnityEngine.Object.Destroy(mesh); }

            // See-through triangles (quills, feather cards) stay bare.
            Color32[] dif = v != null && v.adultDiffuseMap != null ? TextureStore.ReadBase(v.adultDiffuseMap, Size, Size, "fur", "diffuse") : null;
            if (dif != null)
            {
                int cards = 0;
                coat.BareTri = new bool[tris.Length / 3];
                for (int k = 0; k + 2 < tris.Length; k += 3)
                    if (HasCutout(dif, uv[tris[k]], uv[tris[k + 1]], uv[tris[k + 2]])) { coat.BareTri[k / 3] = true; cards++; }
                if (cards > 0) SkinModBase.Log.Msg("[Fur] " + (species != null ? species.name : "") + ": " + cards + " see-through triangles (quills, feather cards) kept bare.");
            }
            var buf = coat.Paint(MapSize);

            // The baby fuzz map, painted by the game's artists: where it covers the body, it is the coat (spikes, plates, face and feet
            // are already right in it). Only slightly uneven, so it isn't a flat colour.
            string kind = "";
            float peak = 0f;
            var soft = armoured ? null : BabyCoat(v, buf, out peak, species);
            if (soft != null)
            {
                coat.Fur = coat.Skin;          // grown-ups can have spines the babies don't have: those stay bare
                coat.BareTri = null;
                var uneven = coat.Paint(MapSize);
                for (int i = 0; i < buf.Length; i++) buf[i] = Mathf.Clamp01(soft[i] / peak) * uneven[i];
                kind = BabyKind;
            }
            // See-through parts of the skin stay bare, and without a head bone also untinted parts (mouth, claws, teeth) and the eyes.
            Color32[] pat = headDir == Vector3.zero && soft == null && v != null && v.adultPatternMap != null ? TextureStore.ReadBase(v.adultPatternMap, Size, Size, "fur", "pattern") : null;
            Color32[] extra = headDir == Vector3.zero && soft == null && v != null && v.adultExtraMap != null ? TextureStore.ReadBase(v.adultExtraMap, Size, Size, "fur", "extra map") : null;
            const int step = MapSize / Size;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    int i = y * Size + x;
                    if (dif != null && dif[i].a < 128) Clear(buf, x * step, y * step, 3 * step);
                    else if ((pat != null && pat[i].r < 12) || (extra != null && extra[i].r > 240)) Clear(buf, x * step, y * step, 0);
                }

            var px = new Color32[MapSize * MapSize];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(buf[i]) * TextureStore.FurWhite), 255, 255, 255);
            var tex = new Texture2D(MapSize, MapSize, TextureFormat.RGBA32, true, true) { name = "PKSkin winter fuzz " + kind + body.sharedMesh.name };
            if (soft != null) LikeBaby[tex.name] = Exact(buf, peak, tex.name);
            tex.SetPixels32(px);
            tex.Apply(true, true);
            Save(buf, v, species, body.sharedMesh.name);
            return tex;
        }

        /// <summary>
        /// The species' baby fuzz map (0..1, as the shader sees it) if it covers the body, or null. Peak = its longest fur.
        /// Read as floats: the fur maps are dark, and in 8 bits their soft fades turn into steps.
        /// </summary>
        private static float[] BabyCoat(AnimalSkinVariationAsset v, float[] body, out float peak, BaseAnimalData species)
        {
            peak = 0f;
            try
            {
                var baby = FurStore.Baby(v);
                if (baby == null || SkinApplier.NoFur(baby)) return null;
                var f = ReadFloats(baby, MapSize, MapSize);
                if (f == null) return null;
                // how long it is on the furry part of the body (a sample is enough)
                var values = new List<float>();
                for (int i = 0; i < f.Length; i += 7) if (body[i] > 0.5f) values.Add(f[i]);
                if (values.Count < 100) return null;
                values.Sort();
                peak = values[(int)(values.Count * 0.95f)];
                if (peak < 0.004f) return null;
                int have = 0;
                foreach (float x in values) if (x > peak * 0.15f) have++;
                bool covers = have > values.Count * 0.8f;
                SkinModBase.Log.Msg("[Fur] " + (species != null ? species.name : "") + ": the baby fuzz map covers " + have * 100 / values.Count + "% of the body - "
                    + (covers ? "used for the coat." : "not used, the coat is made from the body shape."));
                return covers ? f : null;
            }
            catch (Exception ex) { SkinModBase.Log.Warning("[Fur] Baby fuzz map not used: " + ex.Message); return null; }
        }

        /// <summary>The red channel of a map as the shader sees it, 0..1, or null.</summary>
        private static float[] ReadFloats(Texture src, int w, int h)
        {
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var prev = RenderTexture.active;
            var t = new Texture2D(w, h, TextureFormat.RGBAFloat, false, true);
            try
            {
                Graphics.Blit(src, rt);
                RenderTexture.active = rt;
                t.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                t.Apply(false, false);
                var px = t.GetPixels();
                var r = new float[px.Length];
                for (int i = 0; i < r.Length; i++) r[i] = px[i].r;
                return r;
            }
            finally { RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt); UnityEngine.Object.Destroy(t); }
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

        /// <summary>Makes one small block of the map bare, with a border around it.</summary>
        private static void Clear(float[] buf, int x, int y, int border)
        {
            const int step = MapSize / Size;
            for (int yy = Mathf.Max(0, y - border); yy < Mathf.Min(MapSize, y + step + border); yy++)
                for (int xx = Mathf.Max(0, x - border); xx < Mathf.Min(MapSize, x + step + border); xx++)
                    buf[yy * MapSize + xx] = 0f;
        }

        /// <summary>
        /// For the Whole body choice: the same coat with the values of the baby fuzz map itself, stored the same way, so at the same
        /// length setting it is as long as Baby fuzz.
        /// </summary>
        private static Texture2D Exact(float[] buf, float peak, string name)
        {
            var px = new Color32[MapSize * MapSize];
            for (int i = 0; i < px.Length; i++)
                px[i] = new Color32((byte)Mathf.RoundToInt(255f * Mathf.LinearToGammaSpace(Mathf.Clamp01(buf[i] / CoatMaker.Even * peak))), 255, 255, 255);
            var t = new Texture2D(MapSize, MapSize, TextureFormat.RGBA32, true, false) { name = ExactName + name };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        /// <summary>The map to use for the Whole body choice: made from the baby fuzz map if there is one that fits, else the coat itself.</summary>
        public static Texture2D WholeBody(IAnimal animal, BaseAnimalData species, AnimalSkinVariationAsset v)
        {
            var t = For(animal, species, v);
            Texture2D exact;
            return t != null && LikeBaby.TryGetValue(t.name, out exact) && exact != null ? exact : t;
        }

        /// <summary>Saves the map (white = fuzz) and a guide on the skin to Dump/GeneratedFur, to check or touch up.</summary>
        private static void Save(float[] buf, AnimalSkinVariationAsset v, BaseAnimalData species, string meshName)
        {
            try
            {
                string dir = Path.Combine(SkinDumper.DumpDir, "GeneratedFur");
                Directory.CreateDirectory(dir);
                string name = Safe(species != null ? species.name : meshName);
                Color32[] diff = v != null && v.adultDiffuseMap != null ? TextureStore.ReadBase(v.adultDiffuseMap, MapSize, MapSize, "fur", "diffuse") : null;
                var bw = new Color32[MapSize * MapSize];
                var guide = new Color32[MapSize * MapSize];
                for (int i = 0; i < bw.Length; i++)
                {
                    byte g = (byte)Mathf.RoundToInt(Mathf.Clamp01(buf[i]) * 255);
                    bw[i] = new Color32(g, g, g, 255);
                    var d = diff != null ? diff[i] : new Color32(128, 128, 128, 255);
                    float f = Mathf.Clamp01(buf[i]);
                    guide[i] = new Color32((byte)Mathf.Lerp(d.r / 3 + 120, d.r, f), (byte)Mathf.Lerp(d.g / 3, d.g, f), (byte)Mathf.Lerp(d.b / 3, d.b, f), 255);
                }
                var tmp = new Texture2D(MapSize, MapSize, TextureFormat.RGBA32, false, false);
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
