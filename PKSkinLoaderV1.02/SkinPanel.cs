using MelonLoader;
using Newtonsoft.Json.Linq;
using PrehistoricKingdom;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PKSkinLoader
{
    /// <summary>
    /// The in-game skin panel (F6): browse custom skins, change their settings live, switch them on/off,
    /// and create new skins from any species' vanilla skin. Built with the game's own UI system and font.
    /// This file: opening and closing, the list of skins, saving, the new-skin routine. What you see is in SkinPanelViews.cs.
    /// </summary>
    internal static partial class SkinPanel
    {
        private const float W = 1280, H = 820, Top = 127, BodyH = 650;
        private const float LeftX = 12, LeftW = 236, MidX = 258, MidW = 502, RightX = 770, RightW = 498;

        private enum Mode { Browse, Wizard, Problems, Animal }

        private static GameObject _canvasGo;
        private static RectTransform _window, _left, _mid, _right, _rightTop, _rightBody, _tabs, _tabLine;
        private static TextMeshProUGUI _status, _toast;
        private static Button _reloadBtn, _compactBtn, _closeBtn;
        private static Animal _animal;
        private static float _animalPollAt;
        private static RectTransform _head, _nav, _grip;
        private static TextMeshProUGUI _title;
        private static Canvas _canvas;

        private static Mode _mode = Mode.Browse;
        private static List<BaseAnimalData> _species = new List<BaseAnimalData>();
        private static List<PanelEntry> _entries = new List<PanelEntry>();
        private static BaseAnimalData _selSpecies;   // null = all species
        private static string _selId;
        private static readonly Dictionary<SkinSource, Sprite> _cards = new Dictionary<SkinSource, Sprite>();

        // new-skin wizard
        private static BaseAnimalData _wzSpecies;
        private static int _wzBase = -1;
        private static string _wzName = "", _wzPack = "", _wzAuthor, _wzSearch = "";
        private static RectTransform _wzList;

        private static bool _busy;
        private static float _reloadAt = -1, _toastUntil;
        private static readonly Dictionary<RectTransform, string> _scrollKey = new Dictionary<RectTransform, string>();
        private static readonly Dictionary<RectTransform, float> _scrollRestore = new Dictionary<RectTransform, float>();
        private static string _wzDiffuse;
        private const float CompactW = RightW + 24;

        public static bool IsOpen { get { return _canvasGo != null && _canvasGo.activeSelf; } }

        // ================================================================== lifecycle

        public static void OnUpdate()
        {
            try
            {
                if (Config.PanelKey != null && Input.GetKeyDown(Config.PanelKey.Value) && !Typing()) Toggle();
                BloodlinesWatch();
                if (!IsOpen) return;

                if (_reloadAt > 0 && Time.unscaledTime >= _reloadAt) { _reloadAt = -1; SkinModBase.Reload(); }
                if (_toastUntil > 0 && Time.unscaledTime > _toastUntil && _toast != null) { _toast.text = ""; _toastUntil = 0; }
                ReleaseButtonFocus();
                if (_mode == Mode.Animal && Time.unscaledTime >= _animalPollAt)
                {
                    _animalPollAt = Time.unscaledTime + 0.3f;
                    var sel = SelectedAnimal();
                    if (!ReferenceEquals(sel, _animal)) { _animal = sel; RenderAnimal(); if (Config.PanelCompact.Value) RenderAnimalNav(); }
                }
                if (_scrollRestore.Count > 0)
                {
                    foreach (var kv in _scrollRestore)
                    {
                        var sr = kv.Key != null ? kv.Key.GetComponent<ScrollRect>() : null;
                        if (sr == null || sr.content == null) continue;
                        LayoutRebuilder.ForceRebuildLayoutImmediate(sr.content);
                        var p = sr.content.anchoredPosition;
                        sr.content.anchoredPosition = new Vector2(p.x, kv.Value);
                    }
                    _scrollRestore.Clear();
                }
            }
            catch (Exception ex) { SkinModBase.ErrorOnce("panel-update", "[Panel] " + ex); }
        }

        public static void OnReloaded()
        {
            foreach (var s in _cards.Values) if (s != null) UnityEngine.Object.Destroy(s);
            _cards.Clear();
            if (IsOpen && !_busy) Refresh();
        }

        // Creative Bloodlines: its windows sit where this panel does, so the panel steps aside while one is open and comes back after.
        private static bool _hiddenForBloodlines, _bloodlinesWasOpen;
        private static float _bloodlinesPollAt;

        private static void BloodlinesWatch()
        {
            if (Time.unscaledTime < _bloodlinesPollAt) return;
            _bloodlinesPollAt = Time.unscaledTime + 0.2f;
            if (!Bloodlines.Present) { _bloodlinesPollAt = Time.unscaledTime + 5f; return; }
            bool open = Bloodlines.AnyOpen();
            if (open && !_bloodlinesWasOpen && IsOpen) { _canvasGo.SetActive(false); _hiddenForBloodlines = true; }
            else if (!open && _bloodlinesWasOpen && _hiddenForBloodlines)
            {
                _hiddenForBloodlines = false;
                if (!IsOpen && _canvasGo != null) _canvasGo.SetActive(true);
            }
            _bloodlinesWasOpen = open;
        }

        private static void Toggle()
        {
            _hiddenForBloodlines = false;
            if (IsOpen) { _canvasGo.SetActive(false); return; }
            if (Bloodlines.Present && Bloodlines.AnyOpen()) { Bloodlines.CloseAll(); _bloodlinesWasOpen = false; }
            if (_canvasGo == null) Build();
            _canvasGo.SetActive(true);
            try
            {
                var n = SkinApplier.Nursery;
                var va = n != null && n.isActiveAndEnabled ? n.CurrentPreviewVirtualAnimalSafe() : null;
                if (va != null && va.OwnAD != null) { _species = SkinInjector.AllSpecies(); FollowNursery(va.OwnAD, va.skinIdx); return; }
            }
            catch { }
            Refresh();
        }

        /// <summary>Select the skin of the animal previewed in the nursery (so you edit what you're looking at).</summary>
        public static void FollowNursery(BaseAnimalData sp, int idx)
        {
            if (!IsOpen || sp == null || _busy || _mode == Mode.Wizard) return;
            try
            {
                if (_species.Count == 0) _species = SkinInjector.AllSpecies();
                var match = _species.FirstOrDefault(x => x.name == sp.name) ?? sp;
                var def = SkinInjector.DefFor(sp, idx);
                string id = def != null ? sp.name + "|" + def.Source.Location : VId(match, idx);
                if (_selId == id && _selSpecies != null && _selSpecies.name == sp.name) return;
                _selSpecies = match;
                _selId = id;
                _mode = Mode.Browse;
                Refresh();
            }
            catch (Exception ex) { SkinModBase.ErrorOnce("panel-follow", "[Panel] " + ex.Message); }
        }

        /// <summary>The game ignores keys while a UI element is selected; buttons shouldn't keep that focus.</summary>
        private static void ReleaseButtonFocus()
        {
            var es = EventSystem.current;
            if (es == null || es.currentSelectedGameObject == null) return;
            var go = es.currentSelectedGameObject;
            if (go.transform.IsChildOf(_canvasGo.transform) && go.GetComponent<TMP_InputField>() == null)
                es.SetSelectedGameObject(null);
        }

        private static bool Typing()
        {
            var es = EventSystem.current;
            if (es == null || es.currentSelectedGameObject == null) return false;
            var f = es.currentSelectedGameObject.GetComponent<TMP_InputField>();
            return f != null && f.isFocused;
        }

        private static void Toast(string msg, Color c, float seconds = 4f)
        {
            if (_toast == null) return;
            _toast.text = msg;
            _toast.color = c;
            _toastUntil = Time.unscaledTime + seconds;
        }

        private static void Saved(string error)
        {
            if (error != null) { Toast(error, Theme.Amber, 7f); return; }
            Toast("Saved - updating your animals...", Theme.GreenLight, 2.5f);
            _reloadAt = Time.unscaledTime + 0.15f;
        }

        /// <summary>
        /// Call before rebuilding a scrolling area: if it shows the same thing as before (same key),
        /// its scroll position is put back after the rebuild instead of jumping to the top.
        /// </summary>
        private static void KeepScroll(RectTransform region, string key)
        {
            var sr = region.GetComponent<ScrollRect>();
            string old;
            if (sr != null && sr.content != null && _scrollKey.TryGetValue(region, out old) && old == key)
                _scrollRestore[region] = sr.content.anchoredPosition.y;
            else _scrollRestore.Remove(region);
            _scrollKey[region] = key;
        }

        /// <summary>One skin in the small view, where arrows step through them.</summary>
        private class NavItem { public string Id, Name; public BaseAnimalData Species; }

        private static string VId(BaseAnimalData sp, int idx) { return "V|" + sp.name + "|" + idx; }

        private static bool ParseV(string id, out BaseAnimalData sp, out int idx)
        {
            sp = null; idx = -1;
            if (id == null || !id.StartsWith("V|")) return false;
            var parts = id.Split('|');
            if (parts.Length != 3 || !int.TryParse(parts[2], out idx)) return false;
            string n = parts[1];
            sp = _species.FirstOrDefault(x => x.name == n);
            return sp != null && idx >= 0 && idx < sp.skinsData.Count;
        }

        /// <summary>Custom skins in view, then (with a species picked) its vanilla skins.</summary>
        private static List<NavItem> NavItems()
        {
            var r = Visible.OrderBy(x => SkinFiles.SpeciesLabel(x.Species)).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .Select(x => new NavItem { Id = x.Id, Name = x.Name, Species = x.Species }).ToList();
            if (_selSpecies != null)
                foreach (var kv in SkinFiles.VanillaSkins(_selSpecies))
                    r.Add(new NavItem { Id = VId(_selSpecies, kv.Key), Name = kv.Value.skinName + " (vanilla)", Species = _selSpecies });
            return r;
        }

        private static string SkinVersion()
        {
            try { return typeof(SkinPanel).Assembly.GetCustomAttributes(typeof(MelonInfoAttribute), false).Cast<MelonInfoAttribute>().First().Version; }
            catch { return ""; }
        }

        private static void Show(Mode m)
        {
            if (m == Mode.Wizard && _mode != Mode.Wizard)
            {
                // Start from the species you're looking at, not whichever one the wizard had last time
                // (Psittacosaurus sp. went to Psittacosaurus mongoliensis that way).
                var cur = ViewedSpecies();
                if (cur != null && (_wzSpecies == null || _wzSpecies.name != cur.name)) { _wzSpecies = cur; _wzBase = -1; }
            }
            _mode = m;
            if (m == Mode.Wizard && _wzSpecies == null) _wzSpecies = _selSpecies ?? (_entries.Count > 0 ? _entries[0].Species : null);
            Render();
        }

        /// <summary>The species on screen right now: the picked species, the selected skin's, or the selected animal's.</summary>
        private static BaseAnimalData ViewedSpecies()
        {
            try
            {
                if (_mode == Mode.Animal && _animal != null && _animal.BaseData != null)
                    return _species.FirstOrDefault(x => x.name == _animal.BaseData.name) ?? _animal.BaseData;
                if (_selSpecies != null) return _selSpecies;
                BaseAnimalData vsp; int vidx;
                if (ParseV(_selId, out vsp, out vidx)) return vsp;
                var e = Selected;
                if (e != null) return e.Species;
            }
            catch { }
            return null;
        }

        // ================================================================== data

        private static void Refresh()
        {
            try
            {
                _species = SkinInjector.AllSpecies()
                    .GroupBy(s => s.name).Select(g => g.First())
                    .OrderBy(s => SkinFiles.SpeciesLabel(s), StringComparer.OrdinalIgnoreCase).ToList();
                _entries = SkinFiles.BuildEntries(_species);
                if (_selSpecies != null) _selSpecies = _species.FirstOrDefault(s => s.name == _selSpecies.name);
                if (_wzSpecies != null) _wzSpecies = _species.FirstOrDefault(s => s.name == _wzSpecies.name);
            }
            catch (Exception ex) { SkinModBase.Log.Error("[Panel] Could not read skins: " + ex); }
            Render();
        }

        private static PanelEntry Selected
        {
            get { return _selId == null ? null : _entries.FirstOrDefault(x => x.Id == _selId); }
        }

        private static IEnumerable<PanelEntry> Visible
        {
            get { return _entries.Where(x => _selSpecies == null || x.Species == _selSpecies); }
        }

        private static Sprite CardOf(PanelEntry e)
        {
            Sprite s;
            if (_cards.TryGetValue(e.Src, out s)) return s;
            try { s = TextureStore.Thumbnail(e.Def); } catch { s = null; }
            _cards[e.Src] = s;
            return s;
        }

        private static List<string> Problems()
        {
            var r = new List<string>();
            foreach (var f in Compat.Failed) r.Add("Game update: the '" + f + "' hook could not be applied (that feature is off).");
            r.AddRange(SkinScanner.Warnings);
            r.AddRange(TextureStore.Problems);
            return r.Distinct().ToList();
        }

        /// <summary>Species with custom skins, animals in the park or nursery, or vanilla tweaks.</summary>
        private static List<BaseAnimalData> ListedSpecies()
        {
            var names = new HashSet<string>(_entries.Select(x => x.Species.name));
            try
            {
                foreach (var a in SkinApplier.Known.ToList())
                {
                    try { if (a.BaseData != null) names.Add(a.BaseData.name); } catch { }
                }
            }
            catch { }
            try
            {
                var va = SkinApplier.Nursery != null ? SkinApplier.Nursery.CurrentPreviewVirtualAnimalSafe() : null;
                if (va != null && va.OwnAD != null) names.Add(va.OwnAD.name);
            }
            catch { }
            foreach (var sp in _species)
            {
                foreach (var kv in SkinFiles.VanillaSkins(sp))
                    if (!VanillaTweaks.Get(sp, kv.Value).Empty) { names.Add(sp.name); break; }
            }
            if (_selSpecies != null) names.Add(_selSpecies.name);
            return _species.Where(x => names.Contains(x.name)).ToList();
        }

        private static void FurExported(string err, string file)
        {
            if (err != null) { Toast(err, Theme.Amber, 9f); return; }
            SkinFiles.OpenFolder(Path.GetDirectoryName(file), file);
            Toast("Exported - white = fur, black = bare. The _guide picture shows the skin underneath.", Theme.GreenLight, 7f);
        }

        private static void PickFurMap(PanelEntry e, bool infant)
        {
            string f = FileDialog.OpenPng(infant ? "Choose the baby fur map (white = fur, black = bare)" : "Choose your fur map (white = fur, black = bare)",
                FurMaps.SpeciesDir(e.Species));
            if (f != null) Saved(FurMaps.UseForSkin(e, f, infant));
        }

        // ================================================================== one animal

        private static Animal SelectedAnimal()
        {
            try
            {
                var sel = Game.Selection;
                return sel != null ? sel.SingleSelected as Animal : null;
            }
            catch { return null; }
        }

        private static string SafeName(IAnimal a)
        {
            try { return string.IsNullOrEmpty(a.Name) ? "Unnamed" : a.Name; } catch { return "?"; }
        }

        private static void AnimalChanged(Action<AnimalTweak> change)
        {
            var a = _animal;
            if (a == null) return;
            AnimalTweaks.Change(a, change);
            SkinApplier.Refresh(a);
            Toast("Changed - it's kept when you save the park.", Theme.GreenLight, 3f);
            RenderAnimal();
        }

        /// <summary>For PanelApi: redraw the Animal view if it is showing.</summary>
        internal static void RedrawAnimal()
        {
            if (IsOpen && _mode == Mode.Animal) RenderAnimal();
        }

        /// <summary>For PanelApi: redraw the skin details if they are showing.</summary>
        internal static void RedrawSkin()
        {
            if (IsOpen && _mode == Mode.Browse && _canvasGo != null) RenderDetails();
        }

        private static void RenderSkinExtensions(Transform c, BaseAnimalData sp, int idx)
        {
            foreach (var ext in PanelApi.SkinSections.ToArray())
            {
                try { ext.Build(new PanelBuilder(c), sp, idx); }
                catch (Exception ex) { SkinModBase.ErrorOnce("ext-" + ext.Id, "[Panel] Section '" + ext.Id + "' failed: " + ex); }
            }
        }

        internal static void ExtToast(string msg, Color c) { Toast(msg, c, 3.5f); }

        private static bool HasIridescence(BaseAnimalData sp, SkinSource src)
        {
            if (src != null && (src.Files[TexSlots.Iridescence, 0] != null || src.Files[TexSlots.Iridescence, 1] != null)) return true;
            foreach (var kv in SkinFiles.VanillaSkins(sp))
            {
                var v = kv.Value.maleVariationData ?? kv.Value.femaleVariationData;
                try
                {
                    if (v != null && v.defaultVariationData != null && v.defaultVariationData.iridescenceMap != null
                        && v.defaultVariationData.iridescenceMap.RuntimeKeyIsValid()) return true;
                }
                catch { }
            }
            return false;
        }

        private static string FilesSummary(PanelEntry e)
        {
            var names = new[] { "diffuse", "normal", "extra", "pattern", "fur" };
            var have = new List<string>();
            for (int slot = 0; slot < TexSlots.Count; slot++)
            {
                if (e.Src.Files[slot, 0] == null && e.Src.Files[slot, 1] == null) continue;
                string n;
                if (slot == TexSlots.Iridescence) n = "iridescence";
                else if (slot == TexSlots.IridescenceGradient) n = "iridescence gradient";
                else if (TexSlots.IsInfant(slot)) n = "infant " + names[TexSlots.Kind(slot) - TexSlots.Diffuse];
                else n = names[TexSlots.Kind(slot) - TexSlots.Diffuse];
                if (e.Src.Files[slot, 0] != null && e.Src.Files[slot, 1] != null && e.Src.Files[slot, 0] != e.Src.Files[slot, 1]) n += " (male + female)";
                have.Add(n);
            }
            if (e.Src.ThumbnailPath != null && !e.Src.Legacy) have.Add("card");
            if (e.Src.Portraits.Count > 0) have.Add("portrait");
            return have.Count == 0 ? "none" : string.Join(", ", have.ToArray());
        }

        private static IEnumerator OpenTemplates(PanelEntry e)
        {
            if (_busy) yield break;
            _busy = true;
            Toast("Exporting templates for " + SkinFiles.SpeciesLabel(e.Species) + "...", Theme.TextDim, 30f);
            var it = Flatten(SkinDumper.ExportSpecies(e.Species));
            while (true)
            {
                bool more;
                try { more = it.MoveNext(); }
                catch (Exception ex) { SkinModBase.Log.Error("[Panel] " + ex); break; }
                if (!more) break;
                yield return it.Current;
            }
            _busy = false;
            int idx = 0;
            var baseSkin = e.Live != null ? e.Live.BaseSkin : null;
            if (baseSkin != null) idx = Math.Max(0, e.Species.skinsData.IndexOf(baseSkin));
            else { var v = SkinFiles.VanillaSkins(e.Species); if (v.Count > 0) idx = v[0].Key; }
            string dir = SkinDumper.TemplateDir(e.Species, idx);
            if (Directory.Exists(dir)) { SkinFiles.OpenFolder(dir, null); Toast("Templates opened in Explorer.", Theme.GreenLight); }
            else Toast("Templates could not be exported - see the console.", Theme.Amber, 7f);
        }

        /// <summary>Runs nested coroutines inside one (works whatever the coroutine runner supports).</summary>
        private static IEnumerator Flatten(IEnumerator e)
        {
            while (e.MoveNext())
            {
                var inner = e.Current as IEnumerator;
                if (inner != null)
                {
                    var f = Flatten(inner);
                    while (f.MoveNext()) yield return f.Current;
                }
                else yield return e.Current;
            }
        }

        private static void PickDiffuse()
        {
            string start = _wzDiffuse != null ? Path.GetDirectoryName(_wzDiffuse) : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            string f = FileDialog.OpenPng("Choose your diffuse texture", start);
            if (f != null) _wzDiffuse = f;
            RenderWizardForm();
        }

        private static IEnumerator CreateRoutine()
        {
            var sp = _wzSpecies;
            int baseIdx = _wzBase;
            string name = SkinFiles.CleanFolderName(_wzName);
            string pack = SkinFiles.CleanFolderName(_wzPack);
            string author = (_wzAuthor ?? "").Trim();
            if (sp == null || baseIdx < 0) yield break;
            if (name.Length == 0) { Toast("Give your skin a name first.", Theme.Amber); yield break; }
            if (Directory.Exists(SkinFiles.NewSkinFolder(sp, pack, name))) { Toast("There's already a skin called '" + name + "' there.", Theme.Amber); yield break; }

            _busy = true;
            RenderWizardForm();
            Toast(_wzDiffuse == null ? "Exporting " + SkinFiles.SpeciesLabel(sp) + " templates..." : "Creating...", Theme.TextDim, 60f);

            string own = _wzDiffuse;
            if (own == null)   // the base skin's diffuse comes from its exported templates
            {
                var it = Flatten(SkinDumper.ExportSpecies(sp));
                while (true)
                {
                    bool more;
                    try { more = it.MoveNext(); }
                    catch (Exception ex) { SkinModBase.Log.Error("[Panel] " + ex); break; }
                    if (!more) break;
                    yield return it.Current;
                }
            }

            string err = SkinFiles.CreateSkin(sp, baseIdx, pack.Length > 0 ? pack : null, name, author, own);
            _busy = false;
            if (err != null) { Toast(err, Theme.Amber, 8f); RenderWizardForm(); yield break; }

            string folder = SkinFiles.NewSkinFolder(sp, pack.Length > 0 ? pack : null, name);
            _wzName = "";
            _wzDiffuse = null;
            _mode = Mode.Browse;
            _selSpecies = sp;
            _selId = sp.name + "|" + SkinScanner.Rel(folder);
            SkinModBase.Reload();   // re-renders the panel
            if (!IsOpen) yield break;
            Refresh();
            string diffuse = Directory.GetFiles(folder, "diffuse*.png").FirstOrDefault();
            SkinFiles.OpenFolder(folder, diffuse);
            Toast("'" + name + "' created - it's in the nursery now. Paint the diffuse, save, press Reload.", Theme.GreenLight, 10f);
        }
    }
}
