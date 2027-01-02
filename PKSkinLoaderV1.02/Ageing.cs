using PrehistoricKingdom;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Unity.Collections;
using UnityEngine;

namespace PKSkinLoader
{
    /// <summary>
    /// The old-age look: from the second half of their grown-up life (when the game calls them seniors), animals' coats fade a
    /// little and their muzzle, chin and the skin around their eyes turn grey, in four steps.
    /// Aged pictures are made once per skin and step and shared by every animal that needs them, never one per animal.
    /// Only the on-screen textures change (material property block): nothing is written into the animal, the skin or the save.
    /// </summary>
    internal static class Ageing
    {
        public const int Stages = 4;
        private static readonly float[] StageStart = { 0.5f, 0.65f, 0.8f, 0.95f };      // Animal.OldAge: 0 = just grown up, 1 = its species' full age
        private static readonly float[] StageStrength = { 0.35f, 0.6f, 0.82f, 1f };

        private static readonly int DiffuseId = TexSlots.PropId(TexSlots.Diffuse);
        private static readonly int PatternId = TexSlots.PropId(TexSlots.Pattern);
        private static readonly int ExtraId = Shader.PropertyToID("_AdultExtraMap");
        private static readonly MaterialPropertyBlock Mpb = new MaterialPropertyBlock();

        private static bool On { get { return Config.OldAgeLook == null || Config.OldAgeLook.Value; } }
        private static float Strength { get { return Config.OldAgeStrength != null ? Mathf.Clamp(Config.OldAgeStrength.Value, 0f, 1.5f) : 1f; } }

        // ------------------------------------------------------------------ who is old

        /// <summary>This animal's own choice, else its skin's, else the setting.</summary>
        public static bool EnabledFor(IAnimal animal)
        {
            try
            {
                var own = AnimalTweaks.Get(animal);
                if (own != null && own.OldAge.HasValue) return own.OldAge.Value;
                var data = animal.BaseData; int idx = animal.CurrentSkinIDX;
                var def = SkinInjector.DefFor(data, idx);
                if (def != null && def.Source.OldAge.HasValue) return def.Source.OldAge.Value;
                if (def == null) { var vt = VanillaTweaks.For(data, idx); if (vt != null && vt.OldAge.HasValue) return vt.OldAge.Value; }
            }
            catch { }
            return On;
        }

        /// <summary>The step picked for this animal in the panel, whatever its age (0 = young). -1 = its real age. Saved with the park.</summary>
        public static int PickedStep(IAnimal animal)
        {
            var own = AnimalTweaks.Get(animal);
            return own != null && own.OldAgeStep.HasValue && own.OldAge != false ? Mathf.Clamp(own.OldAgeStep.Value, 0, Stages) : -1;
        }

        /// <summary>0 at growing up, 1 at the species' full age; every animal a little earlier or later than the others. -1 = unknown.</summary>
        private static float AgeOf(Animal a)
        {
            try
            {
                float age = a.OldAge;
                if (float.IsNaN(age) || float.IsInfinity(age)) return -1f;
                if (age <= 0.3f) return age;
                ulong h = a.UniqueID * 11400714819323198485UL;
                return age + ((h >> 40) / (float)(1 << 24) - 0.5f) * 0.12f;
            }
            catch { return -1f; }
        }

        /// <summary>0 = nothing to show, 1..4 = how old it looks.</summary>
        private static int StageFor(IAnimal animal)
        {
            int t = PickedStep(animal);
            if (t >= 0) return Strength > 0f ? t : 0;
            var a = animal as Animal;
            if (a == null || Strength <= 0f || !EnabledFor(animal)) return 0;
            float age = AgeOf(a);
            int s = 0;
            while (s < Stages && age >= StageStart[s]) s++;
            return s;
        }

