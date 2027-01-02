using PrehistoricKingdom;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace PKSkinLoader
{
    /// <summary>
    /// Climate and seasonal coats: furry animals grow a thicker coat in cold habitats and in winter, and a thinner one in hot
    /// habitats and in summer. The habitat's biome tags set the base, the month adds on top (gradually, through the month).
    /// Works on top of skins and per-animal looks (it multiplies the fur length they set).
    /// </summary>
    internal static class ClimateCoats
    {
        private static readonly int LengthId = Shader.PropertyToID("_Length");
        private static readonly MaterialPropertyBlock Mpb = new MaterialPropertyBlock();

        // Fur length per biome tag (several tags = average). Boreal = thick winter-proof coat, Desert = short.
        private static readonly KeyValuePair<ClimateDatabase.Biome, float>[] BiomeFactors =
        {
            new KeyValuePair<ClimateDatabase.Biome, float>(ClimateDatabase.Biome.Boreal, 1.5f),
            new KeyValuePair<ClimateDatabase.Biome, float>(ClimateDatabase.Biome.Temperate, 1.15f),
            new KeyValuePair<ClimateDatabase.Biome, float>(ClimateDatabase.Biome.Coastal, 1.0f),
            new KeyValuePair<ClimateDatabase.Biome, float>(ClimateDatabase.Biome.Wetland, 0.95f),
            new KeyValuePair<ClimateDatabase.Biome, float>(ClimateDatabase.Biome.Grassland, 1.0f),
            new KeyValuePair<ClimateDatabase.Biome, float>(ClimateDatabase.Biome.Scrubland, 0.85f),
            new KeyValuePair<ClimateDatabase.Biome, float>(ClimateDatabase.Biome.Tropical, 0.75f),
            new KeyValuePair<ClimateDatabase.Biome, float>(ClimateDatabase.Biome.Desert, 0.65f),
        };

        // How much the seasons matter per biome tag (cold places have strong winters, the tropics barely any).
        private static readonly Dictionary<ClimateDatabase.Biome, float> SeasonAmount = new Dictionary<ClimateDatabase.Biome, float>
        {
            { ClimateDatabase.Biome.Boreal, 1.2f }, { ClimateDatabase.Biome.Temperate, 1f }, { ClimateDatabase.Biome.Coastal, 0.6f }, { ClimateDatabase.Biome.Wetland, 0.6f },
            { ClimateDatabase.Biome.Grassland, 0.8f }, { ClimateDatabase.Biome.Scrubland, 0.5f }, { ClimateDatabase.Biome.Tropical, 0.2f }, { ClimateDatabase.Biome.Desert, 0.3f },
        };

        // Coat per month, January..December on a northern map (shifted to fit the map's own winter): full winter coat Dec-Feb, shedding in spring, short in summer.
        private static readonly float[] MonthFactors = { 1.25f, 1.25f, 1.15f, 1.0f, 0.9f, 0.85f, 0.85f, 0.85f, 0.95f, 1.05f, 1.15f, 1.25f };

        private static readonly string[] MonthNames = { "January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December" };

        public static bool Enabled { get { return Config.ClimateCoats == null || Config.ClimateCoats.Value; } }
        private static float Strength { get { return Config.ClimateCoatStrength != null ? Mathf.Clamp(Config.ClimateCoatStrength.Value, 0f, 3f) : 1f; } }

        /// <summary>Where the last value came from, for the panel: "Boreal, winter" etc.</summary>
        public static string Describe(IAnimal animal, out float factor)
        {
            factor = 1f;
            var a = animal as Animal;
            if (a == null) return null;
            ClimateDatabase.Biome biomes = BiomesOf(a);
            factor = Factor(biomes);
            var names = new List<string>();
            foreach (var kv in BiomeFactors) if ((biomes & kv.Key) != 0) names.Add(kv.Key.ToString());
            string season = SeasonName();
            string map = MapName;
            if (map != null) map = map.Replace(" Climate", "");
            float temp = Temperature;
            return (names.Count > 0 ? string.Join(", ", names.ToArray()) : "no habitat") + (season != null ? ", " + season : "")
                + (map != null ? ", " + map + " map" : "") + (!float.IsNaN(temp) ? ", average " + TempText(temp) : "");
        }

        private static ClimateDatabase.Biome BiomesOf(Animal a)
        {
            try
            {
                var e = a.CurrentEnclosure;
                if (e != null && e.Stats != null) return e.Stats.Biomes;
            }
            catch { }
            return 0;
        }

        private static float MonthNow()
        {
            try
            {
                var t = Game.Time;
                if (t == null) return -1;
                return (int)t.MonthCurrent + Mathf.Clamp01(t.MonthProgress);
            }
            catch { return -1; }
        }

        // Update 18: every map climate has its own seasons (southern maps have winter in June-August, some only wet and dry seasons).
        private static PKWeatherContainerData _climate;
        private static float _midwinter;        // the middle of winter, as a month number (0 = January); MonthFactors shifts with it
        private static bool _noWinter;          // only wet/dry seasons: the calendar doesn't change coats

        private static string SeasonName()
        {
            float m = MonthNow();
            if (m < 0) return null;
            ReadMap();
            if (_climate == null) return null;
            switch (_climate.GetSeason((int)m % 12))
            {
                case PKWeatherDatabase.Season.Winter: return "winter";
                case PKWeatherDatabase.Season.Spring: return "spring";
                case PKWeatherDatabase.Season.Summer: return "summer";
                case PKWeatherDatabase.Season.Autumn: return "autumn";
                case PKWeatherDatabase.Season.WetSeason: return "wet season";
                case PKWeatherDatabase.Season.DrySeason: return "dry season";
                default: return null;
            }
        }

        /// <summary>Finds the middle of this climate's winter (or of its summer, half a year off), so the coat calendar fits the map.</summary>
        private static void ReadSeasons(PKWeatherContainerData c)
        {
            float wx = 0, wy = 0, sx = 0, sy = 0;
            int winters = 0, summers = 0;
            for (int i = 0; i < 12; i++)
            {
                // months on a circle, so December and January are neighbours
                float angle = i / 12f * Mathf.PI * 2f, x = Mathf.Cos(angle), y = Mathf.Sin(angle);
                var s = c.GetSeason(i);
                if (s == PKWeatherDatabase.Season.Winter) { wx += x; wy += y; winters++; }
                else if (s == PKWeatherDatabase.Season.Summer) { sx += x; sy += y; summers++; }
            }
            _noWinter = false;
            if (winters > 0 && winters < 12) _midwinter = Mathf.Repeat(Mathf.Atan2(wy, wx) / (Mathf.PI * 2f) * 12f, 12f);
            else if (winters == 12) _midwinter = c.name.IndexOf("Southern", StringComparison.OrdinalIgnoreCase) >= 0 ? 6f : 0f;   // seasons not filled in
            else if (summers > 0 && summers < 12) _midwinter = Mathf.Repeat(Mathf.Atan2(sy, sx) / (Mathf.PI * 2f) * 12f + 6f, 12f);
            else _noWinter = true;
        }

        /// <summary>The time of year's part: 1.25 in the middle of winter, 0.85 in summer, changing gradually.</summary>
        private static float SeasonFactor(float m)
        {
            ReadMap();
            if (m < 0 || _noWinter) return 1f;
            float s = Mathf.Repeat(m - _midwinter, 12f);
            int i = (int)s % 12;
            return Mathf.Lerp(MonthFactors[i], MonthFactors[(i + 1) % 12], s - Mathf.Floor(s));
        }

        /// <summary>The coat multiplier for these biome tags right now (1 = the skin's normal coat).</summary>
        public static float Factor(ClimateDatabase.Biome biomes)
        {
            float b = 0, amount = 0; int n = 0;
            foreach (var kv in BiomeFactors)
                if ((biomes & kv.Key) != 0) { b += kv.Value; amount += SeasonAmount[kv.Key]; n++; }
            if (n == 0) { b = 1f; amount = 0.8f; } else { b /= n; amount /= n; }

            float m = MonthNow();
            float season = SeasonFactor(m);
            float total = b * (1f + (season - 1f) * amount) * MapFactor(m);
            float temp = Temperature;
            if (!float.IsNaN(temp)) total = Heat(total, temp);
            return 1f + (total - 1f) * Strength;
        }

        /// <summary>
        /// The air temperature has the last word: from 15 degrees up a thicker coat fades away (gone at 25), above 25 the coat
        /// gets thinner, below freezing a bit thicker. So a desert winter at 27 degrees doesn't grow a winter coat.
        /// </summary>
        private static float Heat(float total, float t)
        {
            if (total > 1f) total = 1f + (total - 1f) * Mathf.Clamp01((25f - t) / 10f);
            if (t > 25f) total *= Mathf.Lerp(1f, 0.85f, Mathf.Clamp01((t - 25f) / 10f));
            if (t < 0f) total *= 1f + 0.15f * Mathf.Clamp01(-t / 20f);
            return total;
        }

        /// <summary>
        /// The map's average air temperature at this time of year, in degrees C (the climate's own yearly curve). Not the live
        /// temperature: that goes up and down with day, night and weather, and coats shouldn't. NaN if unknown.
        /// </summary>
        public static float Temperature
        {
            get
            {
                if (!MapOn) return float.NaN;
                ReadMap();
                float m = MonthNow();
                if (_climate == null || _climate.BaseTemperature == null || m < 0) return float.NaN;
                float t = PKWeatherContainerData.EvaluateYear(_climate.BaseTemperature, m - 0.5f);   // the game's own formula
                return float.IsNaN(t) || t < -80f || t > 70f ? float.NaN : t;
            }
        }

        private static string TempText(float t)
        {
            try { return PKTextUtility.GetTemperatureText(t, true, false); } catch { return Mathf.RoundToInt(t) + " C"; }
        }

        // ------------------------------------------------------------------ the map's climate and weather

        private static string _mapName;
        private static float[] _snowShare;       // per month: how much of the map's weather is snow (0..1)
        private static float _mapBase = 1f;
        private static float _nextMapCheck;

        private static bool MapOn { get { return Config.MapClimate == null || Config.MapClimate.Value; } }

        /// <summary>Reads the map's weather table (once per map): how snowy it is per month, and its climate name.</summary>
        private static void ReadMap()
        {
            if (Time.realtimeSinceStartup < _nextMapCheck) return;
            _nextMapCheck = Time.realtimeSinceStartup + 5f;
            try
            {
                var w = Game.WeatherManager;
                var c = w != null ? HarmonyLib.Traverse.Create(w).Field("climate").GetValue<PKWeatherContainerData>() : null;   // Update 18: was "CurrentWeather"
                if (c == null || (c == _climate && c.name == _mapName)) return;
                _climate = c;
                _mapName = c.name;
                ReadSeasons(c);
                _snowShare = new float[12];
                float year = 0;
                // Update 18: no more month tables. Each weather has a likelihood curve over the year (months 0..11).
                if (c.Weathers != null)
                    for (int month = 0; month < 12; month++)
                    {
                        float all = 0, snow = 0;
                        foreach (var cw in c.Weathers)
                        {
                            if (cw == null || cw.Weather == null) continue;
                            float p = cw.GetLikelihood(month);
                            all += p;
                            if (cw.Weather.weatherType == PKWeatherDatabase.WeatherType.Snow) snow += p;
                        }
                        _snowShare[month] = all > 0 ? snow / all : 0;
                        year += _snowShare[month];
                    }
                year /= 12f;
                string n = c.name.ToLowerInvariant();
                float named = n.Contains("arctic") || n.Contains("cold") || n.Contains("boreal") || n.Contains("polar") ? 0.1f
                            : n.Contains("hot") || n.Contains("desert") || n.Contains("tropic") || n.Contains("arid") ? -0.1f : 0f;
                _mapBase = 1f + year + named;     // Arctic ~1.3, Temperate Hot 0.9
                SkinModBase.Log.Msg("[Coats] Map climate '" + c.name + "': " + Mathf.RoundToInt(year * 100) + "% snowy weather over the year, coats x" + _mapBase.ToString("0.00")
                    + (_noWinter ? ", no winter (wet/dry seasons)." : ", middle of winter: " + MonthNames[Mathf.RoundToInt(_midwinter) % 12] + "."));
            }
            catch { }
        }

        /// <summary>The map's part: its climate, its snowy months, and snow falling right now.</summary>
        private static float MapFactor(float month)
        {
            if (!MapOn) return 1f;
            ReadMap();
            if (_snowShare == null) return 1f;
            float f = _mapBase;
            if (month >= 0)
            {
                int i = (int)month % 12;
                float t = month - Mathf.Floor(month);
                f *= 1f + 0.3f * Mathf.Lerp(_snowShare[i], _snowShare[(i + 1) % 12], t);   // snowy months: a bit more
            }
            try { var w = Game.WeatherManager; if (w != null) f *= 1f + 0.15f * Mathf.Clamp01(w.CurrentSnowIntensity); } catch { }
            return f;
        }

        public static string MapName { get { return MapOn ? _mapName : null; } }

        // What we last wrote per renderer, so re-applying doesn't stack: (value we wrote, the value before us)
        private static readonly Dictionary<int, KeyValuePair<float, float>> Written = new Dictionary<int, KeyValuePair<float, float>>();

        /// <summary>
        /// Multiplies the fur length on the animal's renderers. If the length is still the one we wrote last time, the
        /// remembered value under it is used, so applying again doesn't stack.
        /// </summary>
        public static void Apply(IAnimal animal)
        {
            var a = animal as Animal;
            if (a == null) return;
            bool on = EnabledFor(animal);
            if (!on && !Touched(animal)) return;
            float factor = on ? Factor(BiomesOf(a)) : 1f;           // off: back to the normal coat
            LastFactor[animal] = factor;
            float fuzz = on && WinterFuzzOn ? Mathf.Clamp01((factor - FuzzStart) / (FuzzFull - FuzzStart)) : 0f;
            Texture2D fuzzMap = null;
            AnimalSkinVariationAsset fuzzVar = null;
            foreach (var r in SkinApplier.GetAnimalRenderers(animal))
            {
                if (r == null) continue;
                if (HandleFuzz(animal, r, fuzz, ref fuzzMap, ref fuzzVar)) continue;
                var mat = r.sharedMaterial;
                if (mat == null || !mat.HasProperty(LengthId)) continue;
                if (mat.name.IndexOf("TessellationOff", StringComparison.OrdinalIgnoreCase) >= 0) continue;   // bald: nothing to grow (yet)
                r.GetPropertyBlock(Mpb);
                float cur = Mpb.HasFloat(LengthId) ? Mpb.GetFloat(LengthId) : mat.GetFloat(LengthId);
                int id = r.GetInstanceID();
                KeyValuePair<float, float> w;
                float baseLen = Written.TryGetValue(id, out w) && Mathf.Abs(w.Key - cur) < 1e-5f ? w.Value : cur;   // still our value: use the base under it
                if (baseLen <= 0.0001f) continue;          // no fur here
                float v = baseLen * factor;
                Mpb.SetFloat(LengthId, v);
                r.SetPropertyBlock(Mpb);
                Written[id] = new KeyValuePair<float, float>(v, baseLen);
            }
            if (Written.Count > 20000) Written.Clear();
        }

        // ------------------------------------------------------------------ keeping up with the seasons

        private static readonly Dictionary<IAnimal, float> LastFactor = new Dictionary<IAnimal, float>(RefEq<IAnimal>.Instance);
        private static List<IAnimal> _queue = new List<IAnimal>();
        private static int _pos;
        private static float _nextTick;

        /// <summary>
        /// Every frame from the mod: once a second it looks at a few animals, and redoes a coat only if it should be noticeably
        /// different by now. (Otherwise a coat would wait until the game redraws the animal's skin.)
        /// </summary>
        public static void Tick()
        {
            if (Time.unscaledTime < _nextTick) return;
            _nextTick = Time.unscaledTime + 1f;
            try
            {
                if (_pos >= _queue.Count)
                {
                    _queue = new List<IAnimal>(SkinApplier.Known);
                    _pos = 0;
                    if (LastFactor.Count > SkinApplier.Known.Count + 64)
                        foreach (var k in new List<IAnimal>(LastFactor.Keys)) if (!SkinApplier.Known.Contains(k)) LastFactor.Remove(k);
                }
                for (int n = 0; n < 20 && _pos < _queue.Count; n++)
                {
                    var animal = _queue[_pos++];
                    var a = animal as Animal;
                    float last;
                    if (a == null || !LastFactor.TryGetValue(animal, out last) || !EnabledFor(animal)) continue;
                    if (Mathf.Abs(Factor(BiomesOf(a)) - last) > 0.02f) Apply(animal);
                }
            }
            catch (Exception ex) { SkinModBase.ErrorOnce("coats-tick", "[Coats] " + ex.Message); }
        }

        // ------------------------------------------------------------------ winter fuzz on bald species

        private static bool WinterFuzzOn { get { return Config.WinterFuzz == null || Config.WinterFuzz.Value; } }
        private const float FuzzStart = 1.12f, FuzzFull = 1.55f;   // coat factor where fuzz starts / is full
        private static readonly int FurId = TexSlots.PropId(TexSlots.Fur);
        private static readonly int InfantFurId = TexSlots.PropId(TexSlots.Fur + TexSlots.InfantOffset);
        private static readonly int DroopId = Shader.PropertyToID("_DroopDirection");
        private static readonly int DroopageId = Shader.PropertyToID("_Droopage");
        // renderers wearing winter fuzz: id -> we switched its fur layer on (so we switch it off again)
        private static readonly Dictionary<int, bool> Fuzzed = new Dictionary<int, bool>();

        /// <summary>The adult fur mask is the game's empty one (a bald species), or the fur layer is off altogether.</summary>
        private static bool IsBald(Material mat, Texture current)
        {
            if (mat == null) return false;
            if (FurMaterials.IsFurOff(mat)) return true;
            if (!mat.HasProperty(FurId)) return false;
            var t = current ?? mat.GetTexture(FurId);
            return t == null || t.name.IndexOf("Empty", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Winter fuzz for one renderer. True if this renderer is a (formerly) bald one we look after.</summary>
        private static bool HandleFuzz(IAnimal animal, Renderer r, float amount, ref Texture2D map, ref AnimalSkinVariationAsset v)
        {
            int id = r.GetInstanceID();
            bool ours = Fuzzed.ContainsKey(id);
            var mat = r.sharedMaterial;
            if (mat == null || !mat.HasProperty(LengthId)) return false;
            r.GetPropertyBlock(Mpb);
            Texture cur = Mpb.HasTexture(FurId) ? Mpb.GetTexture(FurId) : null;
            if (!ours)
            {
                if (amount <= 0f) { if (MixedOn.Remove(id)) { Mpb.SetTexture(FurId, mat.HasProperty(FurId) ? (mat.GetTexture(FurId) ?? FurStore.Bald) : FurStore.Bald); r.SetPropertyBlock(Mpb); } return false; }
                if (cur != null && !IsBald(mat, cur) && !MixedOn.Contains(id) && cur != mat.GetTexture(FurId)) return false;   // a skin or setting gave it fur
                if (!FurMaterials.IsFurOff(mat) && !FurMaterials.IsConverted(mat) && !IsBald(mat, null))
                {
                    // A furry species: if its own coat is sparse, add winter fuzz where it has none (the length still changes as usual).
                    // A scaly skin of a species that also has a feathered/furry skin: in the cold it grows that skin's coat.
                    var borrowed = ColdFuzz.Steps(FluffySiblingFur(animal), amount);
                    if (borrowed != null) { Mpb.SetTexture(FurId, borrowed); r.SetPropertyBlock(Mpb); MixedOn.Add(id); return false; }
                    if (map == null) map = MapFor(animal, ref v);
                    var mix = map != null ? ColdFuzz.Mixed4(mat.GetTexture(FurId), map, amount) : null;
                    if (mix != null) { Mpb.SetTexture(FurId, mix); r.SetPropertyBlock(Mpb); MixedOn.Add(id); }
                    return false;
                }
                if (!IsBald(FurMaterials.IsConverted(mat) ? null : mat, cur) && !FurMaterials.IsConverted(mat)) return false;
            }
            else if (cur != null && !cur.name.StartsWith("PKSkin winter") && !IsBald(mat, cur)) { Fuzzed.Remove(id); return false; }   // a fur setting took over (e.g. Baby fuzz)

            if (amount <= 0f)
            {
                // warm again: back to bald
                bool converted;
                Fuzzed.TryGetValue(id, out converted);
                Fuzzed.Remove(id);
                if (converted) FurMaterials.Restore(r);
                r.GetPropertyBlock(Mpb);
                var orig = r.sharedMaterial;
                if (orig != null && orig.HasProperty(FurId)) Mpb.SetTexture(FurId, orig.GetTexture(FurId) ?? FurStore.Bald);
                if (orig != null && orig.HasProperty(InfantFurId) && Mpb.HasTexture(InfantFurId) && Mpb.GetTexture(InfantFurId) != null
                    && Mpb.GetTexture(InfantFurId).name.StartsWith("PKSkin winter")) Mpb.SetTexture(InfantFurId, orig.GetTexture(InfantFurId) ?? FurStore.Bald);
                if (orig != null && orig.HasProperty(LengthId)) Mpb.SetFloat(LengthId, orig.GetFloat(LengthId));
                r.SetPropertyBlock(Mpb);
                return true;
            }

            if (map == null) map = MapFor(animal, ref v);
            if (map == null) return false;

            bool needConvert = FurMaterials.IsFurOff(mat);
            if (needConvert) FurMaterials.AddFurLayer(r);
            if (!ours) Fuzzed[id] = needConvert;
            else if (needConvert) Fuzzed[id] = true;
            mat = r.sharedMaterial;
            r.GetPropertyBlock(Mpb);
            Mpb.SetTexture(FurId, map);
            // babies of bald species have no fur map: without one the shader reads default grey (enormous spiky fur)
            Texture inf = Mpb.HasTexture(InfantFurId) ? Mpb.GetTexture(InfantFurId) : (mat.HasProperty(InfantFurId) ? mat.GetTexture(InfantFurId) : null);
            if (SkinApplier.NoFur(inf)) Mpb.SetTexture(InfantFurId, map);
            float baseLen = mat.HasProperty(LengthId) ? mat.GetFloat(LengthId) : 1f;
            if (baseLen <= 0.0001f) baseLen = FurMaterials.HadFur(mat) ? 0.1f : 1f;   // fur feature with length 0 (Pachycephalosaurus): tuned for very short fur
            Mpb.SetFloat(LengthId, baseLen * SizeScale(r) * FuzzLength * (0.35f + 0.65f * amount));
            if (!Mpb.HasVector(DroopId) || ((Vector3)Mpb.GetVector(DroopId)).sqrMagnitude < 0.0001f) Mpb.SetVector(DroopId, ColdFuzz.DefaultDroop(map));
            float dr = Mpb.HasFloat(DroopageId) ? Mpb.GetFloat(DroopageId) : (mat.HasProperty(DroopageId) ? mat.GetFloat(DroopageId) : 0.5f);
            if (dr < 0.05f) Mpb.SetFloat(DroopageId, 0.5f);
            r.SetPropertyBlock(Mpb);
            return true;
        }

        private static readonly HashSet<int> MixedOn = new HashSet<int>();

        /// <summary>The adult fur map of another skin of this species with feathers or fur, if this skin is scaly; else null.</summary>
        private static Texture FluffySiblingFur(IAnimal animal)
        {
            try
            {
                var data = animal.BaseData; int idx = animal.CurrentSkinIDX;
                if (data == null || idx < 0 || idx >= data.skinsData.Count) return null;
                var mine = data.skinsData[idx];
                if (mine == null || mine.skinInteguments != AnimalSkinData.SkinIntegument.Scales) return null;
                foreach (var s in data.skinsData)
                {
                    if (s == null || s == mine || s.skinInteguments == AnimalSkinData.SkinIntegument.Scales) continue;
                    if (SkinInjector.IsOurs(s)) continue;
                    var sv = s.maleVariationData ?? s.femaleVariationData;
                    var t = sv != null ? FurStore.Adult(sv) : null;
                    if (t != null) return t;
                }
            }
            catch { }
            return null;
        }

        private static Texture2D MapFor(IAnimal animal, ref AnimalSkinVariationAsset v)
        {
            BaseAnimalData data = null; int idx = 0;
            try { data = animal.BaseData; idx = animal.CurrentSkinIDX; } catch { }
            if (v == null && data != null && idx >= 0 && idx < data.skinsData.Count)
            {
                var skin = data.skinsData[idx];
                v = skin.maleVariationData ?? skin.femaleVariationData;
            }
            return ColdFuzz.For(animal, data, v);
        }

        /// <summary>
        /// The fur layer's length doesn't scale with the animal: length 1 suits a Brachiosaurus but turns a Psittacosaurus
        /// into a pom-pom. So fuzz length follows the square root of the body length (Brachiosaurus about 1).
        /// </summary>
        private static float SizeScale(Renderer r)
        {
            var b = r.bounds;
            return SizeScale(Mathf.Max(b.size.x, b.size.z));
        }

        internal static float SizeScale(float len)
        {
            return Mathf.Clamp(0.21f * Mathf.Sqrt(Mathf.Max(0.1f, len)), 0.08f, 1.5f);
        }

        private static float FuzzLength { get { return Config.WinterFuzzLength != null ? Mathf.Clamp(Config.WinterFuzzLength.Value, 0.1f, 3f) : 1f; } }

        /// <summary>For the panel: how much winter fuzz this animal has now (0..1), or -1 if it isn't a bald one.</summary>
        public static float FuzzAmount(IAnimal animal)
        {
            var a = animal as Animal;
            if (a == null || !WinterFuzzOn) return -1;
            foreach (var r in SkinApplier.GetAnimalRenderers(animal))
                if (r != null && Fuzzed.ContainsKey(r.GetInstanceID()))
                    return Mathf.Clamp01((Factor(BiomesOf(a)) - FuzzStart) / (FuzzFull - FuzzStart));
            return -1;
        }

        /// <summary>Seasonal coat for this animal: its own choice, else its skin's, else the setting.</summary>
        public static bool EnabledFor(IAnimal animal)
        {
            try
            {
                var own = AnimalTweaks.Get(animal);
                if (own != null && own.SeasonalCoat.HasValue) return own.SeasonalCoat.Value;
                var data = animal.BaseData; int idx = animal.CurrentSkinIDX;
                var def = SkinInjector.DefFor(data, idx);
                if (def != null && def.Source.SeasonalCoat.HasValue) return def.Source.SeasonalCoat.Value;
                if (def == null) { var vt = VanillaTweaks.For(data, idx); if (vt != null && vt.SeasonalCoat.HasValue) return vt.SeasonalCoat.Value; }
            }
            catch { }
            return Enabled;
        }

        /// <summary>We changed something on this animal earlier (so switching off has something to undo).</summary>
        private static bool Touched(IAnimal animal)
        {
            foreach (var r in SkinApplier.GetAnimalRenderers(animal))
            {
                if (r == null) continue;
                int id = r.GetInstanceID();
                if (Written.ContainsKey(id) || Fuzzed.ContainsKey(id) || MixedOn.Contains(id)) return true;
            }
            return false;
        }

        /// <summary>Puts the length back to what it was before (when the setting is switched off).</summary>
        private static void Undo(IAnimal animal)
        {
            foreach (var r in SkinApplier.GetAnimalRenderers(animal))
            {
                if (r == null) continue;
                KeyValuePair<float, float> w;
                if (!Written.TryGetValue(r.GetInstanceID(), out w)) continue;
                r.GetPropertyBlock(Mpb);
                if (Mpb.HasFloat(LengthId) && Mathf.Abs(Mpb.GetFloat(LengthId) - w.Key) < 1e-5f) { Mpb.SetFloat(LengthId, w.Value); r.SetPropertyBlock(Mpb); }
                Written.Remove(r.GetInstanceID());
            }
        }
    }
}
