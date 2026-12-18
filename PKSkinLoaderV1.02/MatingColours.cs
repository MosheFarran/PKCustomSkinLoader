using PrehistoricKingdom;
using PrehistoricKingdom.AnimalsV2.AI;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PKSkinLoader
{
    /// <summary>
    /// Mating season colours: while an animal is in its mating season (the game's own flag, so "Breed now" counts too), its
    /// pattern colours A and B become richer and brighter, fading in and out. Secondary (mouth, claws) and eye colours stay.
    /// Only the on-screen colour changes (material property block): nothing is written into the animal or the save, and it
    /// stacks on whatever colour the animal has (game, nursery sliders, other colour mods).
    /// Skins without the game's genetic colours get a gentle saturation/brightness lift on the whole pattern instead.
    /// </summary>
    internal static class MatingColours
    {
        private static readonly int ColorA = Shader.PropertyToID("_GeneticColorA");
        private static readonly int ColorB = Shader.PropertyToID("_GeneticColorB");
        private static readonly int SatId = Shader.PropertyToID("_SatDiff");
        private static readonly int ValId = Shader.PropertyToID("_ValDiff");
        private static readonly MaterialPropertyBlock Mpb = new MaterialPropertyBlock();

        /// <summary>How far each animal's display is shown now (0..1), eased towards the target.</summary>
        private static readonly Dictionary<IAnimal, float> Amount = new Dictionary<IAnimal, float>(RefEq<IAnimal>.Instance);
        /// <summary>Animals looked at once already (after that, changes fade instead of jumping).</summary>
        private static readonly HashSet<IAnimal> Seen = new HashSet<IAnimal>(RefEq<IAnimal>.Instance);
        /// <summary>Per renderer and property: (the value we wrote, the value underneath), so applying again doesn't stack.</summary>
        private static readonly Dictionary<long, KeyValuePair<Vector4, Vector4>> Written = new Dictionary<long, KeyValuePair<Vector4, Vector4>>();

        private static bool On { get { return Config.MatingDisplay == null || Config.MatingDisplay.Value; } }
        private static float Strength { get { return Config.MatingDisplayStrength != null ? Mathf.Clamp(Config.MatingDisplayStrength.Value, 0f, 2f) : 1f; } }
        private static bool BothSexes { get { return Config.MatingDisplayWho != null && Config.MatingDisplayWho.Value.Trim().StartsWith("b", StringComparison.OrdinalIgnoreCase); } }
        private static string Channels
        {
            get
            {
                string c = Config.MatingDisplayChannels != null ? Config.MatingDisplayChannels.Value.Trim().ToUpperInvariant() : "AB";
                return c == "A" || c == "B" ? c : "AB";
            }
        }

        private const float FadeSeconds = 60f;   // about a fifth of a game month at normal speed

        // ------------------------------------------------------------------ who shows it

        /// <summary>This animal's own choice, else its skin's, else the setting.</summary>
        public static bool EnabledFor(IAnimal animal)
        {
            try
            {
                var own = AnimalTweaks.Get(animal);
                if (own != null && own.MatingDisplay.HasValue) return own.MatingDisplay.Value;
                var data = animal.BaseData; int idx = animal.CurrentSkinIDX;
                var def = SkinInjector.DefFor(data, idx);
                if (def != null && def.Source.MatingDisplay.HasValue) return def.Source.MatingDisplay.Value;
                if (def == null) { var vt = VanillaTweaks.For(data, idx); if (vt != null && vt.MatingDisplay.HasValue) return vt.MatingDisplay.Value; }
            }
            catch { }
            return On;
        }

        public static bool InSeason(Animal a)
        {
            try { return a != null && a.AI != null && a.AI.AINativeRef.IsMatingSeason; } catch { return false; }
        }

        private static float Target(IAnimal animal)
        {
            var a = animal as Animal;
            if (a == null || !EnabledFor(animal)) return 0f;
            try
            {
                if (!a.IsAlive() || !AnimalGrowthStageExtensions.IsSexuallyMature(a)) return 0f;
                if (!BothSexes && a.Sex != Sex.Male) return 0f;
            }
            catch { return 0f; }
            return InSeason(a) ? 1f : 0f;
        }

        /// <summary>For the panel: the display shown now (0..1), or -1 if it doesn't apply to this animal.</summary>
        public static float ShownFor(IAnimal animal)
        {
            var a = animal as Animal;
            if (a == null || !EnabledFor(animal)) return -1f;
            try
            {
                if (!AnimalGrowthStageExtensions.IsSexuallyMature(a)) return -1f;
                if (!BothSexes && a.Sex != Sex.Male) return -1f;
            }
            catch { return -1f; }
            float v;
            return Amount.TryGetValue(animal, out v) ? v : 0f;
        }

        // ------------------------------------------------------------------ ticking

        private static float _nextTick, _lastTick = -1f;
        private static List<IAnimal> _queue = new List<IAnimal>();
        private static int _pos;

        /// <summary>Every frame from the mod: walks through the known animals a few at a time and eases their display.</summary>
        public static void Tick()
        {
            if (Time.unscaledTime < _nextTick) return;
            _nextTick = Time.unscaledTime + 0.25f;
            try
            {
                if (_pos >= _queue.Count)
                {
                    _queue = SkinApplier.Known.ToList();
                    _pos = 0;
                    float now = Time.time;
                    _passTime = _lastTick < 0 ? 0f : Mathf.Max(0f, now - _lastTick);   // game time: pausing pauses the fade
                    _lastTick = now;
                    if (Amount.Count > 0) foreach (var dead in Amount.Keys.Where(k => !SkinApplier.Known.Contains(k)).ToList()) Amount.Remove(dead);
                    if (Seen.Count > SkinApplier.Known.Count + 64) Seen.RemoveWhere(k => !SkinApplier.Known.Contains(k));
                }
                int n = 0;
                while (_pos < _queue.Count && n < 40)
                {
                    var animal = _queue[_pos++];
                    n++;
                    Step(animal, _passTime);
                }
            }
            catch (Exception ex) { SkinModBase.ErrorOnce("mating-tick", "[Mating colours] " + ex.Message); }
        }

        private static float _passTime;

        private static void Step(IAnimal animal, float dt)
        {
            float target = Target(animal);
            float prev;
            bool had = Amount.TryGetValue(animal, out prev);
            if (!had && Seen.Contains(animal)) { had = true; prev = 0f; }   // seen before at 0: fade in like everyone else
            Seen.Add(animal);
            float cur = !had ? target                                   // first look (e.g. after loading): no fade
                      : dt > 0 ? Mathf.MoveTowards(prev, target, dt / FadeSeconds) : prev;
            if (cur <= 0f) { if (had && Amount.ContainsKey(animal)) { Amount.Remove(animal); Write(animal, 0f); Log(animal, "season over, colours back to normal"); } return; }
            // written every pass even when nothing changed: the game sometimes resets these colours on its own
            if (!had || (prev <= 0f && cur > 0f)) Log(animal, "in season, colours coming up (" + Describe(animal) + ")");
            Amount[animal] = cur;
            int n = Write(animal, cur);
            if (n == 0) SkinModBase.ErrorOnce("mating-none-" + NameOf(animal), "[Mating colours] " + NameOf(animal) + ": no colour to change on its materials.");
        }

        /// <summary>From the skin applier, after the game set the animal's colours: puts the current display back on top.</summary>
        public static void Apply(IAnimal animal)
        {
            try
            {
                float v;
                if (Amount.TryGetValue(animal, out v) && v > 0f) Write(animal, v);
                else if (!Amount.ContainsKey(animal) && !Seen.Contains(animal)) { Seen.Add(animal); float t = Target(animal); if (t > 0f) { Amount[animal] = t; Write(animal, t); Log(animal, "in season (" + Describe(animal) + ")"); } }
            }
            catch (Exception ex) { SkinModBase.ErrorOnce("mating-apply", "[Mating colours] " + ex.Message); }
        }

        // ------------------------------------------------------------------ colours

        private static bool Genetic(IAnimal animal)
        {
            try { return animal.SkinVariationRuntime.geneticsOn; } catch { return false; }
        }

        private static string NameOf(IAnimal a) { try { return string.IsNullOrEmpty(a.Name) ? "?" : a.Name; } catch { return "?"; } }

        private static void Log(IAnimal a, string what) { SkinModBase.Log.Msg("[Mating colours] " + NameOf(a) + ": " + what + "."); }

        /// <summary>For the panel and F8: what the display does for this animal.</summary>
        public static string Describe(IAnimal animal)
        {
            var a = animal as Animal;
            if (a == null) return "not a park animal";
            bool genetic = Genetic(animal);
            string s = (EnabledFor(animal) ? "on" : "off") + ", " + (InSeason(a) ? "in season" : "not in season")
                + ", " + (HasCustom(animal) ? "its own pattern colours " + Channels : "pattern colours");
            float v;
            if (Amount.TryGetValue(animal, out v)) s += ", shown " + Mathf.RoundToInt(v * 100f) + "%";
            try { if (!AnimalGrowthStageExtensions.IsSexuallyMature(a)) s += ", not grown up"; } catch { }
            try { if (!BothSexes && a.Sex != Sex.Male) s += ", female (males only)"; } catch { }
            return s;
        }

        /// <summary>F8: the colours on its renderers right now.</summary>
        public static string Colours(IAnimal animal)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var r in SkinApplier.GetAnimalRenderers(animal))
            {
                if (r == null || r.sharedMaterial == null) continue;
                var mat = r.sharedMaterial;
                r.GetPropertyBlock(Mpb);
                if (!mat.HasProperty(ColorA)) continue;
                Color ca = Mpb.HasColor(ColorA) ? Mpb.GetColor(ColorA) : mat.GetColor(ColorA);
                Color cb = Mpb.HasColor(ColorB) ? Mpb.GetColor(ColorB) : mat.GetColor(ColorB);
                float sat = Mpb.HasFloat(SatId) ? Mpb.GetFloat(SatId) : (mat.HasProperty(SatId) ? mat.GetFloat(SatId) : 0f);
                float val = Mpb.HasFloat(ValId) ? Mpb.GetFloat(ValId) : (mat.HasProperty(ValId) ? mat.GetFloat(ValId) : 0f);
                sb.Append(" [" + r.name + " A=" + ColorUtility.ToHtmlStringRGBA(ca) + " B=" + ColorUtility.ToHtmlStringRGBA(cb)
                    + " sat=" + sat.ToString("0.000") + " val=" + val.ToString("0.000") + " pattern look=" + PatternLook(r, mat).ToString("0.00")
                    + " genetic keyword=" + mat.IsKeywordEnabled("_GENETICSKIN_ON") + "]");
            }
            return sb.ToString();
        }

        private static int Write(IAnimal animal, float amount)
        {
            int count = 0;
            float k = amount * Strength;
            bool genetic = Genetic(animal);
            string ch = Channels;
            foreach (var r in SkinApplier.GetAnimalRenderers(animal))
            {
                if (r == null) continue;
                var mat = r.sharedMaterial;
                if (mat == null) continue;
                r.GetPropertyBlock(Mpb);
                bool changed = false;
                // Pattern colours A/B only count when someone gave the animal its own (nursery sliders, colour mods): untouched
                // animals have them transparent black, and the game colours the pattern with its hue/saturation/value shift.
                bool custom = genetic && mat.HasProperty(ColorA) && (Custom(r, mat, ColorA) || Custom(r, mat, ColorB));
                if (custom)
                {
                    changed |= SetColour(r, mat, ColorA, ch != "B" ? k : 0f);
                    changed |= SetColour(r, mat, ColorB, ch != "A" ? k : 0f);
                }
                else if (mat.HasProperty(ColorA))
                {
                    changed |= SetColour(r, mat, ColorA, 0f);   // back to normal if it had them before
                    changed |= SetColour(r, mat, ColorB, 0f);
                }
                if (!custom && mat.HasProperty(SatId))
                {
                    // Where there's room: dull patterns get richer colour, already vivid ones (Dilophosaurus crest) glow brighter.
                    var look = PatternLook(r, mat);
                    float satNow = Mathf.Clamp01(look.x + Base(r, SatId, new Vector4(Mpb.HasFloat(SatId) ? Mpb.GetFloat(SatId) : mat.GetFloat(SatId), 0, 0, 0)).x);
                    float valNow = Mathf.Clamp01(look.y + Base(r, ValId, new Vector4(Mpb.HasFloat(ValId) ? Mpb.GetFloat(ValId) : mat.GetFloat(ValId), 0, 0, 0)).x);
                    float satRoom = Mathf.Clamp01((1f - satNow) / 0.5f);       // 1 = plenty of room for more colour
                    float valRoom = Mathf.Clamp01((1f - valNow) / 0.3f);
                    // Near-grey patterns (Dilophosaurus body) have no hue to saturate: they get some extra brightness instead.
                    float grey = Mathf.Clamp01((0.2f - look.x) / 0.15f);
                    float satAdd = 0.25f * satRoom;
                    float valAdd = (0.08f + 0.2f * (1f - satRoom) + 0.08f * grey) * Mathf.Max(0.35f, valRoom);
                    changed |= SetFloat(r, mat, SatId, satAdd * k);
                    changed |= SetFloat(r, mat, ValId, valAdd * k);
                }
                else if (custom && mat.HasProperty(SatId))
                {
                    changed |= SetFloat(r, mat, SatId, 0f);
                    changed |= SetFloat(r, mat, ValId, 0f);
                }
                if (changed) { r.SetPropertyBlock(Mpb); count++; }
            }
            return count;
        }

        private static bool HasCustom(IAnimal animal)
        {
            if (!Genetic(animal)) return false;
            foreach (var r in SkinApplier.GetAnimalRenderers(animal))
            {
                if (r == null || r.sharedMaterial == null || !r.sharedMaterial.HasProperty(ColorA)) continue;
                r.GetPropertyBlock(Mpb);
                return Custom(r, r.sharedMaterial, ColorA) || Custom(r, r.sharedMaterial, ColorB);
            }
            return false;
        }

        /// <summary>The animal has its own colour here (not the game's transparent black "unused").</summary>
        private static bool Custom(Renderer r, Material mat, int prop)
        {
            Color cur = Mpb.HasColor(prop) ? Mpb.GetColor(prop) : mat.GetColor(prop);
            Color b = (Color)Base(r, prop, cur);
            return b.a > 0.02f && Mathf.Max(b.r, Mathf.Max(b.g, b.b)) > 0.01f;
        }

        private static readonly int DiffuseId = TexSlots.PropId(TexSlots.Diffuse);
        private static readonly int PatternId = TexSlots.PropId(TexSlots.Pattern);
        private static readonly Dictionary<long, Vector2> Looks = new Dictionary<long, Vector2>();

        /// <summary>
        /// How saturated and bright the skin's pattern areas are (diffuse where the pattern mask is red), from a small
        /// sample, once per diffuse + pattern pair. (0.5, 0.5) if it can't be read.
        /// </summary>
        private static Vector2 PatternLook(Renderer r, Material mat)
        {
            Texture dif = Mpb.HasTexture(DiffuseId) ? Mpb.GetTexture(DiffuseId) : (mat.HasProperty(DiffuseId) ? mat.GetTexture(DiffuseId) : null);
            Texture pat = Mpb.HasTexture(PatternId) ? Mpb.GetTexture(PatternId) : (mat.HasProperty(PatternId) ? mat.GetTexture(PatternId) : null);
            if (dif == null) return new Vector2(0.5f, 0.5f);
            long key = ((long)dif.GetInstanceID() << 32) ^ (uint)(pat != null ? pat.GetInstanceID() : 0);
            Vector2 v;
            if (Looks.TryGetValue(key, out v)) return v;
            v = new Vector2(0.5f, 0.5f);
            try
            {
                var d = Read(dif, RenderTextureReadWrite.sRGB);
                var m = pat != null ? ColdFuzz.ReadLinear(pat, 64, 64) : null;
                if (d != null)
                {
                    float ws = 0, ss = 0, vs = 0;
                    for (int i = 0; i < d.Length; i++)
                    {
                        float w = m != null ? m[i].r / 255f : 1f;
                        if (w < 0.25f || d[i].a < 128) continue;
                        float h, sat, val;
                        Color.RGBToHSV(d[i], out h, out sat, out val);
                        ws += w; ss += sat * w; vs += val * w;
                    }
                    if (ws > 0.5f) v = new Vector2(ss / ws, vs / ws);
                }
            }
            catch { }
            Looks[key] = v;
            if (SkinModBase.Verbose) SkinModBase.Log.Msg("[Mating colours] Pattern of '" + dif.name + "': saturation " + v.x.ToString("0.00") + ", brightness " + v.y.ToString("0.00"));
            return v;
        }

        private static Color32[] Read(Texture src, RenderTextureReadWrite rw)
        {
            var rt = RenderTexture.GetTemporary(64, 64, 0, RenderTextureFormat.ARGB32, rw);
            var prev = RenderTexture.active;
            var t = new Texture2D(64, 64, TextureFormat.RGBA32, false, rw == RenderTextureReadWrite.Linear);
            try
            {
                Graphics.Blit(src, rt);
                RenderTexture.active = rt;
                t.ReadPixels(new Rect(0, 0, 64, 64), 0, 0);
                t.Apply(false, false);
                return t.GetPixels32();
            }
            catch { return null; }
            finally { RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt); UnityEngine.Object.Destroy(t); }
        }

        private static long Key(Renderer r, int prop) { return ((long)r.GetInstanceID() << 32) ^ (uint)prop; }

        /// <summary>The value under our last write (or the current one if someone else has set it since).</summary>
        private static Vector4 Base(Renderer r, int prop, Vector4 cur)
        {
            KeyValuePair<Vector4, Vector4> w;
            if (Written.TryGetValue(Key(r, prop), out w) && (w.Key - cur).sqrMagnitude < 1e-8f) return w.Value;
            return cur;
        }

        private static bool SetColour(Renderer r, Material mat, int prop, float k)
        {
            Color cur = Mpb.HasColor(prop) ? Mpb.GetColor(prop) : mat.GetColor(prop);
            Color baseC = (Color)Base(r, prop, cur);
            long key = Key(r, prop);
            if (k <= 0f)
            {
                if (!Written.ContainsKey(key)) return false;
                Written.Remove(key);
                Mpb.SetColor(prop, baseC);
                return true;
            }
            float h, s, v;
            Color.RGBToHSV(baseC, out h, out s, out v);
            // richer and brighter: saturation towards full, value lifted (dark colours a little, light ones a little more glow)
            s = Mathf.Clamp01(Mathf.Lerp(s, 1f, 0.45f * Mathf.Min(k, 1.5f)) + (k > 1.5f ? 0.1f : 0f));
            v = Mathf.Lerp(v, Mathf.Max(v, 1f), 0.25f * k) * (1f + 0.12f * k);
            var c = Color.HSVToRGB(h, s, v, true);
            c.a = baseC.a;
            Mpb.SetColor(prop, c);
            Written[key] = new KeyValuePair<Vector4, Vector4>(c, baseC);
            return true;
        }

        private static bool SetFloat(Renderer r, Material mat, int prop, float add)
        {
            float cur = Mpb.HasFloat(prop) ? Mpb.GetFloat(prop) : mat.GetFloat(prop);
            float b = Base(r, prop, new Vector4(cur, 0, 0, 0)).x;
            long key = Key(r, prop);
            if (add <= 0f)
            {
                if (!Written.ContainsKey(key)) return false;
                Written.Remove(key);
                Mpb.SetFloat(prop, b);
                return true;
            }
            float v = b + add;
            Mpb.SetFloat(prop, v);
            Written[key] = new KeyValuePair<Vector4, Vector4>(new Vector4(v, 0, 0, 0), new Vector4(b, 0, 0, 0));
            return true;
        }

        public static void Forget() { Amount.Clear(); Written.Clear(); Seen.Clear(); Looks.Clear(); }
    }
}
