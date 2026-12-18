using HarmonyLib;
using PrehistoricKingdom;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace PKSkinLoader
{
    /// <summary>
    /// Skin cards made from the nursery preview: when a custom skin without thumbnail.png is shown in the nursery,
    /// the preview camera takes a close-up of the animal and that picture becomes the skin's card (and is cached).
    /// </summary>
    internal static class AutoCards
    {
        private const int Size = 256;
        private static readonly HashSet<string> Used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> Busy = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static bool Portrait
        {
            get { return Config.AutoCardStyle != null && Config.AutoCardStyle.Value.Trim().Equals("portrait", StringComparison.OrdinalIgnoreCase); }
        }

        public static bool Enabled { get { return Config.AutoSkinCards == null || Config.AutoSkinCards.Value; } }

        private static string Dir
        {
            get { return Path.Combine(Path.Combine(Path.Combine(Directory.GetCurrentDirectory(), "UserData"), "PKSkinLoader"), Path.Combine("Cache", "AutoCards")); }
        }

        /// <summary>The cache file for this skin. Changes whenever its textures or settings change, so a new card is taken.</summary>
        public static string FileFor(SkinDef def)
        {
            if (def == null || def.Species == null) return null;
            var sb = new System.Text.StringBuilder();
            sb.Append(def.Species.name).Append('|').Append(def.Key).Append("|auto-v7").Append(Portrait ? "p" : "c");
            var src = def.Source;
            foreach (var f in src.Files)
                if (f != null) { try { sb.Append('|').Append(f).Append(':').Append(File.GetLastWriteTimeUtc(f).Ticks); } catch { } }
            sb.Append('|').Append(src.Base).Append('|').Append(src.PatternMode).Append('|').Append(src.FurCoverage)
              .Append('|').Append(src.FurLength).Append('|').Append(src.Cutout);
            using (var md5 = System.Security.Cryptography.MD5.Create())
            {
                var h = md5.ComputeHash(System.Text.Encoding.UTF8.GetBytes(sb.ToString().ToLowerInvariant()));
                return Path.Combine(Dir, BitConverter.ToString(h).Replace("-", "").ToLowerInvariant() + ".png");
            }
        }

        /// <summary>The cached card, or null. Called while skins are set up.</summary>
        public static Texture2D Load(SkinDef def)
        {
            if (!Enabled) return null;
            string file;
            try { file = FileFor(def); } catch { return null; }
            if (file == null) return null;
            Used.Add(Path.GetFileName(file));
            if (!File.Exists(file)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (PngLoad.Into(t, File.ReadAllBytes(file), true)) { t.name = "PKSkin auto card " + def.DisplayName; return t; }
            }
            catch { }
            UnityEngine.Object.Destroy(t);
            return null;
        }

        /// <summary>After skins are placed: delete cached cards no skin uses any more.</summary>
        public static void Prune()
        {
            try
            {
                if (!Directory.Exists(Dir) || Used.Count == 0) return;
                foreach (var f in Directory.GetFiles(Dir, "*.png"))
                    if (!Used.Contains(Path.GetFileName(f))) { try { File.Delete(f); } catch { } }
            }
            catch { }
        }

        private static void Dbg(SkinDef def, string what)
        {
            if (SkinModBase.Verbose) SkinModBase.Log.Msg("[Cards] " + (def != null ? def.DisplayName : "?") + ": " + what);
        }

        /// <summary>A custom skin without thumbnail.png was just painted on the nursery preview.</summary>
        public static void Consider(AnimalPreviewComponent comp, IAnimal preview, BaseAnimalData data, int skinIdx, SkinDef def)
        {
            if (!Enabled || def == null) return;
            if (def.Source.ThumbnailPath != null) { Dbg(def, "has its own thumbnail.png"); return; }
            string file;
            try { file = FileFor(def); } catch (Exception ex) { Dbg(def, "no cache name: " + ex.Message); return; }
            if (file == null) { Dbg(def, "no cache name"); return; }
            if (File.Exists(file)) { Dbg(def, "card already made"); return; }
            if (Busy.Contains(file)) return;
            Dbg(def, "taking a picture in a moment");
            Busy.Add(file);
            MelonLoader.MelonCoroutines.Start(Take(comp, preview, data, skinIdx, def, file));
        }

        private static IEnumerator Take(AnimalPreviewComponent comp, IAnimal preview, BaseAnimalData data, int skinIdx, SkinDef def, string file)
        {
            // Give fur, droop and the textures a moment to settle.
            float until = Time.realtimeSinceStartup + 0.8f;
            while (Time.realtimeSinceStartup < until) yield return null;
            yield return new WaitForEndOfFrame();
            try
            {
                if (comp == null || comp.currentAnimalPreview != preview || comp.IsLoadingAnimal)
                {
                    Dbg(def, "preview changed before the picture (" + (comp == null ? "no preview" : comp.IsLoadingAnimal ? "loading" : "other animal") + ")");
                    yield break;
                }
                var tex = Render(preview);
                if (tex == null) { Dbg(def, "picture failed"); yield break; }
                try
                {
                    Directory.CreateDirectory(Dir);
                    File.WriteAllBytes(file, ImageConversion.EncodeToPNG(tex));
                    Used.Add(Path.GetFileName(file));
                }
                catch (Exception ex) { SkinModBase.Log.Warning("[Cards] Could not save the card for '" + def.DisplayName + "': " + ex.Message); }
                tex.Apply(false, true);
                tex.name = "PKSkin auto card " + def.DisplayName;
                Use(data, skinIdx, tex);
                SkinModBase.Log.Msg("[Cards] Made a skin card for " + data.name + " '" + def.DisplayName + "' from the nursery preview.");
            }
            finally { Busy.Remove(file); }
        }

        /// <summary>A close-up of the animal's side, rendered with the preview camera (so lighting and post effects match).</summary>
        private static Texture2D Render(IAnimal preview)
        {
            Camera cam = null;
            try { cam = Game.AnimalPreviewCamera; } catch { }
            var root = preview as Component;
            if (cam == null || root == null) { SkinModBase.Log.Msg("[Cards] no preview camera (" + (cam == null) + ") or animal (" + (root == null) + ")"); return null; }

            // The body: the skinned mesh with the most vertices, as it is posed right now.
            SkinnedMeshRenderer body = null;
            int mask = 0;
            var mine = new HashSet<Renderer>();
            foreach (var r in SkinApplier.GetAnimalRenderers(preview))
            {
                if (r == null || !r.enabled) continue;
                mask |= 1 << r.gameObject.layer;
                mine.Add(r);
                var smr = r as SkinnedMeshRenderer;
                if (smr != null && smr.sharedMesh != null && (body == null || smr.sharedMesh.vertexCount > body.sharedMesh.vertexCount)) body = smr;
            }
            if (body == null) { SkinModBase.Log.Msg("[Cards] no body mesh on the preview"); return null; }

            Vector3 target, side; float half;
            var baked = new Mesh();
            try
            {
                body.BakeMesh(baked, true);
                var m = Matrix4x4.TRS(body.transform.position, body.transform.rotation, Vector3.one);
                var vs = baked.vertices;
                if (vs.Length < 10) { SkinModBase.Log.Msg("[Cards] body mesh is empty"); return null; }
                Vector3 fwd = root.transform.forward, up = Vector3.up;
                side = root.transform.right;
                var w = new Vector3[vs.Length];
                Vector3 mean = Vector3.zero;
                for (int i = 0; i < vs.Length; i++) { w[i] = m.MultiplyPoint3x4(vs[i]); mean += w[i]; }
                mean /= vs.Length;
                if (Vector3.Dot(side, cam.transform.position - mean) < 0) side = -side;

                // The torso: vertices near the middle of the body (by vertex count, so the tail and neck don't pull it).
                float minA = float.MaxValue, maxA = float.MinValue;
                foreach (var v in w) { float a2 = Vector3.Dot(v - mean, fwd); if (a2 < minA) minA = a2; if (a2 > maxA) maxA = a2; }
                float len = Mathf.Max(maxA - minA, 0.05f);
                var ys = new List<float>();
                float maxSide = 0;
                foreach (var v in w)
                {
                    var d = v - mean;
                    if (Mathf.Abs(Vector3.Dot(d, fwd)) > len * 0.1f) continue;
                    ys.Add(Vector3.Dot(d, up));
                    float sd = Vector3.Dot(d, side);
                    if (sd > maxSide) maxSide = sd;
                }
                if (ys.Count < 5) { ys.Clear(); foreach (var v in w) ys.Add(Vector3.Dot(v - mean, up)); }
                ys.Sort();
                float lo = ys[(int)(ys.Count * 0.1f)], hi = ys[(int)(ys.Count * 0.9f)];
                // Aim at the hips/back (the skeleton's root bone sits in the pelvis), a little towards the chest.
                Transform pelvis = FindPelvis(body);
                float pelvisUp = pelvis != null ? Vector3.Dot(pelvis.position - mean, up) : float.MinValue;
                bool portrait = Portrait;
                if (pelvis != null && pelvisUp > lo + (hi - lo) * 0.3f)       // sanity: it must be up in the body, not at the feet
                    target = pelvis.position + fwd * len * (portrait ? 0.08f : 0f) + up * (hi - lo) * (portrait ? 0f : 0.12f);
                else
                    target = mean + up * (lo + (hi - lo) * 0.7f);
                // Onto the flank's surface on the camera's side, at the target's height.
                target += side * Mathf.Max(0, maxSide - Vector3.Dot(target - mean, side)) * 0.6f;
                if (!portrait)
                {
                    // Close-up: a patch of the actual skin surface - the vertices on the camera's side of the belly/flank,
                    // in a thin slice through the hips (or the middle of the body).
                    float c = pelvis != null && pelvisUp > lo + (hi - lo) * 0.3f ? Vector3.Dot(pelvis.position - mean, fwd) * 0.5f : 0f;   // between the hips and the middle
                    var slice = new List<Vector3>();
                    foreach (var v in w) if (Mathf.Abs(Vector3.Dot(v - mean, fwd) - c) < len * 0.06f) slice.Add(v);
                    if (slice.Count >= 20)
                    {
                        var sy = slice.Select(v => Vector3.Dot(v - mean, up)).OrderBy(x => x).ToList();
                        float lo2 = sy[(int)(sy.Count * 0.1f)], hi2 = sy[(int)(sy.Count * 0.9f)];
                        float ms = slice.Max(v => Vector3.Dot(v - mean, side));
                        Vector3 sum = Vector3.zero; int n = 0;
                        foreach (var v in slice)
                        {
                            float y = Vector3.Dot(v - mean, up), sd = Vector3.Dot(v - mean, side);
                            if (sd < ms * 0.55f || y < lo2 + (hi2 - lo2) * 0.55f || y > lo2 + (hi2 - lo2) * 0.85f) continue;   // upper flank, above the legs
                            sum += v; n++;
                        }
                        if (n > 0) target = sum / n;
                    }
                }
                half = len * (portrait ? 0.14f : 0.035f);                 // close-up: the flank fills the card, like the game's own cards
                if (SkinModBase.Verbose) SkinModBase.Log.Msg("[Cards] body " + body.name + " (" + vs.Length + " vertices), hip bone " + (pelvis != null ? pelvis.name + " at " + pelvisUp.ToString("0.00") : "none") + " (torso " + lo.ToString("0.00") + " to " + hi.ToString("0.00") + ")"
                    + ", length " + len.ToString("0.00") + ", torso " + (hi - lo).ToString("0.00"));
            }
            finally { UnityEngine.Object.Destroy(baked); }

            var t = cam.transform;
            Vector3 oldPos = t.position; Quaternion oldRot = t.rotation;
            float oldFov = cam.fieldOfView, oldNear = cam.nearClipPlane;
            bool oldPhys = cam.usePhysicalProperties;
            int oldMask = cam.cullingMask; var oldClear = cam.clearFlags; var oldBg = cam.backgroundColor;
            RenderTexture oldTarget = cam.targetTexture, prevActive = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(Size, Size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D tex = null;
            var hidden = new List<Renderer>();
            try
            {
                float fov = 30f;
                float dist = half / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
                t.position = target + side * dist + Vector3.up * dist * 0.08f;
                t.LookAt(target);
                cam.usePhysicalProperties = false;
                cam.ResetProjectionMatrix();
                cam.fieldOfView = fov;
                cam.nearClipPlane = 0.01f;
                if (mask != 0) cam.cullingMask = mask;                  // only the animal: no grid, no size-reference human
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.16f, 0.17f, 0.18f, 1f);
                cam.targetTexture = rt;
                // Hide everything else in the preview (floor grid, the size-reference human) for this one picture.
                foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>())
                    if (r != null && r.enabled && !mine.Contains(r) && (mask & (1 << r.gameObject.layer)) != 0) { r.enabled = false; hidden.Add(r); }
                var vp = cam.WorldToViewportPoint(target);
                if (SkinModBase.Verbose) SkinModBase.Log.Msg("[Cards] aiming at " + vp.x.ToString("0.00") + ", " + vp.y.ToString("0.00") + " (should be 0.50, 0.50), distance " + dist.ToString("0.00"));
                cam.Render();

                RenderTexture.active = rt;
                tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false, false);
                tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                var px = tex.GetPixels32();
                for (int i = 0; i < px.Length; i++) px[i].a = 255;      // the preview background may be transparent
                tex.SetPixels32(px);
                tex.Apply(false, false);
                return tex;
            }
            catch (Exception ex)
            {
                SkinModBase.Log.Warning("[Cards] Could not take a picture of the preview: " + ex.Message);
                if (tex != null) UnityEngine.Object.Destroy(tex);
                return null;
            }
            finally
            {
                foreach (var r in hidden) if (r != null) r.enabled = true;
                cam.usePhysicalProperties = oldPhys;
                cam.ResetProjectionMatrix();
                cam.targetTexture = oldTarget;
                cam.cullingMask = oldMask; cam.clearFlags = oldClear; cam.backgroundColor = oldBg;
                t.position = oldPos; t.rotation = oldRot;
                cam.fieldOfView = oldFov; cam.nearClipPlane = oldNear;
                RenderTexture.active = prevActive;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        /// <summary>
        /// The hip bone: by name (pelvis, hip, spine) if the rig uses one, else the first bone where the skeleton branches
        /// into three or more chains (legs + spine/tail). The rig's root bone is often at the feet, so it isn't used.
        /// </summary>
        private static Transform FindPelvis(SkinnedMeshRenderer body)
        {
            var bones = body.bones;
            if (bones == null || bones.Length == 0) return null;
            foreach (var key in new[] { "pelvis", "hip", "spine" })
                foreach (var bn in bones)
                    if (bn != null && bn.name.ToLowerInvariant().Contains(key)) return bn;
            var set = new HashSet<Transform>(bones);
            Transform start = body.rootBone ?? bones[0];
            var queue = new Queue<Transform>(); queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var b = queue.Dequeue();
                int kids = 0;
                for (int i = 0; i < b.childCount; i++) if (set.Contains(b.GetChild(i))) kids++;
                if (kids >= 3) return b;
                for (int i = 0; i < b.childCount; i++) queue.Enqueue(b.GetChild(i));
            }
            return null;
        }

        /// <summary>Puts the new card on the skin and on its nursery card right away.</summary>
        private static void Use(BaseAnimalData data, int skinIdx, Texture2D tex)
        {
            if (data == null || data.skinsData == null || skinIdx < 0 || skinIdx >= data.skinsData.Count) return;
            var skin = data.skinsData[skinIdx];
            if (skin == null) return;
            var old = skin.skinThumbnail;
            var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            skin.skinThumbnail = sprite;
            try
            {
                var nursery = SkinApplier.Nursery;
                var toggles = nursery != null ? Traverse.Create(nursery).Field("skinToggles").GetValue<List<Toggle>>() : null;
                if (toggles != null && skinIdx < toggles.Count && toggles[skinIdx] != null)
                    foreach (var img in toggles[skinIdx].GetComponentsInChildren<Image>(true))
                        if (img.sprite != null && old != null && img.sprite == old) img.sprite = sprite;
            }
            catch { }
            try { SkinPanel.OnReloaded(); } catch { }
        }
    }
}