        public static string Describe(IAnimal animal)
        {
            var a = animal as Animal;
            if (a == null) return "not a park animal";
            float age = AgeOf(a);
            int s = StageFor(animal);
            string t = age < 0 ? "Age unknown" : age <= 0f ? "Not grown up yet" : Mathf.RoundToInt(Mathf.Min(age, 9.99f) * 100f) + "% of the way from grown-up to old age";
            if (PickedStep(animal) >= 0) return t + (s == 0 ? ". You picked: young." : ". You picked: step " + s + " of " + Stages + ".");
            if (!EnabledFor(animal)) return t + ". Switched off.";
            return t + (s == 0 ? ". Starts to grey at about " + Mathf.RoundToInt(StageStart[0] * 100f) + "%." : ". Looks old: step " + s + " of " + Stages + ".");
        }

        // ------------------------------------------------------------------ shared aged pictures

        private struct Key : IEquatable<Key>
        {
            public int Diffuse, Pattern, Stage, Strength; public string Mesh;
            public bool Equals(Key o) { return Diffuse == o.Diffuse && Pattern == o.Pattern && Stage == o.Stage && Strength == o.Strength && Mesh == o.Mesh; }
            public override bool Equals(object o) { return o is Key && Equals((Key)o); }
            public override int GetHashCode() { return ((Diffuse * 397 ^ Pattern) * 397 ^ Stage * 31 ^ Strength) * 397 ^ (Mesh != null ? Mesh.GetHashCode() : 0); }
        }

        private class Aged
        {
            public Key Key;
            public Texture2D Diffuse, Pattern;       // Pattern: null when the skin's own can stay
            public bool Ready, Failed;
            public float Wanted;                     // last time an animal asked for it
        }

        private static readonly Dictionary<Key, Aged> Cache = new Dictionary<Key, Aged>();

        /// <summary>What we put on a renderer, and what was under it.</summary>
        private class Written { public Renderer R; public Texture Diffuse, BaseDiffuse, Pattern, BasePattern; }
        private static readonly Dictionary<int, Written> Wrote = new Dictionary<int, Written>();
        private static readonly HashSet<IAnimal> Shown = new HashSet<IAnimal>(RefEq<IAnimal>.Instance);

        /// <summary>From the skin applier (after the skin's own textures) and from Tick: puts the right aged pictures on this animal.</summary>
        public static void Apply(IAnimal animal)
        {
            try
            {
                int stage = StageFor(animal);
                if (stage == 0 && !Shown.Contains(animal)) return;
                ApplyStage(animal, stage);
            }
            catch (Exception ex) { SkinModBase.ErrorOnce("age-apply", "[Old age] " + ex); }
        }

        /// <summary>After F5 or a panel change put the skins' own textures back.</summary>
        public static void ApplyAll()
        {
            foreach (var a in SkinApplier.Known.ToList()) Apply(a);
        }

