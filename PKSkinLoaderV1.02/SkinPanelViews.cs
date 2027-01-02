using MelonLoader;
using Newtonsoft.Json.Linq;
using PrehistoricKingdom;
using System;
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
    /// Everything you see in the F6 panel: the frame (title bar, tabs, the three columns) and what's in each tab.
    /// SkinPanel.cs has the rest: opening and closing, the list of skins, saving and the new-skin routine.
    /// Explanations are tips (they show when the mouse rests on a control); warnings and problems stay visible.
    /// </summary>
    internal static partial class SkinPanel
    {
        // ================================================================== frame

        private const float HeadH = 50, TabsTop = 58, TabsH = 54;

        private static void Build()
        {
            UI.FindGameFont();

            _canvasGo = new GameObject("PKSkinPanel", typeof(RectTransform));
            _canvasGo.layer = 5;
            UnityEngine.Object.DontDestroyOnLoad(_canvasGo);
            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            _canvasGo.AddComponent<GraphicRaycaster>();

            // soft shadow + window
            var shadow = UI.Box(_canvasGo.transform, "Shadow", new Color(0, 0, 0, 0.45f), Theme.Round);
            var win = UI.Box(_canvasGo.transform, "Window", Theme.Body, Theme.Round);
            _window = win.rectTransform;
            _canvas = canvas;
            _window.anchorMin = _window.anchorMax = new Vector2(0.5f, 0.5f);
            _window.pivot = new Vector2(0, 1);   // top-left: resizing keeps the title bar where it is
            _window.sizeDelta = new Vector2(W, H);
            float sc = Mathf.Clamp(Config.PanelScale.Value, 0.5f, 1.3f);
            _window.localScale = new Vector3(sc, sc, 1);
            _window.anchoredPosition = new Vector2(-W * sc / 2, H * sc / 2);
            shadow.rectTransform.SetParent(_window, false);
            UI.Fill(shadow.rectTransform, -6, -4, -6, -10);
            shadow.transform.SetAsFirstSibling();
            shadow.raycastTarget = false;

            // title bar (rounded top, square bottom) - drag it to move the window
            var head = UI.Box(_window, "Header", Theme.Header, Theme.RoundTop);
            _head = head.rectTransform;
            var drag = head.gameObject.AddComponent<EventTrigger>();
            var e = new EventTrigger.Entry { eventID = EventTriggerType.Drag };
            e.callback.AddListener(d =>
            {
                var pd = d as PointerEventData;
                if (pd != null) _window.anchoredPosition += pd.delta / Mathf.Max(0.01f, canvas.scaleFactor);
            });
            drag.triggers.Add(e);

            _title = UI.Text(head.transform, "", 20, Theme.Text, true);
            UI.Place(_title.rectTransform, 20, 0, 330, HeadH);
            _title.enableWordWrapping = false;

            _closeBtn = UI.SquareButton(head.transform, Theme.IconClose, () => _canvasGo.SetActive(false), "Close (" + Config.PanelKey.Value + ")");
            _reloadBtn = UI.SquareButton(head.transform, Theme.IconReload, () => SkinModBase.Reload(), "Reload all skins (" + Config.ReloadKey.Value + ")");
            _compactBtn = UI.SquareButton(head.transform, Theme.IconCompact, () =>
            {
                Config.PanelCompact.Value = !Config.PanelCompact.Value;
                if (Config.PanelCompact.Value && _mode != Mode.Animal) _mode = Mode.Browse;
                MelonPreferences.Save();
                Render();
            }, "Small or full view. The small one shows only the settings, so you can see your animals.");

            _tabs = UI.Rect("Tabs", _window);
            var line = UI.Box(_window, "TabLine", Color.white, null);
            line.raycastTarget = false;
            _tabLine = line.rectTransform;

            _left = UI.Box(_window, "Left", Theme.Inset, Theme.Round).rectTransform;
            _mid = UI.Box(_window, "Middle", Theme.Inset, Theme.Round).rectTransform;
            _right = UI.Box(_window, "Right", Theme.Inset, Theme.Round).rectTransform;
            _rightTop = UI.Rect("Top", _right);      // stays in place: picture, buttons, tabs
            _rightBody = UI.Rect("Body", _right);    // scrolls: the open tab's cards
            _nav = UI.Box(_window, "Nav", Theme.Inset, Theme.Round).rectTransform;

            // resize grip (bottom-right): drag to make the whole panel smaller or bigger
            var grip = UI.Box(_window, "Resize", Theme.Head, Theme.Round);
            _grip = grip.rectTransform;
            var gl = UI.Text(grip.transform, "=", 22, Theme.Text, true, TextAlignmentOptions.Center);
            UI.Fill(gl.rectTransform, 0, 0, 0, 0);
            gl.rectTransform.localRotation = Quaternion.Euler(0, 0, -45);
            UI.Tip(grip, "Drag to make the panel bigger or smaller.");
            var gt = grip.gameObject.AddComponent<EventTrigger>();
            var ge = new EventTrigger.Entry { eventID = EventTriggerType.Drag };
            ge.callback.AddListener(d =>
            {
                var pd = d as PointerEventData;
                if (pd == null) return;
                float s = _window.localScale.x;
                float wNow = (Config.PanelCompact.Value ? CompactW : W);
                float grow = (pd.delta.x - pd.delta.y) / Mathf.Max(0.01f, _canvas.scaleFactor) / (wNow + H);
                s = Mathf.Clamp(s * (1f + grow), 0.5f, 1.3f);
                _window.localScale = new Vector3(s, s, 1);
            });
            gt.triggers.Add(ge);
            var gu = new EventTrigger.Entry { eventID = EventTriggerType.PointerUp };
            gu.callback.AddListener(d => { Config.PanelScale.Value = (float)Math.Round(_window.localScale.x, 2); MelonPreferences.Save(); });
            gt.triggers.Add(gu);

            _status = UI.Text(_window, "", 14, Theme.TextDim);
            _status.enableWordWrapping = false;
            _toast = UI.Text(_window, "", 15, Theme.GreenLight, true, TextAlignmentOptions.MidlineRight);
            _toast.enableWordWrapping = false;
            TipBox.Build((RectTransform)_canvasGo.transform);
            LayoutFrame();
        }

        /// <summary>Positions the frame for full or compact view.</summary>
        private static void LayoutFrame()
        {
            bool compact = Config.PanelCompact.Value;
            float w = compact ? CompactW : W;
            _window.sizeDelta = new Vector2(w, H);
            UI.Place(_head, 0, 0, w, HeadH);
            _title.text = compact ? "SKINS" : "CUSTOM SKINS  <size=14><color=#b5c1ce>" + SkinVersion() + "</color></size>";
            UI.Place((RectTransform)_closeBtn.transform, w - 46, 8, 34, 34);
            UI.Place((RectTransform)_compactBtn.transform, w - 88, 8, 34, 34);
            UI.Place((RectTransform)_reloadBtn.transform, w - 130, 8, 34, 34);
            UI.Place(_tabs, 12, TabsTop, w - 24, TabsH);
            UI.Place(_tabLine, 0, TabsTop + TabsH, w, 3);

            bool wide = !compact && _mode == Mode.Problems;
            _left.gameObject.SetActive(!compact && !wide);
            _mid.gameObject.SetActive(!compact);
            _right.gameObject.SetActive(!wide);
            _nav.gameObject.SetActive(compact);
            _status.gameObject.SetActive(!compact);
            if (compact)
            {
                UI.Place(_nav, 12, Top, RightW, 44);
                UI.Place(_right, 12, Top + 52, RightW, BodyH - 52);
                UI.Place(_toast.rectTransform, 18, Top + BodyH + 6, w - 36 - 40, 32);
            }
            else
            {
                UI.Place(_left, LeftX, Top, LeftW, BodyH);
                UI.Place(_mid, wide ? LeftX : MidX, Top, wide ? W - 24 : MidW, BodyH);
                UI.Place(_right, RightX, Top, RightW, BodyH);
                UI.Place(_status.rectTransform, 18, Top + BodyH + 6, 520, 32);
                UI.Place(_toast.rectTransform, 546, Top + BodyH + 6, W - 546 - 18 - 40, 32);
            }
            UI.Place(_grip, w - 34, H - 34, 26, 26);
        }

        /// <summary>The right column: a part that stays (height top) and a scrolling part below it. Returns the scrolling content.</summary>
        private static RectTransform RightColumn(float top, string scrollKey)
        {
            float h = Config.PanelCompact.Value ? BodyH - 52 : BodyH;
            UI.Clear(_rightTop);
            UI.Place(_rightTop, 0, 0, RightW, top);
            UI.Place(_rightBody, 0, top, RightW, h - top - 4);
            KeepScroll(_rightBody, scrollKey);
            UI.Clear(_rightBody);
            ScrollRect sr;
            return UI.Scroll(_rightBody, 10, new RectOffset(14, 16, 12, 14), out sr);
        }

        private static void RenderTabs()
        {
            UI.Clear(_tabs);
            bool compact = Config.PanelCompact.Value;
            int problems = Problems().Count;
            float x = 0;
            Action<string, Sprite, Mode, string, bool> tab = (label, icon, mode, tip, warn) =>
            {
                var b = UI.FolderTab(_tabs, label, icon, _mode == mode, () =>
                {
                    if (_mode == mode) return;
                    if (mode == Mode.Animal) _animal = SelectedAnimal();
                    Show(mode);
                }, tip, warn);
                UI.Place((RectTransform)b.transform, x, 0, 136, TabsH);
                x += 140;
            };
            tab("Skins", Theme.IconSkins, Mode.Browse, "Your custom skins, and the game's own skins of a species.", false);
            tab("Animal", Theme.IconAnimal, Mode.Animal, "Give one animal in your park its own look.", false);
            if (compact) return;
            tab("New skin", Theme.IconNew, Mode.Wizard, "Make a new skin, starting from one of the game's skins.", false);
            tab(problems > 0 ? "Problems (" + problems + ")" : "Problems", Theme.IconProblem, Mode.Problems, problems > 0 ? "Something is wrong with a skin or a game update. Click to read it." : "Every skin loaded cleanly.", problems > 0);
        }

        private static void Render()
        {
            if (_canvasGo == null) return;
            try
            {
                int texCount;
                long bytes = TextureStore.MemoryBytes(out texCount);
                _status.text = _entries.Count(x => !x.Src.Disabled) + " custom skins on, ~" + (bytes / (1024 * 1024)) + " MB video memory";

                LayoutFrame();
                RenderTabs();

                if (_species.Count == 0)
                {
                    UI.Clear(_left); UI.Clear(_mid); UI.Clear(_nav);
                    var hint = Config.PanelCompact.Value ? RightColumn(0, "none") : null;
                    if (hint == null)
                    {
                        RightColumn(0, "none");
                        ScrollRect sr;
                        hint = UI.Scroll(_mid, 8, new RectOffset(18, 18, 18, 18), out sr);
                    }
                    UI.Para(hint, "Load a park first", 22, Theme.Text, true);
                    UI.Para(hint, "The skin panel needs the game's animal list, which loads with a park.", 16, Theme.TextDim);
                    return;
                }

                if (Config.PanelCompact.Value)
                {
                    if (_mode == Mode.Animal) { RenderAnimalNav(); RenderAnimal(); }
                    else { RenderNav(); RenderDetails(); }
                    return;
                }
                switch (_mode)
                {
                    case Mode.Browse: RenderSpecies(); RenderGrid(); RenderDetails(); break;
                    case Mode.Wizard: RenderWizardSpecies(); RenderWizardBases(); RenderWizardForm(); break;
                    case Mode.Problems: RenderProblems(); break;
                    case Mode.Animal: RenderSpecies(); RenderAnimal(); break;
                }
            }
            catch (Exception ex) { SkinModBase.Log.Error("[Panel] " + ex); }
        }

        private static void RenderNav()
        {
            UI.Clear(_nav);
            var list = NavItems();
            if (list.Count == 0) return;
            if (_selId == null || !list.Any(x => x.Id == _selId)) _selId = list[0].Id;
            int i = list.FindIndex(x => x.Id == _selId);
            Action<int> go = d => { _selId = list[(i + d + list.Count) % list.Count].Id; RenderNav(); RenderDetails(); };
            var prev = UI.SquareButton(_nav, Theme.IconLeft, () => go(-1), "Previous skin");
            UI.Place((RectTransform)prev.transform, 5, 5, 34, 34);
            var next = UI.SquareButton(_nav, Theme.IconRight, () => go(1), "Next skin");
            UI.Place((RectTransform)next.transform, RightW - 39, 5, 34, 34);
            var e = list[i];
            var t = UI.Text(_nav, e.Name + "  <size=14><color=#dde1e6>" + SkinFiles.SpeciesLabel(e.Species) + "  " + (i + 1) + "/" + list.Count + "</color></size>",
                18, Theme.Text, true, TextAlignmentOptions.Center);
            UI.Place(t.rectTransform, 48, 0, RightW - 96, 44);
            t.enableWordWrapping = false;
        }

        // ------------------------------------------------------------------ left: species with custom skins

        private static void RenderSpecies()
        {
            KeepScroll(_left, "species");
            UI.Clear(_left);
            ScrollRect sr;
            var c = UI.Scroll(_left, 2, new RectOffset(8, 12, 8, 8), out sr);
            SpeciesButton(c, "All species", _entries.Count, _selSpecies == null && _mode == Mode.Browse, () => { _selSpecies = null; _mode = Mode.Browse; Render(); });
            foreach (var sp in ListedSpecies())
            {
                var s = sp;
                int count = _entries.Count(x => x.Species == s);
                SpeciesButton(c, SkinFiles.SpeciesLabel(s), count, _selSpecies == s && _mode == Mode.Browse, () =>
                {
                    _selSpecies = s; _mode = Mode.Browse;
                    var items = NavItems();
                    if (!items.Any(x => x.Id == _selId) && items.Count > 0) _selId = items[0].Id;
                    Render();
                });
            }
        }

        private static void SpeciesButton(Transform parent, string label, int count, bool selected, Action click)
        {
            var b = UI.Button(parent, "", selected ? Theme.Blue : Theme.ListItem, click);
            UI.Shape(b, Theme.Pill);
            UI.Size(b, 36);
            var name = UI.Text(b.transform, label, 15, Theme.Text, selected);
            UI.Fill(name.rectTransform, 14, 0, 40, 0);
            name.enableWordWrapping = false;
            var n = UI.Text(b.transform, count.ToString(), 14, count > 0 || selected ? Theme.Text : Theme.TextMuted, true, TextAlignmentOptions.MidlineRight);
            UI.Fill(n.rectTransform, 0, 0, 14, 0);
            UI.Tip(b, null, name);
        }

        // ------------------------------------------------------------------ middle: skin cards

        private static void RenderGrid()
        {
            KeepScroll(_mid, "grid|" + (_selSpecies != null ? _selSpecies.name : "*"));
            UI.Clear(_mid);
            ScrollRect sr;
            var c = UI.Scroll(_mid, 10, new RectOffset(14, 14, 12, 14), out sr);
            var list = Visible.OrderBy(x => SkinFiles.SpeciesLabel(x.Species)).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();

            UI.Heading(c, (_selSpecies == null ? "Custom skins" : SkinFiles.SpeciesLabel(_selSpecies) + ": custom skins") + " (" + list.Count + ")",
                _selSpecies == null ? "Pick a species on the left to see and change its vanilla skins too." : null);
            var nav = NavItems();
            if (nav.Count > 0 && (_selId == null || !nav.Any(x => x.Id == _selId))) _selId = nav[0].Id;
            if (list.Count == 0) UI.Para(c, "None yet. Click the New skin tab to make one.", 15, Theme.TextDim);
            else
            {
                var grid = Grid(c, 148, 190, 3);
                foreach (var e in list)
                {
                    var entry = e;
                    string sub = _selSpecies == null ? SkinFiles.SpeciesLabel(e.Species) : (e.Author != null ? "by " + e.Author : e.Src.Legacy ? "flat files" : "");
                    string st = e.Src.Disabled ? "<color=#ff9a94>switched off</color>" : e.Wearing > 0 ? "<color=#a6ee7f>" + e.Wearing + " in park</color>" : "";
                    var b = SkinCard(grid, CardOf(e), e.Name, sub, st, e.Id == _selId, () => { _selId = entry.Id; RenderGrid(); RenderDetails(); });
                    if (!e.Src.Disabled) continue;
                    var dim = UI.Box(b.transform, "Off", new Color(0, 0, 0, 0.6f), Theme.Round);
                    UI.Place(dim.rectTransform, 7, 7, 134, 120);
                    dim.raycastTarget = false;
                    var off = UI.Text(dim.transform, "OFF", 20, Theme.Text, true, TextAlignmentOptions.Center);
                    UI.Fill(off.rectTransform, 0, 0, 0, 0);
                }
            }
            if (_selSpecies == null) return;

            UI.Heading(c, "Vanilla skins", "You can change how the game's own skins look: fur, droop, iridescence. Only in your game; the game's files stay untouched.");
            var vg = Grid(c, 148, 190, 3);
            foreach (var kv in SkinFiles.VanillaSkins(_selSpecies))
            {
                var sp = _selSpecies; int idx = kv.Key; var skin = kv.Value;
                string id = VId(sp, idx);
                bool tweaked = !VanillaTweaks.Get(sp, skin).Empty;
                int wearing = SkinApplier.CountWearing(sp, idx);
                SkinCard(vg, skin.skinThumbnail, skin.skinName, tweaked ? "<color=#f2c063>changed</color>" : "vanilla",
                    wearing > 0 ? "<color=#a6ee7f>" + wearing + " in park</color>" : "", id == _selId, () => { _selId = id; RenderGrid(); RenderDetails(); });
            }
        }

        private static RectTransform Grid(Transform c, float w, float h, int columns, float gap = 10)
        {
            var grid = UI.Rect("Grid", c);
            var g = grid.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(w, h);
            g.spacing = new Vector2(gap, gap);
            g.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            g.constraintCount = columns;
            return grid;
        }

        /// <summary>A picture with a name and up to two small lines under it; the selected one has a blue frame.</summary>
        private static Button SkinCard(Transform grid, Sprite picture, string title, string line1, string line2, bool selected, Action click)
        {
            var b = UI.Button(grid, "", selected ? Theme.Blue : Theme.Card, click);
            UI.Outline(b, Theme.RoundRing, selected ? Theme.BlueLight : Theme.Head);
            var pic = UI.Picture(b.transform, picture, Theme.Track);
            UI.Place(pic.rectTransform, 7, 7, 134, 120);
            pic.raycastTarget = false;
            var name = UI.Text(b.transform, title, 15, Theme.Text, true, TextAlignmentOptions.MidlineLeft);
            UI.Place(name.rectTransform, 10, 129, 130, 23);
            name.enableWordWrapping = false;
            float y = 151;
            foreach (var l in new[] { line1, line2 })
            {
                if (string.IsNullOrEmpty(l)) continue;
                var t = UI.Text(b.transform, l, 13, Theme.TextDim, false, TextAlignmentOptions.MidlineLeft);
                UI.Place(t.rectTransform, 10, y, 130, 18);
                t.enableWordWrapping = false;
                y += 17;
            }
            UI.Tip(b, null, name);
            return b;
        }

        // ------------------------------------------------------------------ right: what stays at the top

        private const float SkinHead = 186;

        /// <summary>Picture, name and three lines of info; returns the row for the buttons under them.</summary>
        private static RectTransform RightHead(Sprite picture, string title, List<string> lines, string tip)
        {
            var pic = UI.Picture(_rightTop, picture, Theme.Track);
            UI.Place(pic.rectTransform, 14, 12, 84, 84);
            var name = UI.Text(_rightTop, title, 21, Theme.Text, true, TextAlignmentOptions.MidlineLeft);
            UI.Place(name.rectTransform, 110, 8, RightW - 124, 32);
            name.enableWordWrapping = false;
            name.raycastTarget = true;
            UI.Tip(name, tip, name);
            for (int i = 0; i < lines.Count && i < 3; i++)
            {
                var t = UI.Text(_rightTop, lines[i], 14, Theme.TextDim, false, TextAlignmentOptions.MidlineLeft);
                UI.Place(t.rectTransform, 110, 39 + i * 19, RightW - 124, 20);
                t.enableWordWrapping = false;
                t.raycastTarget = true;
                UI.Tip(t, null, t);
            }
            var tools = UI.Rect("Tools", _rightTop);
            UI.Place(tools, 14, 104, RightW - 28, 34);
            var h = tools.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 8; h.childForceExpandWidth = false; h.childForceExpandHeight = true;
            h.childControlWidth = true; h.childControlHeight = true;
            return tools;
        }

        /// <summary>A button that's as wide as its text (more when there's room).</summary>
        private static Button Tool(Transform row, string label, Color color, Action click, string tip)
        {
            var b = UI.Button(row, label, color, click, 14);
            UI.Fit(b, 1);
            UI.Tip(b, tip);
            return b;
        }

        private static void SubTabs(IList<string> names, string open, Action<string> pick)
        {
            var row = UI.Rect("SubTabs", _rightTop);
            UI.Place(row, 14, SkinHead - 38, RightW - 28, 35);
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 4; h.childForceExpandWidth = false; h.childForceExpandHeight = true;
            h.childControlWidth = true; h.childControlHeight = true;
            foreach (var n in names)
            {
                string name = n;
                UI.Fit(UI.FolderTab(row, name, null, name == open, () => { if (name != open) pick(name); }, null), 1);
            }
            var line = UI.Box(_rightTop, "Line", Color.white, null);
            line.raycastTarget = false;
            UI.Place(line.rectTransform, 14, SkinHead - 3, RightW - 28, 3);
        }

        private static RectTransform Row(Transform c, float height = 34)
        {
            var row = UI.Rect("Row", c);
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 8; h.childForceExpandWidth = false; h.childForceExpandHeight = true;
            h.childControlWidth = true; h.childControlHeight = true;
            UI.Size(row, height);
            return row;
        }

        private static void LabeledSlider(Transform c, string label, float min, float max, float value, string fmt, Action<float> release, string tip = null)
        {
            var row = Row(c, 32);
            var t = UI.Text(row, label, 15, Theme.Text);
            UI.Size(t, -1, 130);
            var s = UI.Slider(row, min, max, value, fmt, null, release);
            s.gameObject.GetComponent<LayoutElement>().flexibleWidth = 1;
            if (tip != null) UI.Tip(row, tip);
        }

        /// <summary>A text on the left and a button on the right, e.g. "Changed by you [Reset]".</summary>
        private static void TextAndButton(Transform c, string text, string button, Color color, Action click, string tip)
        {
            var row = Row(c, 32);
            var t = UI.Text(row, text, 14, Theme.TextDim);
            t.enableWordWrapping = false;
            UI.Size(t, -1).flexibleWidth = 1;
            var b = UI.Button(row, button, color, click, 14);
            UI.Fit(b, 0);
            UI.Tip(row, tip, t);
        }

        // ------------------------------------------------------------------ right: a skin's settings

        private static string _skinTab = "Skin";

        private static void RenderDetails()
        {
            var e = Selected;
            BaseAnimalData vsp; int vidx;
            bool vanilla = false;
            if (e == null) vanilla = ParseV(_selId, out vsp, out vidx); else { vsp = null; vidx = -1; }
            if (e == null && !vanilla)
            {
                UI.Para(RightColumn(0, "details|"), "Select a skin", 20, Theme.Text, true);
                return;
            }
            var names = new List<string> { "Skin", "Fur", "Seasons" };
            if (PanelApi.SkinSections.Count > 0) names.Add("More");     // sections added by other mods
            if (vanilla && !HasIridescence(vsp, null)) names.Remove("Skin");
            if (!names.Contains(_skinTab)) _skinTab = names[0];
            var c = RightColumn(SkinHead, "details|" + _selId + "|" + _skinTab);
            if (vanilla) VanillaHead(vsp, vidx); else SkinHeader(e);
            SubTabs(names, _skinTab, n => { _skinTab = n; RenderDetails(); });
            if (_skinTab == "More") RenderSkinExtensions(c, vanilla ? vsp : e.Species, vanilla ? vidx : e.Slot);
            else if (vanilla) VanillaTab(c, vsp, vidx);
            else SkinTab(c, e);
        }

        private static void SkinHeader(PanelEntry e)
        {
            var src = e.Src;
            var lines = new List<string>();
            lines.Add(SkinFiles.SpeciesLabel(e.Species) + (e.Author != null ? ", by " + e.Author : ""));
            lines.Add(src.Pack != null ? "Pack: " + (src.PackName ?? src.Pack) + (src.PackVersion != null ? " v" + src.PackVersion : "") : "Files: " + FilesSummary(e));
            lines.Add(src.Disabled ? "<color=#ff9a94>Switched off</color>" : e.Wearing > 0 ? "<color=#a6ee7f>" + e.Wearing + " in this park</color>" : "None in this park");
            var tools = RightHead(CardOf(e), e.Name, lines, "Your files: " + FilesSummary(e) + (e.Slot >= 0 ? "\nSkin slot #" + e.Slot : "") + (src.Legacy ? " (flat files)" : "")
                + "\nSettings are saved in " + (src.Legacy ? src.LegacyName + ".json" : "skin.json") + " and applied straight away.");
            Tool(tools, "Open folder", Theme.Button, () =>
                SkinFiles.OpenFolder(SkinFiles.FolderOf(src), src.Legacy ? e.Def.FileFor(TexSlots.Diffuse, true) : null), "Opens this skin's folder in Explorer.");
            Tool(tools, "Templates", Theme.Button, () => MelonCoroutines.Start(OpenTemplates(e)), "Exports the game's own textures of this species, to paint over.");
            var gap = UI.Text(tools, src.Disabled ? "Off" : "On", 15, Theme.Text, true, TextAlignmentOptions.MidlineRight);
            UI.Size(gap, -1, 44);
            UI.Tip(UI.Switch(tools, !src.Disabled, () =>
            {
                string err = SkinFiles.SetEnabled(src, src.Disabled);
                if (err == null && src.Disabled && SkinFiles.UnderscoreFolder(src) != null)
                    _selId = e.Species.name + "|" + src.Location.Replace("/_", "/").TrimStart('_');
                Saved(err);
            }), "Switches this skin on or off. Its files stay where they are.");
        }

        private static void SkinTab(Transform c, PanelEntry e)
        {
            var src = e.Src;
            var bv = SkinFiles.BaseVariation(e);
            if (_skinTab == "Fur")
            {
                FurCard(c, e.Species, src.FurCoverage, src.FurLength, src.FurAge, false,
                    v => Saved(SkinFiles.SetSetting(src, "furCoverage", v == null ? null : new JValue(v))),
                    v => Saved(SkinFiles.SetSetting(src, "furLength", v == null ? null : new JValue(Math.Round(v.Value, 2)))),
                    v => Saved(SkinFiles.SetSetting(src, "furAge", v == null ? null : new JValue(v))));
                DroopCard(c, src.FuzzDroopiness, bv != null ? bv.adultFuzzDroopiness : Vector3.zero,
                    v => Saved(SkinFiles.SetSetting(src, "fuzzDroopiness", v == null ? null : new JArray(v.Value.x, v.Value.y, v.Value.z))));
                FurMapCard(c, e);
                return;
            }
            if (_skinTab == "Seasons")
            {
                SeasonalCard(c, e.Species, src.SeasonalCoat, false, v => Saved(SkinFiles.SetSetting(src, "seasonalCoat", v == null ? null : new JValue(v.Value))));
                MatingCard(c, src.MatingDisplay, false, v => Saved(SkinFiles.SetSetting(src, "matingDisplay", v == null ? null : new JValue(v.Value))));
                AgeCard(c, src.OldAge, null, v => Saved(SkinFiles.SetSetting(src, "oldAge", v == null ? null : new JValue(v.Value))));
                return;
            }

            // ---- base skin
            var card = UI.Card(c, "Base skin", "Everything you didn't paint comes from here: normal map, fur, crests and spikes (cut-outs).");
            AnimalSkinData current = e.Live != null ? e.Live.BaseSkin : null;
            var bg = Grid(card, 102, 124, 4, 6);
            BaseCard(bg, null, "Automatic", src.Base == null, () => Saved(SkinFiles.SetSetting(src, "base", null)));
            foreach (var kv in SkinFiles.VanillaSkins(e.Species))
            {
                var skin = kv.Value;
                bool sel = src.Base != null && (current != null ? ReferenceEquals(current, skin)
                           : string.Equals(src.Base, skin.skinName, StringComparison.OrdinalIgnoreCase) || src.Base == kv.Key.ToString());
                BaseCard(bg, skin.skinThumbnail, skin.skinName, sel, () => Saved(SkinFiles.SetSetting(src, "base", skin.skinName)));
            }

            // ---- pattern
            bool ownPattern = src.Files[TexSlots.Pattern, 0] != null || src.Files[TexSlots.Pattern, 1] != null;
            card = UI.Card(c, "Pattern", "The pattern is what the colour sliders, random colours and mutations paint on.");
            string[] pmodes = { null, "diffuse", "base", "solid", "none" };
            int psel = Array.IndexOf(pmodes, src.PatternMode); if (psel < 0) psel = 0;
            UI.Segmented(card, new[] { "Automatic", "From diffuse", "Base skin", "Whole body", "None" }, psel,
                i => Saved(SkinFiles.SetSetting(src, "pattern", pmodes[i] == null ? null : new JValue(pmodes[i]))), 32, new[]
                {
                    ownPattern ? "Uses your pattern.png." : "Makes it from your diffuse.", "Makes it from your diffuse.", "Uses the base skin's pattern.", "The colours cover the whole body.", "The colour sliders do nothing."
                });
            string gen = SkinFiles.GeneratedPatternFor(e);
            if (gen != null)
            {
                var row = Row(card);
                Tool(row, "Show generated pattern", Theme.Button, () => SkinFiles.OpenFolder(Path.GetDirectoryName(gen), gen), "Opens the pattern the mod made, in Explorer.");
                if (!ownPattern) Tool(row, "Use it as pattern.png", Theme.Button, () => Saved(SkinFiles.UseGeneratedPattern(e)), "Copies it into your skin, so you can paint on it.");
            }

            // ---- cut-outs
            card = UI.Card(c, "Cut-outs", "Transparent parts of the diffuse hide model parts (crests, spikes, feathers).");
            string[] cmodes = { "auto", "base", "own" };
            UI.Segmented(card, new[] { "Automatic", "Base skin", "Your diffuse" }, Math.Max(0, Array.IndexOf(cmodes, src.Cutout)),
                i => Saved(SkinFiles.SetSetting(src, "cutout", i == 0 ? null : new JValue(cmodes[i]))), 32,
                new[] { "Yours if you painted any, otherwise the base skin's.", "Always the base skin's.", "Always the transparent parts of your diffuse." });

            // ---- iridescence (only for species that have it)
            if (!HasIridescence(e.Species, src)) return;
            float baseStrength = bv != null && bv.defaultVariationData != null ? bv.defaultVariationData.iridescenceStrength : 1f;
            IridescenceCard(c, "Like base skin", "On or off is decided when an animal is created; strength changes right away.", src.Iridescence, src.IridescenceStrength, baseStrength,
                v => Saved(SkinFiles.SetSetting(src, "iridescence", v == null ? null : new JValue(v.Value))),
                v => Saved(SkinFiles.SetSetting(src, "iridescenceStrength", v == null ? null : new JValue(Math.Round(v.Value, 2)))));
        }

        private static void VanillaHead(BaseAnimalData sp, int idx)
        {
            var skin = sp.skinsData[idx];
            var t = VanillaTweaks.Get(sp, skin);
            int wearing = SkinApplier.CountWearing(sp, idx);
            var lines = new List<string>
            {
                SkinFiles.SpeciesLabel(sp) + ", vanilla skin",
                t.Empty ? "Unchanged" : "<color=#f2c063>Changed by you</color>",
                wearing > 0 ? "<color=#a6ee7f>" + wearing + " in this park</color>" : "None in this park"
            };
            var tools = RightHead(skin.skinThumbnail, skin.skinName, lines,
                "Your changes are saved in UserData/PKSkinLoader/vanilla-tweaks.json. Saves and game files are not changed; remove the mod and these skins are vanilla again.");
            Tool(tools, "Make a custom skin from it", Theme.Green, () =>
            {
                _wzSpecies = sp; _wzBase = idx;
                if (Config.PanelCompact.Value) { Config.PanelCompact.Value = false; MelonPreferences.Save(); }
                Show(Mode.Wizard);
            }, "To change its textures: starts a new skin as a copy of this one.");
            if (!t.Empty)
                Tool(tools, "Reset to vanilla", Theme.Red, () => Saved(VanillaTweaks.Change(sp, skin, x => { x.Droop = null; x.Iridescence = null; x.IridescenceStrength = null; x.FurLength = null; x.FurCoverage = null; x.FurAge = null; x.SeasonalCoat = null; x.MatingDisplay = null; x.OldAge = null; })), "Takes back all your changes to this skin.");
        }

        private static void VanillaTab(Transform c, BaseAnimalData sp, int idx)
        {
            var skin = sp.skinsData[idx];
            var t = VanillaTweaks.Get(sp, skin);
            var bv = skin.maleVariationData ?? skin.femaleVariationData;
            if (_skinTab == "Fur")
            {
                FurCard(c, sp, t.FurCoverage, t.FurLength, t.FurAge, false,
                    v => Saved(VanillaTweaks.Change(sp, skin, x => x.FurCoverage = v)),
                    v => Saved(VanillaTweaks.Change(sp, skin, x => x.FurLength = v.HasValue ? (float?)(float)Math.Round(v.Value, 2) : null)),
                    v => Saved(VanillaTweaks.Change(sp, skin, x => x.FurAge = v)));
                DroopCard(c, t.Droop, bv != null ? bv.adultFuzzDroopiness : Vector3.zero, v => Saved(VanillaTweaks.Change(sp, skin, x => x.Droop = v)));
                var map = UI.Card(c, "Fur map", "Black and white picture: white = fur, black = bare. To use your own, make a custom skin from this one.");
                TextAndButton(map, "The skin's own map", "Export", Theme.Button, () => { string f; FurExported(FurMaps.ExportVanilla(sp, skin, t.FurCoverage, out f), f); }, "Saves the map as a picture and opens its folder.");
                return;
            }
            if (_skinTab == "Seasons")
            {
                SeasonalCard(c, sp, t.SeasonalCoat, false, v => Saved(VanillaTweaks.Change(sp, skin, x => x.SeasonalCoat = v)));
                MatingCard(c, t.MatingDisplay, false, v => Saved(VanillaTweaks.Change(sp, skin, x => x.MatingDisplay = v)));
                AgeCard(c, t.OldAge, null, v => Saved(VanillaTweaks.Change(sp, skin, x => x.OldAge = v)));
                return;
            }
            float baseStrength = bv != null && bv.defaultVariationData != null ? bv.defaultVariationData.iridescenceStrength : 1f;
            IridescenceCard(c, "Like vanilla", "Changes right away, for every animal wearing this skin.", t.Iridescence, t.IridescenceStrength, baseStrength,
                v => Saved(VanillaTweaks.Change(sp, skin, x => x.Iridescence = v)),
                v => Saved(VanillaTweaks.Change(sp, skin, x => x.IridescenceStrength = v.HasValue ? (float?)(float)Math.Round(v.Value, 2) : null)));
        }

        // ------------------------------------------------------------------ cards shared by skins, vanilla skins and single animals

        private static void IridescenceCard(Transform c, string asBase, string tip, bool? on, float? strength, float baseStrength, Action<bool?> set, Action<float?> setStrength)
        {
            var card = UI.Card(c, "Iridescence", tip);
            UI.Segmented(card, new[] { asBase, "On", "Off" }, on == null ? 0 : on.Value ? 1 : 2, i => set(i == 0 ? (bool?)null : i == 1), 32);
            LabeledSlider(card, "Strength", 0f, 1f, strength ?? baseStrength, "0.00", v => setStrength(v), "How strong the shimmer is.");
            if (strength != null) TextAndButton(card, "Strength changed by you", "Reset", Theme.Button, () => setStrength(null), "Back to the skin's own strength.");
        }

        private static void FurCard(Transform c, BaseAnimalData sp, string coverage, float? length, string age, bool animal,
                                    Action<string> setCoverage, Action<float?> setLength, Action<string> setAge)
        {
            bool? capable = null;
            try
            {
                foreach (var a in SkinApplier.Known.ToList())
                {
                    BaseAnimalData d;
                    try { d = a.BaseData; } catch { continue; }
                    if (d == null || d.name != sp.name) continue;
                    capable = SkinApplier.CanHaveFur(a);
                    break;
                }
            }
            catch { }
            var card = UI.Card(c, "Coat", "Give bald adults the baby's fuzz or a whole coat, or make fuzzy ones bald.");
            if (capable == false) UI.Para(card, "Experiment: this species normally has no fur. If Whole body looks broken, pick Skin's own again.", 14, Theme.Amber);
            string[] modes = { null, "baby", "body", "none" };
            UI.Segmented(card, new[] { "Skin's own", "Baby fuzz", "Whole body", "Bald" }, Math.Max(0, Array.IndexOf(modes, coverage)), i => setCoverage(modes[i]), 32,
                new[] { "The coat the skin came with.", "Grown-ups keep the baby's fuzz.", "A full coat." + (capable == false ? " Switches the game's fur feature on for this species." : ""), "No fur at all." });
            LabeledSlider(card, "Length", 0f, 3f, length ?? 1f, "0.00", v => setLength(Math.Abs(v - 1f) < 0.005f ? (float?)null : v), "How long the fur is. Changes right away.");
            if (length != null) TextAndButton(card, "Length changed by you", "Reset", Theme.Button, () => setLength(null), "Back to the normal length.");
            string[] vals = { null, "young", "grown" };
            UI.Segmented(card, new[] { animal ? "Like its skin" : "All ages", "Babies only", "Grown-ups only" }, Math.Max(0, Array.IndexOf(vals, age)), i => setAge(vals[i]), 32,
                new[] { animal ? "Follows the setting of its skin." : "Every age has the coat.", "Fluffy babies that slowly grow out of their coat.", "Bald babies that slowly grow into their coat." });
        }

        private static void DroopCard(Transform c, Vector3? own, Vector3 normal, Action<Vector3?> set)
        {
            var card = UI.Card(c, "Fur droop", "How fur and fuzz hang. Up / down is the one you'll see most.");
            Vector3 d = own ?? normal;
            Action<int, float> change = (axis, v) => { var cur = d; cur[axis] = (float)Math.Round(v, 1); set(cur); };
            LabeledSlider(card, "Up / down", -50f, 50f, d.y, "0.0", v => change(1, v));
            LabeledSlider(card, "Sideways", -50f, 50f, d.x, "0.0", v => change(0, v));
            LabeledSlider(card, "Front / back", -50f, 50f, d.z, "0.0", v => change(2, v));
            if (own != null) TextAndButton(card, "Droop changed by you", "Reset", Theme.Button, () => set(null), "Back to how it hung before.");
        }

        /// <summary>Seasonal coat: thicker in the cold and in winter, thinner in the heat (and winter fuzz on bald species).</summary>
        private static void SeasonalCard(Transform c, BaseAnimalData sp, bool? value, bool animal, Action<bool?> set, string now = null)
        {
            var card = UI.Card(c, "Seasonal coat", "A thicker coat in cold habitats and in winter, a thinner one in the heat.");
            UI.Segmented(card, new[] { animal ? "Like its skin" : "Default (" + (ClimateCoats.Enabled ? "on" : "off") + ")", "On", "Off" }, value == null ? 0 : value.Value ? 1 : 2,
                i => set(i == 0 ? (bool?)null : i == 1), 32);
            if (now != null) UI.Para(card, now, 14, Theme.TextDim);
            if (animal || sp == null) return;

            // winter fuzz map (bald species), shared by every skin of the species
            var map = UI.Card(c, "Winter fuzz map", "For bald species: where the winter fuzz grows. White = fuzz, black = bare. Shared by every skin of this species.");
            UI.Para(map, FurMaps.WinterState(sp), 14, Theme.TextDim);
            var r = Row(map);
            Tool(r, "Export", Theme.Button, () => { string f; FurExported(FurMaps.ExportWinter(sp, out f), f); }, "Saves the map as a picture, so you can paint over it.");
            Tool(r, "Use my map...", Theme.Button, () =>
            {
                string f = FileDialog.OpenPng("Choose your winter fuzz map (white = fuzz, black = bare)", FurMaps.SpeciesDir(sp));
                if (f != null) Saved(FurMaps.UseWinter(sp, f));
            }, "Pick your own black and white picture.");
            if (FurMaps.YourWinter(sp) != null)
                Tool(r, "Automatic again", Theme.Red, () => Saved(FurMaps.ResetWinter(sp)), "Stops using your map.");
        }

        /// <summary>Mating season colours: brighter pattern A/B colours while in season.</summary>
        private static void MatingCard(Transform c, bool? value, bool animal, Action<bool?> set, string now = null)
        {
            string who = Config.MatingDisplayWho != null && Config.MatingDisplayWho.Value.Trim().StartsWith("b", StringComparison.OrdinalIgnoreCase) ? "Grown-ups" : "Grown-up males";
            var card = UI.Card(c, "Mating season colours", (animal ? "Its" : who + " wearing this skin get") + (animal ? " pattern colours get richer and brighter during its mating season" : " richer, brighter pattern colours during their mating season")
                + ", fading in and out. Mouth, claws and eyes stay as they are. Only on screen: nothing is saved into the animal.");
            UI.Segmented(card, new[] { animal ? "Like its skin" : "Default (" + (Config.MatingDisplay == null || Config.MatingDisplay.Value ? "on" : "off") + ")", "On", "Off" }, value == null ? 0 : value.Value ? 1 : 2,
                i => set(i == 0 ? (bool?)null : i == 1), 32);
            if (now != null) UI.Para(card, now, 14, Theme.TextDim);
        }

        /// <summary>Old age: faded coat and grey muzzle. On an animal there are buttons to see it without waiting for years.</summary>
        private static void AgeCard(Transform c, bool? value, IAnimal animal, Action<bool?> set)
        {
            var card = UI.Card(c, "Old age", "From the second half of their grown-up life, animals fade a little and their muzzles turn grey, in " + Ageing.Stages + " steps. Only on screen: nothing is saved into the animal.");
            UI.Segmented(card, new[] { animal != null ? "Like its skin" : "Default (" + (Config.OldAgeLook == null || Config.OldAgeLook.Value ? "on" : "off") + ")", "On", "Off" }, value == null ? 0 : value.Value ? 1 : 2,
                i => set(i == 0 ? (bool?)null : i == 1), 32);
            if (animal == null) return;
            UI.Para(card, Ageing.Describe(animal), 14, Theme.TextDim);
            UI.Segmented(card, new[] { "Its age", "Young", "1", "2", "3", "4" }, Ageing.PickedStep(animal) + 1,
                i => AnimalChanged(x => { x.OldAgeStep = i == 0 ? (int?)null : i - 1; if (i > 0 && x.OldAge == false) x.OldAge = null; }), 32,
                new[] { "Shows its real age.", "Never goes grey.", "Always the first grey hairs.", "Always getting on.", "Always old.", "Always very old." });
            UI.Para(card, "Pick a number to give this animal that look at any age. Kept when you save the park.", 14, Theme.TextDim);
        }

        /// <summary>Export / use / remove a skin's own black-and-white fur maps.</summary>
        private static void FurMapCard(Transform c, PanelEntry e)
        {
            bool own = FurMaps.HasOwn(e, false), ownBaby = FurMaps.HasOwn(e, true);
            var card = UI.Card(c, "Fur map", "Black and white picture: white = fur, black = bare, grey = shorter. Your map is copied into the skin as fur.png, and Coat is set to Skin's own. Old ones are kept as .png.bak.");
            UI.Para(card, "Adult: " + (own ? "<color=#a6ee7f>yours</color>" : "the base skin's") + "     Baby: " + (ownBaby ? "<color=#a6ee7f>yours</color>" : own ? "yours (same as adult)" : "the base skin's"), 14, Theme.TextDim);
            var r = Row(card);
            Tool(r, "Export", Theme.Button, () => { string f; FurExported(FurMaps.ExportSkin(e, out f), f); }, "Saves the map as a picture, so you can paint over it.");
            if (e.Src.Legacy) return;
            Tool(r, "Use mine...", Theme.Button, () => PickFurMap(e, false), "Pick your own fur map.");
            Tool(r, "Use mine for babies...", Theme.Button, () => PickFurMap(e, true), "Pick a separate fur map for the babies.");
            if (!own && !ownBaby) return;
            var r2 = Row(card);
            if (own) Tool(r2, "Remove mine", Theme.Red, () => Saved(FurMaps.RemoveFromSkin(e, false)), "Back to the base skin's fur map.");
            if (ownBaby) Tool(r2, "Remove the babies' one", Theme.Red, () => Saved(FurMaps.RemoveFromSkin(e, true)), "Babies use the adult map again.");
        }

        private static void BaseCard(Transform grid, Sprite sprite, string label, bool selected, Action click)
        {
            var b = UI.Button(grid, "", selected ? Theme.Blue : Theme.Deep, click);
            if (selected) UI.Outline(b, Theme.RoundRing, Theme.BlueLight);
            if (sprite != null)
            {
                var pic = UI.Picture(b.transform, sprite, Theme.Track);
                UI.Place(pic.rectTransform, 6, 6, 90, 86);
                pic.raycastTarget = false;
            }
            else
            {
                var a = UI.Text(b.transform, "AUTO", 19, Theme.TextDim, true, TextAlignmentOptions.Center);
                UI.Place(a.rectTransform, 6, 6, 90, 86);
            }
            var t = UI.Text(b.transform, label, 13, Theme.Text, selected, TextAlignmentOptions.Center);
            UI.Place(t.rectTransform, 5, 95, 92, 25);
            t.enableWordWrapping = false;
            UI.Tip(b, sprite == null ? "The mod picks the best match." : null, t);
        }

        // ================================================================== one animal

        private static void RenderAnimalNav()
        {
            UI.Clear(_nav);
            string label = _animal != null ? SafeName(_animal) + "  <size=14><color=#dde1e6>" + SkinFiles.SpeciesLabel(_animal.BaseData) + "</color></size>"
                                           : "<color=#dde1e6>Select an animal in your park</color>";
            var t = UI.Text(_nav, label, 18, Theme.Text, true, TextAlignmentOptions.Center);
            UI.Place(t.rectTransform, 8, 0, RightW - 16, 44);
            t.enableWordWrapping = false;
        }

        /// <summary>What the coat does right now and why; null when seasonal coats are off for this animal.</summary>
        private static string CoatNow(Animal a)
        {
            if (!ClimateCoats.EnabledFor(a)) return null;
            float cf;
            string where = ClimateCoats.Describe(a, out cf);
            if (where == null) return null;
            float fz = ClimateCoats.FuzzAmount(a);
            return fz >= 0 ? "Winter fuzz " + Mathf.RoundToInt(fz * 100f) + "% (" + where + ")"
                           : "Coat " + (cf >= 1 ? "+" : "") + Mathf.RoundToInt((cf - 1f) * 100f) + "% (" + where + ")";
        }

        /// <summary>The middle column in the Animal tab.</summary>
        private static void RenderAnimalInfo()
        {
            UI.Clear(_mid);
            ScrollRect sr;
            var c = UI.Scroll(_mid, 10, new RectOffset(14, 14, 12, 14), out sr);
            var a = _animal;
            if (a != null && a.BaseData != null)
            {
                string coat = CoatNow(a), parents = AnimalTweaks.ParentsInfo(a);
                if (coat != null) UI.Para(UI.Card(c, "Coat right now", "Why the coat looks the way it does."), coat, 15, Theme.Text);
                if (parents != null) UI.Para(UI.Card(c, "Family", null), parents, 15, Theme.Text);
            }
            var card = UI.Card(c, "Single animals", "Give it a longer or shorter coat, a winter coat, droop or shimmer. It's kept with your park when you save.");
            UI.Para(card, a == null ? "Click an animal in your park to give it its own look." : "Click another animal in your park to change that one.", 15, Theme.Text);
            UI.Para(card, AnimalTweaks.Count + " animals in this park have their own look.", 14, Theme.TextDim);
            card = UI.Card(c, "Genes", "If only one parent is special, there's about a 50/50 chance a trait is passed on. Breed for shaggy coats!");
            UI.Para(card, "Babies get a mix of both parents' looks, with a little variation.", 15, Theme.Text);
        }

        private static string _animalTab = "Look";

        private static void RenderAnimal()
        {
            if (_canvasGo == null) return;
            var a = _animal;
            if (!Config.PanelCompact.Value) RenderAnimalInfo();
            if (a == null || a.BaseData == null)
            {
                var none = RightColumn(0, "animal|0");
                UI.Para(none, "Select an animal", 20, Theme.Text, true);
                UI.Para(none, "Click any animal in your park (not in the nursery).", 15, Theme.TextDim);
                return;
            }
            // this mod's own tabs, then one for each tab name other mods use (PanelApi.AddAnimalSection)
            var names = new List<string> { "Look", "Seasons" };
            foreach (var ext in PanelApi.AnimalSections) if (!names.Contains(ext.Tab)) names.Add(ext.Tab);
            if (!names.Contains(_animalTab)) _animalTab = "Look";

            var sp = a.BaseData;
            int idx = a.CurrentSkinIDX;
            ulong id = AnimalTweaks.IdOf(a);
            var def = SkinInjector.DefFor(sp, idx);
            var before = AnimalTweaks.Get(a);
            var own = AnimalTweaks.For(a) ?? new AnimalTweak();   // For() also lets a newborn inherit right now
            if (before == null && !own.Empty) SkinApplier.Refresh(a);
            var c = RightColumn(SkinHead, "animal|" + id + "|" + _animalTab);

            // ---- what stays at the top
            Sprite portrait = null;
            try { portrait = a.Portrait; } catch { }
            string skinName = def != null ? new PanelEntry { Def = def, Species = sp }.Name : (idx >= 0 && idx < sp.skinsData.Count ? sp.skinsData[idx].skinName : "?");
            var lines = new List<string> { SkinFiles.SpeciesLabel(sp) + ", " + skinName };
            try { lines.Add(a.Sex + ", " + (a.AgeMonths < 12 ? Mathf.Max(0, a.AgeMonths).ToString("0.#") + " months" : (a.AgeMonths / 12f).ToString("0.#") + " years")); } catch { }
            lines.Add(own.InheritedFrom != null ? "<color=#a6ee7f>Inherited from " + own.InheritedFrom + "</color>" : own.Empty ? "Looks like its skin" : "<color=#f2c063>Has its own look</color>");
            string family = AnimalTweaks.ParentsInfo(a);
            var tools = RightHead(portrait, SafeName(a), lines, "Kept with this park when you save. Its babies get a mix of both parents' looks." + (family != null ? "\n" + family : "")
                + (SkinModBase.Verbose ? "\n[id " + id + ", " + AnimalTweaks.Status(a) + "]" : ""));
            Tool(tools, "Edit its skin", Theme.Button, () =>
            {
                _mode = Mode.Browse;
                _selSpecies = _species.FirstOrDefault(x => x.name == sp.name) ?? sp;
                _selId = def != null ? sp.name + "|" + def.Source.Location : VId(_selSpecies, idx);
                Render();
            }, "Opens the skin this animal is wearing.");
            if (Bloodlines.Present)
            {
                if (Bloodlines.HasGenetics) Tool(tools, "Genetics", Theme.Button, () => { var err = Bloodlines.OpenGenetics(); if (err != null) Toast(err, Theme.Amber, 6f); }, "Creative Bloodlines: Appearance Genetics.");
                if (Bloodlines.HasTree) Tool(tools, "Family tree", Theme.Button, () => { var err = Bloodlines.OpenTree(a); if (err != null) Toast(err, Theme.Amber, 6f); }, "Creative Bloodlines: Family Tree.");
            }
            if (!own.Empty)
                Tool(tools, "Reset", Theme.Red, () => AnimalChanged(x => { x.FurLength = null; x.FurCoverage = null; x.Droop = null; x.IridescenceStrength = null; x.SeasonalCoat = null; x.MatingDisplay = null; x.OldAge = null; x.OldAgeStep = null; x.FurAge = null; x.InheritedFrom = null; }), "Back to its skin's look.");
            SubTabs(names, _animalTab, n => { _animalTab = n; RenderAnimal(); });

            if (_animalTab == "Look") AnimalLook(c, a, sp, idx, def, own);
            else if (_animalTab == "Seasons")
            {
                SeasonalCard(c, null, own.SeasonalCoat, true, v => AnimalChanged(x => x.SeasonalCoat = v), CoatNow(a));
                MatingCard(c, own.MatingDisplay, true, v => AnimalChanged(x => x.MatingDisplay = v), MatingColours.Describe(a));
                AgeCard(c, own.OldAge, a, v => AnimalChanged(x => { x.OldAge = v; if (v == false) x.OldAgeStep = null; }));
            }
            foreach (var ext in PanelApi.AnimalSections.Where(x => x.Tab == _animalTab).ToArray())
            {
                try { ext.Build(new PanelBuilder(c), a); }
                catch (Exception ex) { SkinModBase.ErrorOnce("ext-" + ext.Id, "[Panel] Section '" + ext.Id + "' failed: " + ex); }
            }
        }

        private static void AnimalLook(Transform c, Animal a, BaseAnimalData sp, int idx, SkinDef def, AnimalTweak own)
        {
            FurCard(c, sp, own.FurCoverage, own.FurLength, own.FurAge, true,
                v => AnimalChanged(x => x.FurCoverage = v),
                v => AnimalChanged(x => x.FurLength = v.HasValue ? (float?)(float)Math.Round(v.Value, 2) : null),
                v => AnimalChanged(x => x.FurAge = v));

            Vector3 skinDroop = Vector3.zero;
            try
            {
                var vt = def == null ? VanillaTweaks.For(sp, idx) : null;
                var bskin = def != null ? def.BaseSkin : sp.skinsData[idx];
                var bv = bskin != null ? (bskin.maleVariationData ?? bskin.femaleVariationData) : null;
                skinDroop = def != null ? (def.Source.FuzzDroopiness ?? (bv != null ? bv.adultFuzzDroopiness : Vector3.zero))
                                        : (vt != null && vt.Droop.HasValue ? vt.Droop.Value : (bv != null ? bv.adultFuzzDroopiness : Vector3.zero));
            }
            catch { }
            DroopCard(c, own.Droop, skinDroop, v => AnimalChanged(x => x.Droop = v));

            if (!HasIridescence(sp, def != null ? def.Source : null)) return;
            float cur = 0.5f;
            try { cur = a.SkinVariationRuntime.iridescenceStrength; } catch { }
            var card = UI.Card(c, "Shimmer", "This animal's iridescence strength.");
            LabeledSlider(card, "Strength", 0f, 1f, own.IridescenceStrength ?? cur, "0.00", v => AnimalChanged(x => x.IridescenceStrength = (float)Math.Round(v, 2)));
            if (own.IridescenceStrength != null) TextAndButton(card, "Changed by you", "Reset", Theme.Button, () => AnimalChanged(x => x.IridescenceStrength = null), "Back to its skin's strength.");
        }

        // ------------------------------------------------------------------ problems

        private static void RenderProblems()
        {
            KeepScroll(_mid, "problems");
            UI.Clear(_mid);
            ScrollRect sr;
            var c = UI.Scroll(_mid, 10, new RectOffset(14, 14, 12, 14), out sr);
            var list = Problems();
            if (list.Count == 0) { UI.Para(UI.Card(c, "No problems", null), "Every skin loaded cleanly.", 15, Theme.Text); return; }
            UI.Para(c, "Fix the file, then press Reload (" + Config.ReloadKey.Value + ").", 15, Theme.TextDim);
            var card = UI.Card(c, list.Count == 1 ? "1 problem" : list.Count + " problems", "From the last start or reload.");
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) UI.Size(UI.Box(card, "Line", Theme.Body, null), 2);
                UI.Para(card, list[i], 15, Theme.Text);
            }
        }

        // ================================================================== new skin wizard

        private static void RenderWizardSpecies()
        {
            UI.Clear(_left);
            var search = UI.Input(_left, "Search species...", _wzSearch, v => { _wzSearch = v; RenderWizardSpeciesList(); });
            UI.Place((RectTransform)search.transform, 8, 8, LeftW - 16, 36);
            _wzList = UI.Rect("List", _left);
            UI.Place(_wzList, 0, 50, LeftW, BodyH - 56);
            RenderWizardSpeciesList();
        }

        private static void RenderWizardSpeciesList()
        {
            KeepScroll(_wzList, "wizard|" + _wzSearch);
            UI.Clear(_wzList);
            ScrollRect sr;
            var c = UI.Scroll(_wzList, 2, new RectOffset(8, 12, 4, 8), out sr);
            string q = (_wzSearch ?? "").Trim().ToLowerInvariant();
            foreach (var sp in _species)
            {
                string label = SkinFiles.SpeciesLabel(sp);
                if (q.Length > 0 && label.ToLowerInvariant().IndexOf(q) < 0 && sp.name.ToLowerInvariant().IndexOf(q) < 0) continue;
                var s = sp;
                int count = _entries.Count(x => x.Species == sp);
                SpeciesButton(c, label, count, s == _wzSpecies, () =>
                {
                    _wzSpecies = s; _wzBase = -1;
                    RenderWizardSpeciesList(); RenderWizardBases(); RenderWizardForm();
                });
            }
        }

        private static void RenderWizardBases()
        {
            KeepScroll(_mid, "bases|" + (_wzSpecies != null ? _wzSpecies.name : ""));
            UI.Clear(_mid);
            ScrollRect sr;
            var c = UI.Scroll(_mid, 10, new RectOffset(14, 14, 12, 14), out sr);
            if (_wzSpecies == null) { UI.Para(c, "Pick a species on the left", 20, Theme.Text, true); return; }
            var bases = SkinFiles.VanillaSkins(_wzSpecies);
            if (_wzBase < 0 && bases.Count > 0) _wzBase = bases[0].Key;
            UI.Heading(c, "Start from which skin?", "Your new skin begins as a copy of this one. Its crests, spikes, feathers and fur come along.");
            var grid = Grid(c, 148, 162, 3);
            foreach (var kv in bases)
            {
                int idx = kv.Key;
                SkinCard(grid, kv.Value.skinThumbnail, kv.Value.skinName, null, null, idx == _wzBase, () => { _wzBase = idx; RenderWizardBases(); RenderWizardForm(); });
            }
        }

        private static void RenderWizardForm()
        {
            var c = RightColumn(0, "wizard");
            if (_wzSpecies == null || _wzBase < 0) { UI.Para(c, "Pick a species and a skin to start from.", 16, Theme.TextDim); return; }

            if (_wzAuthor == null)
                _wzAuthor = SkinScanner.Sources.Select(s => s.Author ?? s.PackAuthor).FirstOrDefault(a => !string.IsNullOrEmpty(a)) ?? "";

            UI.Para(c, "New " + SkinFiles.SpeciesLabel(_wzSpecies) + " skin", 21, Theme.Text, true);
            UI.Para(c, "Starts from " + _wzSpecies.skinsData[_wzBase].skinName + ". Species folder: " + _wzSpecies.name, 14, Theme.TextDim);

            UI.Input(UI.Card(c, "Name", "Shown in the nursery. Pick it carefully: renaming later gives the skin a new slot."), "e.g. Ember", _wzName, v => _wzName = v);
            UI.Input(UI.Card(c, "Author (optional)", "Credit shown in the nursery."), "Your name", _wzAuthor, v => _wzAuthor = v);

            var card = UI.Card(c, "Pack (optional)", "A folder that groups your skins for sharing. Leave empty for none.");
            UI.Input(card, "e.g. Moshepit's Raptors", _wzPack, v => _wzPack = v);
            var packs = SkinFiles.ExistingPacks();
            if (packs.Count > 0)
            {
                var row = Row(card, 32);
                foreach (var p in packs.Take(3)) { var pk = p; Tool(row, pk, Theme.Button, () => { _wzPack = pk; RenderWizardForm(); }, "Put it in the pack " + pk + "."); }
            }

            card = UI.Card(c, "Your diffuse (optional)", "Already painted it? Pick your PNG and it becomes the skin's diffuse. Otherwise the base skin's diffuse is copied for you to paint over.");
            if (_wzDiffuse != null)
            {
                UI.Para(card, Path.GetFileName(_wzDiffuse), 15, Theme.GreenLight, true);
                var r = Row(card);
                Tool(r, "Choose another", Theme.Button, PickDiffuse, "Pick another PNG.");
                Tool(r, "Use the base skin's", Theme.Button, () => { _wzDiffuse = null; RenderWizardForm(); }, "Copies the base skin's diffuse instead.");
            }
            else Tool(Row(card), "Choose PNG...", Theme.Button, PickDiffuse, "Pick your painted diffuse.");

            var create = UI.Button(c, _busy ? "Creating..." : "Create skin", Theme.Green, () => { if (!_busy) MelonCoroutines.Start(CreateRoutine()); }, 18);
            UI.Outline(create, Theme.PillRing, Color.white);
            UI.Size(create, 46);
            create.interactable = !_busy;
            UI.Tip(create, "Makes the skin folder, puts the skin in the nursery and opens the folder in Explorer. Paint, save, then press Reload.");
        }
    }
}
