using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PKSkinLoader
{
    /// <summary>Colours and shapes taken from the game's own panels (animal info, building menu, nursery).</summary>
    internal static class Theme
    {
        public static readonly Color Header = Hex("1c2d3f");      // navy title bar
        public static readonly Color HeaderLight = Hex("26394d");
        public static readonly Color Body = Hex("4b525d");
        public static readonly Color Inset = Hex("2b3038");       // the three columns
        public static readonly Color Deep = Hex("2b3038");        // choices that aren't picked
        public static readonly Color ListItem = Hex("363c46");
        public static readonly Color Card = Hex("5a626e");
        public static readonly Color Head = Hex("6b7480");        // card headings, closed tabs
        public static readonly Color Track = Hex("20242a");
        public static readonly Color Green = Hex("4f962b");
        public static readonly Color GreenLight = Hex("a6ee7f");
        public static readonly Color Blue = Hex("2f86cc");
        public static readonly Color BlueLight = Hex("49a7f2");
        public static readonly Color Red = Hex("b5403e");
        public static readonly Color Amber = Hex("f2c063");
        public static readonly Color Button = Hex("5a626e");      // ordinary buttons: card colour with a white outline
        public static readonly Color Text = Color.white;
        public static readonly Color TextDim = Hex("dde1e6");
        public static readonly Color TextMuted = Hex("c3c9d1");

        public static Color Hex(string h)
        {
            Color c;
            ColorUtility.TryParseHtmlString("#" + h, out c);
            return c;
        }

        // Shapes are drawn at twice their size, so they stay sharp on big screens.
        public const float PillHeight = 33;
        private static Sprite _round, _roundTop, _roundRing, _pill, _pillRing;
        public static Sprite Round { get { return _round ?? (_round = MakeRounded(20, 0, false, "PKSkin round")); } }
        public static Sprite RoundTop { get { return _roundTop ?? (_roundTop = MakeRounded(20, 0, true, "PKSkin round top")); } }
        public static Sprite RoundRing { get { return _roundRing ?? (_roundRing = MakeRounded(20, 4, false, "PKSkin round ring")); } }
        public static Sprite Pill { get { return _pill ?? (_pill = MakeRounded(33, 0, false, "PKSkin pill")); } }
        public static Sprite PillRing { get { return _pillRing ?? (_pillRing = MakeRounded(33, 4, false, "PKSkin pill ring")); } }

        /// <summary>A white rounded rectangle for 9-slicing, filled (line 0) or only its outline. topOnly: square bottom corners.</summary>
        private static Sprite MakeRounded(int radius, float line, bool topOnly, string name)
        {
            int size = radius * 2 + 4;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)   // textures start at the bottom row
                for (int x = 0; x < size; x++)
                {
                    float r = topOnly && y < size / 2 ? 0 : radius;
                    float dx = Mathf.Abs(x + 0.5f - size / 2f) - (size / 2f - r), dy = Mathf.Abs(y + 0.5f - size / 2f) - (size / 2f - r);
                    float outside = new Vector2(Mathf.Max(dx, 0), Mathf.Max(dy, 0)).magnitude + Mathf.Min(Mathf.Max(dx, dy), 0) - r;
                    float a = r > 0 ? Mathf.Clamp01(0.5f - outside) : 1;
                    if (line > 0) a *= Mathf.Clamp01(outside + line + 0.5f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            float b = radius + 1;
            return MakeSprite(px, size, name, new Vector4(b, b, b, b));
        }

        private static Sprite MakeSprite(Color32[] px, int size, string name, Vector4 border)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            t.name = name;
            t.hideFlags = HideFlags.HideAndDontSave;
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            t.SetPixels32(px);
            t.Apply(false, true);
            var s = Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 200f, 0, SpriteMeshType.FullRect, border);
            s.hideFlags = HideFlags.HideAndDontSave;
            return s;
        }

        // Icons: lines on a 24 x 24 grid ("x,y x,y ..." with ; between lines), white so they can be tinted.
        private static Sprite _close, _reload, _compact, _left, _right, _skins, _animal, _new, _problem;
        public static Sprite IconClose { get { return _close ?? (_close = Icon("5,5 19,19;19,5 5,19")); } }
        public static Sprite IconReload { get { return _reload ?? (_reload = Icon("20,11 18.9,8 16,5.1 12,4 8,5.1 5.1,8 4,12 5.1,16 8,18.9 12,20 15,19.4 18,17;20,4 20,11 13,11")); } }
        public static Sprite IconCompact { get { return _compact ?? (_compact = Icon("4,4 20,4 20,20 4,20 4,4;14,4 14,20")); } }
        public static Sprite IconLeft { get { return _left ?? (_left = Icon("15,5 8,12 15,19")); } }
        public static Sprite IconRight { get { return _right ?? (_right = Icon("9,5 16,12 9,19")); } }
        public static Sprite IconSkins { get { return _skins ?? (_skins = Icon("4,4 11,4 11,11 4,11 4,4;13,4 20,4 20,11 13,11 13,4;4,13 11,13 11,20 4,20 4,13;13,13 20,13 20,20 13,20 13,13")); } }
        public static Sprite IconAnimal { get { return _animal ?? (_animal = Icon("12,20 8.5,19.3 6.4,17.8 6,16 6.8,14 9,11.9 12,11 15,11.9 17.2,14 18,16 17.6,17.8 15.5,19.3 12,20;5,9 5,10;9,5 9,6;15,5 15,6;19,9 19,10")); } }
        public static Sprite IconNew { get { return _new ?? (_new = Icon("12,4 12,20;4,12 20,12")); } }
        public static Sprite IconProblem { get { return _problem ?? (_problem = Icon("12,3 22,21 2,21 12,3;12,10 12,15;12,18 12,18.1")); } }

        private static Sprite Icon(string lines)
        {
            const int size = 64;
            const float k = 24f / size;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var segs = new List<Vector4>();
            foreach (var l in lines.Split(';'))
            {
                var p = l.Split(' ').Select(q => q.Split(',')).Select(q => new Vector2(float.Parse(q[0], ci), float.Parse(q[1], ci))).ToArray();
                for (int i = 0; i + 1 < p.Length; i++) segs.Add(new Vector4(p[i].x, p[i].y, p[i + 1].x, p[i + 1].y));
            }
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) * k, 24f - (y + 0.5f) * k);
                    float best = 99f;
                    foreach (var s in segs)
                    {
                        Vector2 a = new Vector2(s.x, s.y), ab = new Vector2(s.z, s.w) - a;
                        float at = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                        best = Mathf.Min(best, (p - a - ab * at).magnitude);
                    }
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01((1.1f - best) / k + 0.5f) * 255));
                }
            return MakeSprite(px, size, "PKSkin icon", Vector4.zero);
        }
    }

    /// <summary>Small helpers to build Unity UI from code.</summary>
    internal static class UI
    {
        public static TMP_FontAsset Font;

        /// <summary>The font most of the game's own labels use.</summary>
        public static void FindGameFont()
        {
            if (Font != null) return;
            try
            {
                var counts = new Dictionary<TMP_FontAsset, int>();
                foreach (var t in Resources.FindObjectsOfTypeAll<TextMeshProUGUI>())
                {
                    if (t == null || t.font == null) continue;
                    int n; counts.TryGetValue(t.font, out n); counts[t.font] = n + 1;
                }
                if (counts.Count > 0) Font = counts.OrderByDescending(kv => kv.Value).First().Key;
            }
            catch { }
            if (Font == null) Font = TMP_Settings.defaultFontAsset;
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent != null ? parent.gameObject.layer : 5;
            var rt = (RectTransform)go.transform;
            if (parent != null) rt.SetParent(parent, false);
            return rt;
        }

        /// <summary>Top-left anchored box at (x, y) with size (w, h).</summary>
        public static RectTransform Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        /// <summary>Stretches to the parent with the given margins.</summary>
        public static RectTransform Fill(RectTransform rt, float left, float top, float right, float bottom)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        public static Image Box(Transform parent, string name, Color c, Sprite shape)
        {
            var rt = Rect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = c;
            if (shape != null) { img.sprite = shape; img.type = Image.Type.Sliced; }
            return img;
        }

        public static LayoutElement Size(Component c, float height, float width = -1)
        {
            var le = c.gameObject.GetComponent<LayoutElement>() ?? c.gameObject.AddComponent<LayoutElement>();
            if (height >= 0)
            {
                le.preferredHeight = height; le.minHeight = height;
                foreach (var img in c.gameObject.GetComponentsInChildren<Image>()) if (img.sprite == Theme.Pill || img.sprite == Theme.PillRing) RoundEnds(img, height);
            }
            if (width >= 0) { le.preferredWidth = width; le.minWidth = width; }
            return le;
        }

        public static TextMeshProUGUI Text(Transform parent, string text, float size, Color c, bool bold = false,
                                           TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
        {
            var rt = Rect("Text", parent);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (Font != null) t.font = Font;
            t.text = text;
            t.fontSize = size;
            t.color = c;
            t.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            t.alignment = align;
            t.richText = true;
            t.raycastTarget = false;
            t.enableWordWrapping = true;
            t.overflowMode = TextOverflowModes.Ellipsis;
            return t;
        }

        /// <summary>A text line inside a vertical layout (height grows with wrapped text).</summary>
        public static TextMeshProUGUI Para(Transform parent, string text, float size, Color c, bool bold = false)
        {
            var t = Text(parent, text, size, c, bold, TextAlignmentOptions.TopLeft);
            t.overflowMode = TextOverflowModes.Overflow;   // height comes from the parent layout (text's preferred height)
            return t;
        }

        /// <summary>With a label: a pill with a white outline, like the game's buttons. Without: a plain rounded box to fill yourself.</summary>
        public static Button Button(Transform parent, string label, Color bg, Action onClick, float fontSize = 17, bool outline = true)
        {
            bool pill = !string.IsNullOrEmpty(label);
            var img = Box(parent, "Button " + label, bg, pill ? Theme.Pill : Theme.Round);
            var b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var cb = b.colors;
            cb.normalColor = new Color(0.9f, 0.9f, 0.9f);
            cb.highlightedColor = Color.white;
            cb.pressedColor = new Color(0.72f, 0.72f, 0.72f);
            cb.selectedColor = cb.normalColor;
            cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.6f);
            cb.fadeDuration = 0.08f;
            b.colors = cb;
            var nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav;
            if (onClick != null) b.onClick.AddListener(() =>
            {
                try { onClick(); }
                catch (Exception ex) { SkinModBase.Log.Error("[Panel] " + ex); }
            });
            if (!string.IsNullOrEmpty(label))
            {
                var t = Text(img.transform, label, fontSize, Theme.Text, true, TextAlignmentOptions.Center);
                Fill(t.rectTransform, 8, 0, 8, 0);
                t.enableWordWrapping = false;
                if (outline) Outline(b, Theme.PillRing, Color.white);
            }
            return b;
        }

        /// <summary>Makes a pill's ends half circles at this height.</summary>
        public static void RoundEnds(Image pill, float height) { pill.pixelsPerUnitMultiplier = Theme.PillHeight / Mathf.Max(1, height); }

        public static void Shape(Button b, Sprite s)
        {
            var img = b.targetGraphic as Image;
            if (img != null) img.sprite = s;
        }

        public static void Outline(Component box, Sprite ring, Color c)
        {
            var r = Box(box.transform, "Outline", c, ring);
            r.raycastTarget = false;
            Fill(r.rectTransform, 0, 0, 0, 0);
        }

        /// <summary>In a row: as wide as its text. flexible 1: shares the spare room. Short of room: smaller letters, then "...".</summary>
        public static void Fit(Button b, float flexible, float padding = 22)
        {
            var t = b.GetComponentInChildren<TextMeshProUGUI>();
            if (t == null) return;
            Fill(t.rectTransform, 5, 0, 5, 0);
            var le = b.GetComponent<LayoutElement>() ?? b.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = Mathf.Ceil(t.GetPreferredValues(t.text).x) + padding;
            le.minWidth = 24;
            le.flexibleWidth = flexible;
            t.fontSizeMax = t.fontSize;
            t.fontSizeMin = 11;
            t.enableAutoSizing = true;
        }

        public static Button SquareButton(Transform parent, Sprite icon, Action click, string tip)
        {
            var b = Button(parent, "", Theme.HeaderLight, click);
            Outline(b, Theme.RoundRing, Theme.TextDim);
            var i = Box(b.transform, "Icon", Theme.Text, null);
            i.sprite = icon;
            i.raycastTarget = false;
            Fill(i.rectTransform, 7, 7, 7, 7);
            Tip(b, tip);
            return b;
        }

        /// <summary>A folder-shaped tab like the game's: the open one is white.</summary>
        public static Button FolderTab(Transform parent, string label, Sprite icon, bool open, Action click, string tip, bool warn = false)
        {
            var b = Button(parent, "", open ? Color.white : Theme.Head, click);
            Shape(b, Theme.RoundTop);
            if (open) { var cb = b.colors; cb.normalColor = Color.white; cb.selectedColor = Color.white; b.colors = cb; }
            Color ink = open ? Theme.Header : warn ? Theme.Amber : Theme.Text;
            if (icon != null)
            {
                var i = Box(b.transform, "Icon", ink, null);
                i.sprite = icon;
                i.raycastTarget = false;
                var rt = i.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1);
                rt.sizeDelta = new Vector2(24, 24);
                rt.anchoredPosition = new Vector2(0, -6);
            }
            var t = Text(b.transform, label, 14, ink, true, TextAlignmentOptions.Center);
            Fill(t.rectTransform, 5, icon != null ? 30 : 0, 5, icon != null ? 3 : 0);
            t.enableWordWrapping = false;
            Tip(b, tip, t);
            return b;
        }

        /// <summary>An on/off switch, green when on. Put it in a row.</summary>
        public static Button Switch(Transform parent, bool on, Action click)
        {
            var b = Button(parent, "", new Color(0, 0, 0, 0), click);
            var le = Size(b, -1, 50);
            le.flexibleWidth = 0;
            var track = Box(b.transform, "Track", on ? Theme.Green : Theme.Deep, Theme.Pill);
            var rt = track.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(50, 26);
            Outline(track, Theme.PillRing, Theme.Text);
            foreach (var i in track.GetComponentsInChildren<Image>()) { RoundEnds(i, 26); i.raycastTarget = false; }
            var knob = Box(track.transform, "Knob", Color.white, Theme.Pill);
            knob.raycastTarget = false;
            RoundEnds(knob, 16);
            rt = knob.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(on ? 1 : 0, 0.5f);
            rt.sizeDelta = new Vector2(16, 16);
            rt.anchoredPosition = new Vector2(on ? -5 : 5, 0);
            return b;
        }

        /// <summary>A card with a heading bar; returns the part to put controls in. The tip shows on the heading, marked with a "?".</summary>
        public static RectTransform Card(Transform parent, string title, string tip)
        {
            var card = Box(parent, "Card", Theme.Card, Theme.Round);
            var v = card.gameObject.AddComponent<VerticalLayoutGroup>();
            v.childControlWidth = true; v.childControlHeight = true;
            v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            var head = Box(card.transform, "Heading", Theme.Head, Theme.RoundTop);
            Size(head, 30);
            var t = Text(head.transform, (title ?? "").ToUpperInvariant(), 14, Theme.Text, true);
            Fill(t.rectTransform, 12, 0, 40, 0);
            t.enableWordWrapping = false;
            if (!string.IsNullOrEmpty(tip))
            {
                var q = HelpMark(head.transform);
                q.anchorMin = q.anchorMax = q.pivot = new Vector2(1, 0.5f);
                q.anchoredPosition = new Vector2(-8, 0);
            }
            Tip(head, tip, t);

            var body = Rect("Controls", card.transform);
            var bv = body.gameObject.AddComponent<VerticalLayoutGroup>();
            bv.spacing = 8; bv.padding = new RectOffset(12, 12, 10, 12);
            bv.childControlWidth = true; bv.childControlHeight = true;
            bv.childForceExpandWidth = true; bv.childForceExpandHeight = false;
            return body;
        }

        /// <summary>A line of bold text above a group of cards, with an optional tip.</summary>
        public static void Heading(Transform parent, string title, string tip)
        {
            var row = Rect("Heading", parent);
            Size(row, 28);
            var t = Text(row, title, 18, Theme.Text, true);
            Fill(t.rectTransform, 2, 0, 30, 0);
            t.enableWordWrapping = false;
            if (string.IsNullOrEmpty(tip)) return;
            var q = HelpMark(row);
            q.anchorMin = q.anchorMax = q.pivot = new Vector2(1, 0.5f);
            q.anchoredPosition = Vector2.zero;
            Tip(row, tip, t);
        }

        private static RectTransform HelpMark(Transform parent)
        {
            var ring = Box(parent, "Help", Theme.TextDim, Theme.PillRing);
            ring.raycastTarget = false;
            RoundEnds(ring, 20);
            ring.rectTransform.sizeDelta = new Vector2(20, 20);
            var t = Text(ring.transform, "?", 13, Theme.Text, true, TextAlignmentOptions.Center);
            Fill(t.rectTransform, 0, 0, 0, 0);
            return ring.rectTransform;
        }

        /// <summary>
        /// Shows a text box when the mouse rests on this. cut: a label that may be too long; when it is, the box shows all of it.
        /// </summary>
        public static void Tip(Component c, string tip, TextMeshProUGUI cut = null)
        {
            if (string.IsNullOrEmpty(tip) && cut == null) return;
            var g = c.GetComponent<Graphic>();
            if (g == null) { g = c.gameObject.AddComponent<Image>(); g.color = new Color(0, 0, 0, 0); }   // invisible, but notices the mouse
            g.raycastTarget = true;
            var t = c.gameObject.GetComponent<TipTarget>() ?? c.gameObject.AddComponent<TipTarget>();
            t.Tip = tip;
            t.Cut = cut;
        }

        /// <summary>Row of buttons where one is selected (blue). Returns the row.</summary>
        public static RectTransform Segmented(Transform parent, string[] labels, int selected, Action<int> onPick, float height = 34, string[] tips = null)
        {
            var row = Rect("Segmented", parent);
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 6; h.childForceExpandWidth = false; h.childForceExpandHeight = true;
            h.childControlWidth = true; h.childControlHeight = true;
            Size(row, height);
            for (int i = 0; i < labels.Length; i++)
            {
                int idx = i;
                var b = Button(row, labels[i], i == selected ? Theme.Blue : Theme.Deep, () => { if (onPick != null) onPick(idx); }, 14, false);
                RoundEnds((Image)b.targetGraphic, height);
                Fit(b, 1, 14);
                Tip(b, tips != null && i < tips.Length ? tips[i] : null, b.GetComponentInChildren<TextMeshProUGUI>());
                if (onPick == null) b.interactable = false;
            }
            return row;
        }

        /// <summary>A thin slider with a round white knob, and a box with the value at the right.</summary>
        public static Slider Slider(Transform parent, float min, float max, float value, string format,
                                    Action<float> onDrag, Action<float> onRelease, Func<float, string> labelFn = null)
        {
            const float ValueW = 62, Right = ValueW + 8, Knob = 16;
            var root = Rect("Slider", parent);
            Size(root, 30);

            var hit = Box(root, "Hit", new Color(0, 0, 0, 0), null);   // the whole height reacts, not just the thin line
            Fill(hit.rectTransform, 0, 0, Right, 0);
            var bg = Box(root, "Track", Theme.Track, Theme.Pill);
            bg.raycastTarget = false;
            RoundEnds(bg, 6);
            var bgRt = bg.rectTransform;
            bgRt.anchorMin = new Vector2(0, 0.5f); bgRt.anchorMax = new Vector2(1, 0.5f);
            bgRt.offsetMin = new Vector2(0, -3); bgRt.offsetMax = new Vector2(-Right, 3);

            // The white part ends under the knob's centre.
            var fillArea = Rect("Fill Area", root);
            fillArea.anchorMin = new Vector2(0, 0.5f); fillArea.anchorMax = new Vector2(1, 0.5f);
            fillArea.offsetMin = new Vector2(Knob / 2, -3); fillArea.offsetMax = new Vector2(-Right - Knob / 2, 3);
            var fill = Box(fillArea, "Fill", Color.white, Theme.Pill);
            fill.raycastTarget = false;
            RoundEnds(fill, 6);
            fill.rectTransform.offsetMin = new Vector2(-Knob / 2, 0); fill.rectTransform.offsetMax = Vector2.zero;

            var handleArea = Rect("Handle Area", root);
            Fill(handleArea, Knob / 2, 7, Right + Knob / 2, 7);
            var handle = Box(handleArea, "Handle", Color.white, Theme.Pill);
            RoundEnds(handle, Knob);
            handle.rectTransform.sizeDelta = new Vector2(Knob, 0);

            var box = Box(root, "Value", Theme.Track, Theme.Round);
            box.raycastTarget = false;
            var boxRt = box.rectTransform;
            boxRt.anchorMin = boxRt.anchorMax = boxRt.pivot = new Vector2(1, 0.5f);
            boxRt.sizeDelta = new Vector2(ValueW, 24);
            boxRt.anchoredPosition = Vector2.zero;
            var label = Text(box.transform, "", 13, Theme.Text, true, TextAlignmentOptions.Center);
            Fill(label.rectTransform, 3, 0, 3, 0);
            label.enableWordWrapping = false;
            label.fontSizeMax = 13; label.fontSizeMin = 9; label.enableAutoSizing = true;
            var s = root.gameObject.AddComponent<Slider>();
            s.fillRect = fill.rectTransform;
            s.handleRect = handle.rectTransform;
            s.targetGraphic = handle;
            s.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            s.minValue = min; s.maxValue = max;
            var nav = s.navigation; nav.mode = Navigation.Mode.None; s.navigation = nav;
            s.SetValueWithoutNotify(value);
            Func<float, string> show = v => { try { return labelFn != null ? labelFn(v) : v.ToString(format); } catch { return v.ToString(format); } };
            label.text = show(value);
            s.onValueChanged.AddListener(v =>
            {
                label.text = show(v);
                if (onDrag != null) onDrag(v);
            });

            // Only save when the mouse is released (saving on every step would reload the skin 60x a second).
            root.gameObject.AddComponent<SliderRelease>().Released = () =>
            {
                try { if (onRelease != null) onRelease(s.value); }
                catch (Exception ex) { SkinModBase.Log.Error("[Panel] " + ex); }
            };
            return s;
        }

        public static TMP_InputField Input(Transform parent, string placeholder, string value, Action<string> onChange)
        {
            var bg = Box(parent, "Input", Theme.Track, Theme.Round);
            bg.gameObject.SetActive(false);   // set everything up before the field wakes up
            Size(bg, 36);

            var area = Rect("Text Area", bg.transform);
            Fill(area, 12, 4, 12, 4);
            area.gameObject.AddComponent<RectMask2D>();

            var ph = Text(area, placeholder, 16, Theme.TextMuted);
            ph.fontStyle = FontStyles.Italic;
            Fill(ph.rectTransform, 0, 0, 0, 0);
            ph.enableWordWrapping = false;

            var txt = Text(area, "", 16, Theme.Text);
            Fill(txt.rectTransform, 0, 0, 0, 0);
            txt.enableWordWrapping = false;
            txt.overflowMode = TextOverflowModes.Overflow;

            var f = bg.gameObject.AddComponent<TMP_InputField>();
            f.textViewport = area;
            f.textComponent = txt;
            f.placeholder = ph;
            if (Font != null) f.fontAsset = Font;
            f.pointSize = 16;
            f.lineType = TMP_InputField.LineType.SingleLine;
            f.characterLimit = 60;
            f.targetGraphic = bg;
            var nav = f.navigation; nav.mode = Navigation.Mode.None; f.navigation = nav;
            f.text = value ?? "";
            if (onChange != null) f.onValueChanged.AddListener(v => onChange(v));
            bg.gameObject.SetActive(true);
            return f;
        }

        /// <summary>A vertically scrolling list. Returns the content to add children to.</summary>
        public static RectTransform Scroll(RectTransform area, float spacing, RectOffset padding, out ScrollRect sr)
        {
            var hit = area.gameObject.GetComponent<Image>() ?? area.gameObject.AddComponent<Image>();
            if (hit.sprite == null) hit.color = new Color(0, 0, 0, 0);   // invisible, but catches the mouse wheel

            var viewport = Rect("Viewport", area);
            Fill(viewport, 0, 2, 0, 2);
            viewport.gameObject.AddComponent<RectMask2D>();

            var content = Rect("Content", viewport);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.sizeDelta = Vector2.zero; content.anchoredPosition = Vector2.zero;
            var v = content.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing; v.padding = padding;
            v.childControlWidth = true; v.childControlHeight = true;
            v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            var fit = content.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            sr = area.gameObject.GetComponent<ScrollRect>() ?? area.gameObject.AddComponent<PanelScroll>();
            sr.viewport = viewport;
            sr.content = content;
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 50;   // pixels per wheel notch (PanelScroll evens out the input)
            sr.inertia = false;

            // a slim white bar at the right edge, only there when the list is longer than the area
            var rail = Box(area, "Scrollbar", Theme.Track, Theme.Pill);
            RoundEnds(rail, 6);
            var rr = rail.rectTransform;
            rr.anchorMin = new Vector2(1, 0); rr.anchorMax = Vector2.one; rr.pivot = new Vector2(1, 0.5f);
            rr.offsetMin = new Vector2(-9, 8); rr.offsetMax = new Vector2(-3, -8);
            var grip = Box(rail.transform, "Handle", Color.white, Theme.Pill);
            RoundEnds(grip, 6);
            Fill(grip.rectTransform, 0, 0, 0, 0);
            var bar = rail.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = grip.rectTransform;
            bar.targetGraphic = grip;
            bar.direction = Scrollbar.Direction.BottomToTop;
            var nav = bar.navigation; nav.mode = Navigation.Mode.None; bar.navigation = nav;
            sr.verticalScrollbar = bar;
            sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            return content;
        }

        public static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                var c = t.GetChild(i).gameObject;
                c.SetActive(false);
                UnityEngine.Object.Destroy(c);
            }
        }

        /// <summary>Thumbnail image filling its box (keeps proportions, crops nothing).</summary>
        public static Image Picture(Transform parent, Sprite sprite, Color bg)
        {
            var frame = Box(parent, "Picture", bg, Theme.Round);
            if (sprite != null)
            {
                var img = Box(frame.transform, "Image", Color.white, null);
                img.sprite = sprite;
                img.preserveAspect = true;
                img.raycastTarget = false;
                Fill(img.rectTransform, 4, 4, 4, 4);
            }
            return frame;
        }
    }

    /// <summary>
    /// A ScrollRect that moves the same distance per mouse-wheel notch whatever the input system reports
    /// (the Input System can report 6 or 120 per notch, the old input 1), so lists don't jump.
    /// </summary>
    internal class PanelScroll : ScrollRect
    {
        public override void OnScroll(UnityEngine.EventSystems.PointerEventData data)
        {
            Vector2 d = data.scrollDelta;
            float y = d.y;
            if (Mathf.Abs(y) > 1f) y = Mathf.Sign(y);          // one wheel notch = one step (the Input System reports 6 or 120)
            data.scrollDelta = new Vector2(0, y);
            base.OnScroll(data);
        }
    }

    /// <summary>Tells a slider when the mouse is let go. (An EventTrigger would also swallow the mouse wheel.)</summary>
    internal class SliderRelease : MonoBehaviour, IPointerUpHandler
    {
        public Action Released;
        public void OnPointerUp(PointerEventData data) { if (Released != null) Released(); }
    }

    /// <summary>Something with a tip. Set up with UI.Tip.</summary>
    internal class TipTarget : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        internal static readonly List<TipTarget> Under = new List<TipTarget>();   // everything under the mouse that has a tip
        public string Tip;
        public TextMeshProUGUI Cut;

        public void OnPointerEnter(PointerEventData data) { if (!Under.Contains(this)) Under.Add(this); }
        public void OnPointerExit(PointerEventData data) { Under.Remove(this); }
        private void OnDisable() { Under.Remove(this); }

        public string Text
        {
            get
            {
                bool cut = Cut != null && Cut.GetPreferredValues(Cut.text, 9999, 9999).x > Cut.rectTransform.rect.width + 1;
                if (!cut) return Tip;
                return string.IsNullOrEmpty(Tip) ? Cut.text : Cut.text + "\n" + Tip;
            }
        }
    }

    /// <summary>The box that shows a tip next to the mouse, once it has rested on something for a moment.</summary>
    internal class TipBox : MonoBehaviour
    {
        private RectTransform _canvas, _box;
        private TextMeshProUGUI _text;
        private TipTarget _over;
        private float _since;

        public static void Build(RectTransform canvas)
        {
            var t = canvas.gameObject.AddComponent<TipBox>();
            t._canvas = canvas;
            var box = UI.Box(canvas, "Tip", Theme.Hex("14202c"), Theme.Round);
            box.raycastTarget = false;
            UI.Outline(box, Theme.RoundRing, Color.white);
            t._box = box.rectTransform;
            t._box.anchorMin = t._box.anchorMax = new Vector2(0.5f, 0.5f);
            t._box.pivot = new Vector2(0, 1);
            t._text = UI.Text(box.transform, "", 15, Theme.Text);
            t._text.overflowMode = TextOverflowModes.Overflow;
            UI.Fill(t._text.rectTransform, 13, 8, 13, 8);
            box.gameObject.SetActive(false);
        }

        private void OnDisable() { Hide(); TipTarget.Under.Clear(); }

        private void Hide()
        {
            _over = null;
            if (_box != null && _box.gameObject.activeSelf) _box.gameObject.SetActive(false);
        }

        private void Update()
        {
            // things inside each other can both have a tip: the innermost one counts
            TipTarget best = null;
            foreach (var t in TipTarget.Under)
                if (t != null && (best == null || t.transform.IsChildOf(best.transform))) best = t;
            if (best == null) { if (_over != null) Hide(); return; }
            if (best != _over || Input.GetMouseButton(0))
            {
                Hide();
                _over = best;
                _since = Time.unscaledTime;
                return;
            }
            if (_box.gameObject.activeSelf || Time.unscaledTime - _since < 0.35f) return;
            string s = best.Text;
            if (string.IsNullOrEmpty(s)) return;

            _text.text = s;
            var size = _text.GetPreferredValues(s, 310, 2000);
            size = new Vector2(Mathf.Min(310, Mathf.Ceil(size.x) + 1) + 26, Mathf.Ceil(size.y) + 17);
            Vector2 m;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvas, Input.mousePosition, null, out m);
            var r = _canvas.rect;
            float x = Mathf.Clamp(m.x + 14, r.xMin + 4, Mathf.Max(r.xMin + 4, r.xMax - size.x - 4));
            float y = m.y - 24;
            if (y - size.y < r.yMin + 4) y = m.y + 12 + size.y;   // no room below the mouse: above it
            _box.sizeDelta = size;
            _box.anchoredPosition = new Vector2(x, y) - r.center;
            _box.SetAsLastSibling();
            _box.gameObject.SetActive(true);
        }
    }
}