        private static void ApplyStage(IAnimal animal, int stage)
        {
            var renderers = SkinApplier.GetAnimalRenderers(animal);
            SkinnedMeshRenderer body = null;
            if (stage > 0)
                foreach (var r in renderers)
                {
                    var s = r as SkinnedMeshRenderer;
                    if (s != null && s.sharedMesh != null && (body == null || s.sharedMesh.vertexCount > body.sharedMesh.vertexCount)) body = s;
                }
            bool lost = false, any = false;
            foreach (var r in renderers)
            {
                if (r == null) continue;
                var mat = r.sharedMaterial;
                if (mat == null || !mat.HasProperty(DiffuseId)) continue;
                r.GetPropertyBlock(Mpb);
                Texture dif = Mpb.HasTexture(DiffuseId) ? Mpb.GetTexture(DiffuseId) : null;
                Texture pat = Mpb.HasTexture(PatternId) ? Mpb.GetTexture(PatternId) : null;
                Written w;
                Wrote.TryGetValue(r.GetInstanceID(), out w);
                // still our picture there: the skin's own one is under it. Otherwise the game or a skin has set a new one.
                bool ourDif = w != null && ReferenceEquals(dif, w.Diffuse), ourPat = w != null && w.Pattern != null && ReferenceEquals(pat, w.Pattern);
                Texture baseDif = ourDif ? w.BaseDiffuse : dif, basePat = ourPat ? w.BasePattern : pat;
                if (baseDif == null) { if (ourDif) lost = true; continue; }

                if (stage == 0)
                {
                    if (w != null) Wrote.Remove(r.GetInstanceID());
                    if (!ourDif && !ourPat) continue;
                    if (ourDif) Mpb.SetTexture(DiffuseId, baseDif);
                    if (ourPat && basePat != null) Mpb.SetTexture(PatternId, basePat);
                    r.SetPropertyBlock(Mpb);
                    continue;
                }

                any = true;
                if (body == null) continue;
                Texture extra = Mpb.HasTexture(ExtraId) ? Mpb.GetTexture(ExtraId) : null;
                var aged = Get(baseDif, basePat, extra, body, animal, stage);
                if (!aged.Ready) continue;                                  // being made: keeps the look it has until then
                Texture newPat = aged.Pattern != null ? aged.Pattern : basePat;
                if (ReferenceEquals(dif, aged.Diffuse) && ReferenceEquals(pat, newPat)) continue;
                Mpb.SetTexture(DiffuseId, aged.Diffuse);
                if (newPat != null) Mpb.SetTexture(PatternId, newPat);
                r.SetPropertyBlock(Mpb);
                Wrote[r.GetInstanceID()] = new Written { R = r, Diffuse = aged.Diffuse, BaseDiffuse = baseDif, Pattern = aged.Pattern, BasePattern = basePat };
            }
            if (lost)
            {
                // the skin's own texture is gone (its file changed, or the game unloaded it): let the game set the skin again
                foreach (var r in renderers) if (r != null) Wrote.Remove(r.GetInstanceID());
                if (Shown.Remove(animal)) SkinApplier.Refresh(animal);
                return;
            }
            if (stage > 0 && any) Shown.Add(animal); else if (stage == 0) Shown.Remove(animal);
        }

        private static Aged Get(Texture dif, Texture pat, Texture extra, SkinnedMeshRenderer body, IAnimal animal, int stage)
        {
            var key = new Key { Diffuse = dif.GetInstanceID(), Pattern = pat != null ? pat.GetInstanceID() : 0, Stage = stage, Strength = Mathf.RoundToInt(Strength * 100f), Mesh = body.sharedMesh.name };
            Aged a;
            if (!Cache.TryGetValue(key, out a))
            {
                a = new Aged { Key = key };
                Cache[key] = a;
                Jobs.Enqueue(new Job { Out = a, Dif = dif, Pat = pat, Extra = extra, Body = body, Species = animal.BaseData, Alive = animal });
            }
            a.Wanted = Time.unscaledTime;
            return a;
        }

        // ------------------------------------------------------------------ ticking

        private static float _nextTick;
        private static List<IAnimal> _queue = new List<IAnimal>();
        private static int _pos;

        /// <summary>Every frame from the mod: moves the picture-making along, and looks at a few animals four times a second.</summary>
        public static void Tick()
        {
            try { Work(); }
            catch (Exception ex)
            {
                if (_job != null) { _job.Out.Failed = true; _job = null; }
                SkinModBase.ErrorOnce("age-work", "[Old age] Making an aged skin failed: " + ex);
            }
            if (Time.unscaledTime < _nextTick) return;
            _nextTick = Time.unscaledTime + 0.25f;
            try
            {
                if (_pos >= _queue.Count)
                {
                    _queue = SkinApplier.Known.ToList();
                    _pos = 0;
                    Clean();
                }
                for (int n = 0; n < 40 && _pos < _queue.Count; n++) Apply(_queue[_pos++]);
            }
            catch (Exception ex) { SkinModBase.ErrorOnce("age-tick", "[Old age] " + ex.Message); }
        }

        /// <summary>Frees aged pictures no animal wears any more.</summary>
        private static void Clean()
        {
            foreach (var id in Wrote.Where(x => x.Value.R == null).Select(x => x.Key).ToList()) Wrote.Remove(id);
            Shown.RemoveWhere(a => !SkinApplier.Known.Contains(a));
            if (Cache.Count == 0) return;
            var used = new HashSet<Texture>(Wrote.Values.Select(w => w.Diffuse));
            foreach (var a in Cache.Values.Where(a => (a.Ready || a.Failed) && Time.unscaledTime - a.Wanted > 60f && !used.Contains(a.Diffuse)).ToList())
            {
                Cache.Remove(a.Key);
                if (a.Diffuse != null) UnityEngine.Object.Destroy(a.Diffuse);
                if (a.Pattern != null) UnityEngine.Object.Destroy(a.Pattern);
            }
        }

