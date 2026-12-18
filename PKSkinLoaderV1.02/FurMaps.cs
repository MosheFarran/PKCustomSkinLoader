using PrehistoricKingdom;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace PKSkinLoader
{
    /// <summary>
    /// Export and import of black-and-white fur maps from the skin panel (white = fur, black = bare, grey = shorter).
    /// Skin fur maps go into the skin's folder as fur.png / infant_fur.png; winter fuzz maps go to
    /// UserData/PKSkinLoader/WinterFuzz/&lt;Species&gt;.png. Exports land in Dump/FurMaps/&lt;Species&gt;, with a guide
    /// that shows the skin underneath (bare = red) to help find horns, claws and eyes.
    /// </summary>
    internal static class FurMaps
    {
        public static string Dir { get { return Path.Combine(SkinDumper.DumpDir, "FurMaps"); } }

        public static string SpeciesDir(BaseAnimalData sp)
        {
            string d = Path.Combine(Dir, ColdFuzz.Safe(sp.name));
            Directory.CreateDirectory(d);
            return d;
        }

        // ------------------------------------------------------------------ reading

        private static Color32[] LoadPng(string path, out int w, out int h)
        {
            w = h = 0;
            if (path == null || !File.Exists(path)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            try
            {
                if (!PngLoad.Into(t, File.ReadAllBytes(path), false)) return null;
                w = t.width; h = t.height;
                return t.GetPixels32();
            }
            finally { UnityEngine.Object.Destroy(t); }
        }

        /// <summary>A vanilla fur mask, read as it is (linear), at its own size.</summary>
        private static Color32[] LoadRef(AssetReference r, out int w, out int h)
        {
            w = h = 0;
            AsyncOperationHandle<Texture2D> handle = default(AsyncOperationHandle<Texture2D>);
            try
            {
                if (r == null || !r.RuntimeKeyIsValid()) return null;
                handle = Addressables.LoadAssetAsync<Texture2D>(r.RuntimeKey);
                var tex = handle.WaitForCompletion();
                if (tex == null) return null;
                w = Math.Min(2048, tex.width); h = Math.Min(2048, tex.height);
                return ColdFuzz.ReadLinear(tex, w, h);
            }
            catch { return null; }
            finally { try { if (handle.IsValid()) Addressables.Release(handle); } catch { } }
        }

        /// <summary>The game's "no fur" placeholder (tiny and black).</summary>
        private static bool Empty(Color32[] px)
        {
            if (px == null) return true;
            for (int i = 0; i < px.Length; i++) if (px[i].r > 0) return false;
            return true;
        }

        /// <summary>
        /// Grey value per pixel. Black-and-white paintings stay as they are; the game's layout (amount in red) is scaled so
        /// that importing it again gives the same fur (white = the amount a black-and-white painting gets).
        /// </summary>
        private static byte[] ToGrey(Color32[] px)
        {
            int step = Math.Max(1, px.Length / 4096), samples = 0, grey = 0;
            for (int i = 0; i < px.Length; i += step)
            {
                samples++;
                var p = px[i];
                if (Math.Abs(p.r - p.g) < 12 && Math.Abs(p.g - p.b) < 12) grey++;
            }
            bool painting = grey >= samples * 9 / 10 && !Empty(px);
            var g = new byte[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                var p = px[i];
                g[i] = painting ? (byte)((p.r * 54 + p.g * 183 + p.b * 19) >> 8)
                                : (byte)Math.Min(255, p.r * 255 / TextureStore.FurWhite);
            }
            return g;
        }

        private static Color32[] Resize(Color32[] px, int sw, int sh, int w, int h)
        {
            if (px == null) return null;
            if (sw == w && sh == h) return px;
            var r = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    r[y * w + x] = px[(y * sh / h) * sw + (x * sw / w)];
            return r;
        }

        private static void WritePng(string path, Color32[] px, int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            try
            {
                t.SetPixels32(px);
                t.Apply(false);
                File.WriteAllBytes(path, ImageConversion.EncodeToPNG(t));
            }
            finally { UnityEngine.Object.Destroy(t); }
        }

        /// <summary>Writes the black-and-white map plus a guide (bare = red over the skin).</summary>
        private static void WriteMap(string file, byte[] grey, int w, int h, Color32[] diffuse)
        {
            var bw = new Color32[w * h];
            var guide = new Color32[w * h];
            for (int i = 0; i < bw.Length; i++)
            {
                byte g = grey[i];
                bw[i] = new Color32(g, g, g, 255);
                var d = diffuse != null ? diffuse[i] : new Color32(128, 128, 128, 255);
                float f = g / 255f;
                guide[i] = new Color32((byte)Mathf.Lerp(d.r / 3 + 120, d.r, f), (byte)Mathf.Lerp(d.g / 3, d.g, f), (byte)Mathf.Lerp(d.b / 3, d.b, f), 255);
            }
            WritePng(file, bw, w, h);
            WritePng(Path.Combine(Path.GetDirectoryName(file), Path.GetFileNameWithoutExtension(file) + "_guide.png"), guide, w, h);
        }

        private static string Abs(string f)
        {
            if (f == null) return null;
            return Path.IsPathRooted(f) ? f : Path.Combine(SkinScanner.SkinsDir, f.Replace('/', Path.DirectorySeparatorChar));
        }

        private static string Own(SkinSource src, int slot)
        {
            return src == null ? null : Abs(src.Files[slot, 0] ?? src.Files[slot, 1]);
        }

        // ------------------------------------------------------------------ skin fur maps

        public static string ExportSkin(PanelEntry e, out string file)
        {
            return Export(e.Species, e.Name, SkinFiles.BaseVariation(e), e.Src, e.Src.FurCoverage, out file);
        }

        public static string ExportVanilla(BaseAnimalData sp, AnimalSkinData skin, string coverage, out string file)
        {
            return Export(sp, skin.skinName, skin.maleVariationData ?? skin.femaleVariationData, null, coverage, out file);
        }

        private static string Export(BaseAnimalData sp, string label, AnimalSkinVariationAsset v, SkinSource src, string coverage, out string file)
        {
            file = null;
            try
            {
                string dir = SpeciesDir(sp);
                string name = ColdFuzz.Safe(label);
                int made = 0;
                for (int age = 0; age < 2; age++)
                {
                    bool infant = age == 1;
                    int slot = TexSlots.Fur + (infant ? TexSlots.InfantOffset : 0);
                    int w, h;
                    Color32[] px = null;
                    string own = Own(src, slot);
                    string from;
                    if (own != null) { px = LoadPng(own, out w, out h); from = "yours"; }
                    else
                    {
                        w = h = 0;
                        from = "base";
                        if (!infant && coverage == "body" && v != null)   // the generated whole-body coat
                        {
                            string gen = Path.Combine(Path.Combine(SkinDumper.DumpDir, "GeneratedFur"), ColdFuzz.Safe(v.name) + "_fur.png");
                            px = LoadPng(gen, out w, out h);
                            from = "whole body";
                        }
                        if (px == null && v != null) { px = LoadRef(infant ? v.infantFurMap : v.adultFurMap, out w, out h); from = "base"; }
                    }
                    if (Empty(px))
                    {
                        if (infant) continue;   // no baby fur: nothing worth exporting
                        w = h = 1024;           // bald: a black canvas to paint fur on
                        px = new Color32[w * h];
                        for (int i = 0; i < px.Length; i++) px[i] = new Color32(0, 0, 0, 255);
                        from = "bald";
                    }

                    // the skin underneath, for the guide
                    Color32[] dif = null;
                    int dw, dh;
                    string ownDif = Own(src, TexSlots.Diffuse + (infant ? TexSlots.InfantOffset : 0)) ?? Own(src, TexSlots.Diffuse);
                    if (ownDif != null) { var d = LoadPng(ownDif, out dw, out dh); dif = Resize(d, dw, dh, w, h); }
                    if (dif == null && v != null)
                    {
                        var r = infant && v.infantDiffuseMap != null && v.infantDiffuseMap.RuntimeKeyIsValid() ? v.infantDiffuseMap : v.adultDiffuseMap;
                        if (r != null) dif = TextureStore.ReadBase(r, w, h, "fur map", "diffuse");
                    }

                    string f = Path.Combine(dir, name + (infant ? "_infant_fur.png" : "_fur.png"));
                    WriteMap(f, ToGrey(px), w, h, dif);
                    SkinModBase.Log.Msg("[Fur] Exported " + (infant ? "baby " : "") + "fur map of '" + label + "' (" + from + ") to Dump/FurMaps/" + ColdFuzz.Safe(sp.name) + "/" + Path.GetFileName(f));
                    if (file == null) file = f;
                    made++;
                }
                return made == 0 ? "This skin has no fur map to export." : null;
            }
            catch (Exception ex) { return "Could not export the fur map: " + ex.Message + " (is it open in another program?)"; }
        }

        /// <summary>The skin's own fur files of one age (fur.png, fur_male.png, fuzz.png...).</summary>
        private static List<string> OwnFiles(string folder, bool infant)
        {
            var r = new List<string>();
            if (!Directory.Exists(folder)) return r;
            foreach (var f in Directory.GetFiles(folder, "*.png"))
            {
                int slot; bool? male;
                if (TexSlots.TryParseFileName(Path.GetFileNameWithoutExtension(f), out slot, out male)
                    && slot == TexSlots.Fur + (infant ? TexSlots.InfantOffset : 0)) r.Add(f);
            }
            return r;
        }

        private static void Retire(string f)
        {
            string bak = f + ".bak";
            if (File.Exists(bak)) File.Delete(bak);
            File.Move(f, bak);
        }

        /// <summary>Copies a painted map into the skin as fur.png / infant_fur.png (the old one is kept as .png.bak).</summary>
        public static string UseForSkin(PanelEntry e, string png, bool infant)
        {
            var src = e.Src;
            if (src.Legacy) return "Fur maps can only be added to skins in their own folder.";
            int w, h;
            if (LoadPng(png, out w, out h) == null) return "That file isn't a PNG the game can read.";
            try
            {
                string folder = SkinFiles.FolderOf(src);
                string dest = Path.Combine(folder, infant ? "infant_fur.png" : "fur.png");
                if (string.Equals(Path.GetFullPath(png), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase)) return null;
                foreach (var f in OwnFiles(folder, infant)) Retire(f);
                File.Copy(png, dest);
                SkinModBase.Log.Msg("[Fur] " + Path.GetFileName(png) + " is now the " + (infant ? "baby " : "") + "fur map of '" + e.Name + "'.");
                // a fur map of your own only shows with "Skin's own"
                if (!infant && src.FurCoverage != null) return SkinFiles.SetSetting(src, "furCoverage", null);
                return null;
            }
            catch (Exception ex) { return "Could not copy the fur map: " + ex.Message; }
        }

        public static string RemoveFromSkin(PanelEntry e, bool infant)
        {
            try
            {
                var files = OwnFiles(SkinFiles.FolderOf(e.Src), infant);
                if (files.Count == 0) return "This skin has no fur map of its own.";
                foreach (var f in files) Retire(f);
                return null;
            }
            catch (Exception ex) { return "Could not remove the fur map: " + ex.Message; }
        }

        public static bool HasOwn(PanelEntry e, bool infant)
        {
            int slot = TexSlots.Fur + (infant ? TexSlots.InfantOffset : 0);
            return !e.Src.Legacy && (e.Src.Files[slot, 0] != null || e.Src.Files[slot, 1] != null);
        }

        // ------------------------------------------------------------------ winter fuzz maps

        private static string Find(string dir, BaseAnimalData sp)
        {
            if (sp == null || !Directory.Exists(dir)) return null;
            return Directory.GetFiles(dir, "*.png").FirstOrDefault(f => SkinScanner.FolderMatchesSpecies(Path.GetFileNameWithoutExtension(f), sp));
        }

        public static string YourWinter(BaseAnimalData sp) { return Find(ColdFuzz.OverrideDir, sp); }
        public static string ShippedWinter(BaseAnimalData sp) { return Find(ColdFuzz.ShippedDir, sp); }

        private static string GeneratedWinter(BaseAnimalData sp)
        {
            string f = Path.Combine(Path.Combine(SkinDumper.DumpDir, "GeneratedFur"), ColdFuzz.Safe(sp.name) + "_winterfuzz.png");
            return File.Exists(f) ? f : null;
        }

        public static string WinterState(BaseAnimalData sp)
        {
            if (YourWinter(sp) != null) return "<color=#8fe06a>yours</color>";
            if (ShippedWinter(sp) != null) return "hand-painted (comes with the mod)";
            if (GeneratedWinter(sp) != null) return "automatic";
            return "automatic (made the first time one grows a winter coat)";
        }

        public static string ExportWinter(BaseAnimalData sp, out string file)
        {
            file = null;
            string from = YourWinter(sp) ?? ShippedWinter(sp) ?? GeneratedWinter(sp);
            if (from == null)
                return "No winter fuzz map yet. It's made the first time a bald " + SkinFiles.SpeciesLabel(sp)
                    + " grows a winter coat (seasonal coats on, in the cold). Furry species use their own fur instead.";
            try
            {
                int w, h;
                var px = LoadPng(from, out w, out h);
                if (px == null) return "Could not read " + Path.GetFileName(from) + ".";
                Color32[] dif = null;
                // the guide shows the first vanilla skin underneath
                var skin = SkinFiles.VanillaSkins(sp).Select(kv => kv.Value).FirstOrDefault();
                var v = skin != null ? (skin.maleVariationData ?? skin.femaleVariationData) : null;
                if (v != null && v.adultDiffuseMap != null) dif = TextureStore.ReadBase(v.adultDiffuseMap, w, h, "winter fuzz", "diffuse");
                file = Path.Combine(SpeciesDir(sp), ColdFuzz.Safe(sp.name) + "_winterfuzz.png");
                WriteMap(file, ToGrey(px), w, h, dif);
                SkinModBase.Log.Msg("[Fur] Exported the winter fuzz map of " + sp.name + " to Dump/FurMaps.");
                return null;
            }
            catch (Exception ex) { return "Could not export the winter fuzz map: " + ex.Message + " (is it open in another program?)"; }
        }

        public static string UseWinter(BaseAnimalData sp, string png)
        {
            int w, h;
            if (LoadPng(png, out w, out h) == null) return "That file isn't a PNG the game can read.";
            try
            {
                Directory.CreateDirectory(ColdFuzz.OverrideDir);
                string dest = Path.Combine(ColdFuzz.OverrideDir, ColdFuzz.Safe(sp.name) + ".png");
                if (string.Equals(Path.GetFullPath(png), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase)) { ColdFuzz.Forget(); return null; }
                var old = YourWinter(sp);
                if (old != null) Retire(old);
                File.Copy(png, dest);
                ColdFuzz.Forget();
                SkinModBase.Log.Msg("[Fur] " + Path.GetFileName(png) + " is now the winter fuzz map of " + sp.name + ".");
                return null;
            }
            catch (Exception ex) { return "Could not copy the winter fuzz map: " + ex.Message; }
        }

        public static string ResetWinter(BaseAnimalData sp)
        {
            try
            {
                var f = YourWinter(sp);
                if (f == null) return "There's no winter fuzz map of yours for this species.";
                Retire(f);
                ColdFuzz.Forget();
                return null;
            }
            catch (Exception ex) { return "Could not remove the winter fuzz map: " + ex.Message; }
        }
    }
}