        // ------------------------------------------------------------------ making the pictures

        private class Job
        {
            public Aged Out;
            public Texture Dif, Pat, Extra;
            public SkinnedMeshRenderer Body;
            public BaseAnimalData Species;
            public IAnimal Alive;
            public int Step;
            public float Started, MainMs;
            // for the worker
            public Face Face; public byte[] PatSmall, ExtraSmall;
            public byte[] DifPx, PatPx; public int W, H, PW, PH;
            public float Amount;
            public bool Pack, FacePainted;
            public byte[] DifOut, PatOut;
            public float[] Area;
            public long WorkMs;
            public volatile bool Done;
            public volatile Exception Error;
        }

        /// <summary>A species' face: grey per mesh point, painted into the texture's layout by the worker. Shared by all its skins.</summary>
        private class Face { public float[] Val, U, V; public int[] Tris; public float[] Map; public string Note; public bool None, Saved; }

        private static readonly Queue<Job> Jobs = new Queue<Job>();
        private static readonly Dictionary<string, Face> Faces = new Dictionary<string, Face>();
        private static Job _job;

        /// <summary>One small step per frame; the heavy part runs on a worker thread.</summary>
        private static void Work()
        {
            if (_job == null)
            {
                if (Jobs.Count == 0) return;
                _job = Jobs.Dequeue();
                _job.Started = Time.realtimeSinceStartup;
            }
            var j = _job;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            switch (j.Step)
            {
                case 0:     // the game may only have a small version of the texture loaded: ask for the full one
                    if (j.Dif == null || j.Body == null) { Cache.Remove(j.Out.Key); _job = null; return; }     // gone already; asked again if needed
                    if (Wait(j.Dif) | Wait(j.Pat)) { if (Time.realtimeSinceStartup - j.Started < 5f) return; }
                    if (!Faces.TryGetValue(j.Out.Key.Mesh, out j.Face)) Faces[j.Out.Key.Mesh] = j.Face = MakeFace(j.Body, j.Species);
                    j.Step++;
                    break;
                case 1:
                    if (j.Dif == null) { Cache.Remove(j.Out.Key); _job = null; return; }
                    Fit(j.Dif, out j.W, out j.H);
                    j.DifPx = Read(j.Dif, j.W, j.H, RenderTextureReadWrite.sRGB);
                    j.Step++;
                    break;
                case 2:
                    if (j.Pat != null && j.Pat.width > 4) j.PatSmall = Read(j.Pat, AgeBake.MapSize, AgeBake.MapSize, RenderTextureReadWrite.sRGB);
                    if (j.Extra != null && j.Extra.width > 4) j.ExtraSmall = Read(j.Extra, AgeBake.MapSize, AgeBake.MapSize, RenderTextureReadWrite.Linear);
                    // the plain black pattern has nothing to tint, so nothing to take out
                    if (!j.Face.None && j.Pat != null && !ReferenceEquals(j.Pat, Texture2D.blackTexture))
                    {
                        Fit(j.Pat, out j.PW, out j.PH);
                        if (j.PW < 512) { j.PW = 512; j.PH = 512; }        // a plain white pattern is only 4 pixels wide
                        j.PatPx = Read(j.Pat, j.PW, j.PH, RenderTextureReadWrite.sRGB);
                    }
                    Release(j.Dif); Release(j.Pat);
                    j.Amount = StageStrength[j.Out.Key.Stage - 1] * j.Out.Key.Strength / 100f;
                    j.Pack = Config.CompressTextures.Value;
                    j.Step++;
                    ThreadPool.QueueUserWorkItem(_ => Bake(j));
                    break;
                case 3:
                    if (!j.Done) return;
                    if (j.Error != null) throw j.Error;
                    if (j.FacePainted) SaveGuide(j);
                    if (j.Dif == null) { Cache.Remove(j.Out.Key); _job = null; return; }
                    j.Out.Diffuse = Upload(j.DifOut, j.W, j.H, j.Pack, true, j.Dif, " aged " + j.Out.Key.Stage);
                    j.DifOut = null;
                    j.Step++;
                    break;
                case 4:
                    if (j.PatOut != null && j.Pat != null) j.Out.Pattern = Upload(j.PatOut, j.PW, j.PH, j.Pack, false, j.Pat, " aged pattern " + j.Out.Key.Stage);
                    j.Out.Ready = true;
                    j.MainMs += (float)sw.Elapsed.TotalMilliseconds;
                    SkinModBase.Log.Msg("[Old age] " + (j.Species != null ? j.Species.name : "?") + " '" + j.Dif.name + "', step " + j.Out.Key.Stage + " of " + Stages + ": " + j.W + "x" + j.H
                        + (j.Face.None ? ", coat only (" + j.Face.Note + ")" : "") + ", " + j.WorkMs + " ms in the background, " + j.MainMs.ToString("0") + " ms in the game.");
                    var animal = j.Alive;
                    _job = null;
                    Apply(animal);
                    return;
            }
            j.MainMs += (float)sw.Elapsed.TotalMilliseconds;
        }

        private static bool Wait(Texture t)
        {
            var t2 = t as Texture2D;
            if (t2 == null || !t2.streamingMipmaps || t2.loadedMipmapLevel == 0) return false;
            t2.requestedMipmapLevel = 0;
            return true;
        }

        private static void Release(Texture t)
        {
            var t2 = t as Texture2D;
            if (t2 != null && t2.streamingMipmaps) t2.ClearRequestedMipmapLevel();
        }

        /// <summary>The size of the aged copy: like the original, within MaxTextureSize, sides a multiple of 4.</summary>
        private static void Fit(Texture t, out int w, out int h)
        {
            int max = Math.Max(256, Math.Min(4096, Config.MaxTextureSize.Value));
            w = t.width; h = t.height;
            while (Math.Max(w, h) > max) { w /= 2; h /= 2; }
            w = Math.Max(4, w / 4 * 4); h = Math.Max(4, h / 4 * 4);
        }

        private static byte[] Read(Texture src, int w, int h, RenderTextureReadWrite rw)
        {
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, rw);
            var prev = RenderTexture.active;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false, rw == RenderTextureReadWrite.Linear);
            try
            {
                Graphics.Blit(src, rt);
                RenderTexture.active = rt;
                t.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                return t.GetRawTextureData<byte>().ToArray();
            }
            finally { RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt); UnityEngine.Object.Destroy(t); }
        }

        /// <summary>On the worker thread. No Unity calls.</summary>
        private static void Bake(Job j)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var f = j.Face;
                if (!f.None && f.Map == null)
                {
                    f.Map = AgeBake.PaintMap(f.Val, f.U, f.V, f.Tris);
                    f.Val = f.U = f.V = null; f.Tris = null;
                    j.FacePainted = true;
                }
                j.Area = AgeBake.SkinArea(j.PatSmall, j.ExtraSmall);
                AgeBake.AgeDiffuse(j.DifPx, j.W, j.H, f.Map, j.Area, j.Amount);
                j.DifOut = j.Pack ? AgeBake.Pack(j.DifPx, j.W, j.H, true) : j.DifPx;
                j.DifPx = null;
                if (j.PatPx != null)
                {
                    AgeBake.AgePattern(j.PatPx, j.PW, j.PH, f.Map, j.Area, j.Amount);
                    j.PatOut = j.Pack ? AgeBake.Pack(j.PatPx, j.PW, j.PH, false) : j.PatPx;
                    j.PatPx = null;
                }
            }
            catch (Exception ex) { j.Error = ex; }
            j.WorkMs = sw.ElapsedMilliseconds;
            j.Done = true;
        }

        private static Texture2D Upload(byte[] data, int w, int h, bool packed, bool alpha, Texture like, string suffix)
        {
            Texture2D t;
            if (packed)
            {
                t = new Texture2D(w, h, alpha ? TextureFormat.DXT5 : TextureFormat.DXT1, true, false);
                t.LoadRawTextureData(data);
                t.Apply(false, true);
            }
            else
            {
                t = new Texture2D(w, h, TextureFormat.RGBA32, true, false);
                var px = new Color32[w * h];
                for (int i = 0; i < px.Length; i++) px[i] = new Color32(data[i * 4], data[i * 4 + 1], data[i * 4 + 2], data[i * 4 + 3]);
                t.SetPixels32(px);
                t.Apply(true, true);
            }
            t.name = like.name + suffix;
            t.filterMode = like.filterMode; t.anisoLevel = like.anisoLevel; t.wrapMode = like.wrapMode; t.mipMapBias = like.mipMapBias;
            return t;
        }

        // ------------------------------------------------------------------ finding the face

        private static readonly string[] JawBones = { "jaw", "tongue", "mouth", "lip", "chin", "beak" };

        private static string BoneName(string n)
        {
            n = n.ToLowerInvariant();
            int dot = n.IndexOf('.');
            return dot > 0 ? n.Substring(0, dot) : n;
        }

        /// <summary>
        /// Finds the snout, chin and eyes from the head's bones. Measured in the model's resting shape and not in the pose of the
        /// moment: this is done once per species, and an animal that happened to roar just then gave all of them a wrong face.
        /// </summary>
        private static Face MakeFace(SkinnedMeshRenderer body, BaseAnimalData species)
        {
            var none = new Face { None = true };
            var bones = body.bones;
            BoneWeight[] bw = null;
            Matrix4x4[] rest = null;
            try { bw = body.sharedMesh.boneWeights; rest = body.sharedMesh.bindposes; } catch { }
            int headAt = bones == null ? -1 : Array.FindIndex(bones, b => b != null && b.name.StartsWith("Head", StringComparison.OrdinalIgnoreCase) && b.name.ToLowerInvariant().IndexOf("ik", StringComparison.Ordinal) < 0);
            if (headAt < 0 || bw == null || bw.Length == 0) { none.Note = headAt < 0 ? "no head bone" : "no bone weights"; return Tell(none, species); }
            bool resting = rest != null && rest.Length == bones.Length;

            var inHead = new HashSet<Transform>(bones[headAt].GetComponentsInChildren<Transform>(true));
            var headSet = new bool[bones.Length]; var jawSet = new bool[bones.Length]; var hornSet = new bool[bones.Length];
            var eyeBones = new List<int>();
            for (int b = 0; b < bones.Length; b++)
            {
                if (bones[b] == null || !inHead.Contains(bones[b])) continue;
                string n = BoneName(bones[b].name);
                headSet[b] = true;
                jawSet[b] = JawBones.Any(n.StartsWith);
                hornSet[b] = n.StartsWith("horn") || n.StartsWith("antler") || n.StartsWith("ear");
                if (n.StartsWith("orbit") || (n.StartsWith("eye") && !n.StartsWith("eyelid"))) eyeBones.Add(b);
            }

            var mesh = new Mesh();
            try
            {
                body.BakeMesh(mesh, true);
                var vs = mesh.vertices; var uv = mesh.uv; var tris = mesh.triangles;
                int count = vs.Length;
                if (uv == null || uv.Length != count || bw.Length != count) { none.Note = "unusual model"; return Tell(none, species); }
                var toWorld = Matrix4x4.TRS(body.transform.position, body.transform.rotation, Vector3.one);
                // per bone: from the resting shape to where it is now
                Matrix4x4[] moved = null;
                if (resting)
                {
                    moved = new Matrix4x4[bones.Length];
                    for (int b = 0; b < bones.Length; b++) moved[b] = bones[b] != null ? bones[b].localToWorldMatrix * rest[b] : Matrix4x4.identity;
                }
                Func<int, Vector3> joint = b => resting ? (Vector3)rest[b].inverse.GetColumn(3) : bones[b].position;

                Vector3 h = joint(headAt);
                float[] x = new float[count], y = new float[count], z = new float[count], hw = new float[count], jw = new float[count], horn = new float[count];
                int headN = 0;
                for (int i = 0; i < count; i++)
                {
                    hw[i] = Weight(headSet, bw[i]);
                    if (hw[i] <= 0.3f) { hw[i] = 0; continue; }         // the rest of the body never greys
                    jw[i] = Weight(jawSet, bw[i]); horn[i] = Weight(hornSet, bw[i]);
                    if (hw[i] > 0.6f) headN++;
                    Vector3 p = toWorld.MultiplyPoint3x4(vs[i]);
                    if (resting) p = Blend(moved, bw[i]).inverse.MultiplyPoint3x4(p);
                    p -= h;
                    x[i] = p.x; y[i] = p.y; z[i] = p.z;
                }
                if (headN < 10) { none.Note = "no head on the model"; return Tell(none, species); }

                var eyes = eyeBones.Select(b => joint(b) - h).Select(e => new[] { e.x, e.y, e.z }).ToList();
                var val = AgeBake.GreyPoints(x, y, z, hw, jw, horn, eyes);
                if (val == null) { none.Note = "no snout found"; return Tell(none, species); }
                var f = new Face { Val = val, U = new float[count], V = new float[count], Tris = tris };
                int upper = 0, lower = 0;
                for (int i = 0; i < count; i++)
                {
                    f.U[i] = uv[i].x; f.V[i] = uv[i].y;
                    if (val[i] > 0.7f) { if (jw[i] > 0.5f) lower++; else upper++; }
                }
                f.Note = eyes.Count + " eye bones, grey points: " + upper + " on the snout, " + lower + " on the lower jaw" + (resting ? "" : " (measured in the pose of the moment)");
                return Tell(f, species);
            }
            finally { UnityEngine.Object.Destroy(mesh); }
        }

        private static Matrix4x4 Blend(Matrix4x4[] m, BoneWeight w)
        {
            var r = Matrix4x4.zero;
            Matrix4x4 a = m[w.boneIndex0], b = m[w.boneIndex1], c = m[w.boneIndex2], d = m[w.boneIndex3];
            for (int k = 0; k < 16; k++) r[k] = a[k] * w.weight0 + b[k] * w.weight1 + c[k] * w.weight2 + d[k] * w.weight3;
            return r;
        }

        private static Face Tell(Face f, BaseAnimalData species)
        {
            SkinModBase.Log.Msg("[Old age] Face of " + (species != null ? species.name : "?") + ": " + f.Note + ".");
            return f;
        }

        private static float Weight(bool[] set, BoneWeight w)
        {
            return W(set, w.boneIndex0, w.weight0) + W(set, w.boneIndex1, w.weight1) + W(set, w.boneIndex2, w.weight2) + W(set, w.boneIndex3, w.weight3);
        }

        private static float W(bool[] set, int idx, float w) { return idx >= 0 && idx < set.Length && set[idx] ? w : 0f; }

        /// <summary>Only with VerboseLogging: saves the face map to Dump/AgeMaps, to check it.</summary>
        private static void SaveGuide(Job j)
        {
            if (!SkinModBase.Verbose || j.Face.Saved) return;
            j.Face.Saved = true;
            Texture2D t = null;
            try
            {
                const int S = AgeBake.MapSize;
                string dir = Path.Combine(SkinDumper.DumpDir, "AgeMaps");
                Directory.CreateDirectory(dir);
                var px = new Color32[S * S];
                for (int i = 0; i < px.Length; i++) { byte g = (byte)(Mathf.Clamp01(j.Face.Map[i]) * 255); px[i] = new Color32(g, (byte)(j.Area[i] * 120), g, 255); }
                t = new Texture2D(S, S, TextureFormat.RGBA32, false, false);
                t.SetPixels32(px); t.Apply(false);
                File.WriteAllBytes(Path.Combine(dir, ColdFuzz.Safe(j.Species != null ? j.Species.name : j.Out.Key.Mesh) + "_age.png"), ImageConversion.EncodeToPNG(t));
            }
            catch (Exception ex) { SkinModBase.Log.Warning("[Old age] Could not save the face map: " + ex.Message); }
            finally { if (t != null) UnityEngine.Object.Destroy(t); }
        }
    }
}
