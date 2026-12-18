using PrehistoricKingdom;
using System;
using System.Collections.Generic;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace PKSkinLoader
{
    /// <summary>
    /// Plays nice with Creative Bloodlines (Appearance Genetics + Family Tree windows), only when it's installed.
    /// Everything goes through reflection: if that mod changes, these features quietly switch themselves off.
    /// </summary>
    internal static class Bloodlines
    {
        private static bool _checked;
        private static Type _gen, _tree;
        private static FieldInfo _gOpen, _gAvailable, _gBlocker, _gWindowRect, _gNextRefresh, _tOpen;
        private static MethodInfo _gBuildReport, _gPositionBlocker, _tOpenM, _tClose;
        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        private static void Init()
        {
            if (_checked) return;
            _checked = true;
            try
            {
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type g = null, t = null;
                    try { g = asm.GetType("ExpandedColorRanges.AppearanceGeneticsPanel"); t = asm.GetType("ExpandedColorRanges.FamilyTreePanel"); } catch { }
                    if (g == null) continue;
                    _gOpen = g.GetField("open", All);
                    _gAvailable = g.GetField("available", All);
                    _gBlocker = g.GetField("windowBlocker", All);
                    _gWindowRect = g.GetField("windowRect", All);
                    _gNextRefresh = g.GetField("nextRefresh", All);
                    _gBuildReport = g.GetMethod("BuildReport", All, null, Type.EmptyTypes, null);
                    _gPositionBlocker = g.GetMethods(All).FirstOrDefault(m => m.Name == "PositionBlocker" && m.GetParameters().Length == 2);
                    if (t != null)
                    {
                        _tOpen = t.GetField("open", All);
                        _tOpenM = t.GetMethod("Open", All, null, new[] { typeof(Animal) }, null);
                        _tClose = t.GetMethod("Close", All, null, Type.EmptyTypes, null);
                        if (_tOpen != null && _tOpenM != null && _tClose != null) _tree = t;
                    }
                    if (_gOpen != null && _gAvailable != null) _gen = g;
                    SkinModBase.Log.Msg("[Compat] Creative Bloodlines found: Appearance Genetics " + (_gen != null ? "OK" : "not usable")
                        + ", Family Tree " + (_tree != null ? "OK" : "not usable") + ".");
                    break;
                }
            }
            catch (Exception ex) { SkinModBase.Log.Warning("[Compat] Creative Bloodlines check failed: " + ex.Message); }
        }

        public static bool Present { get { Init(); return _gen != null || _tree != null; } }
        public static bool HasGenetics { get { Init(); return _gen != null; } }
        public static bool HasTree { get { Init(); return _tree != null; } }

        // FindObjectsOfType walks every object in the scene: in a big park that cost several ms each time, and it ran 5x a
        // second (lag that grew with the park). The windows are found once and kept; the scene is searched again only every
        // 15 s (or when a kept one was destroyed, e.g. after loading a park).
        private static readonly Dictionary<Type, Component[]> _found = new Dictionary<Type, Component[]>();
        private static readonly Dictionary<Type, float> _foundAt = new Dictionary<Type, float>();

        private static Component[] Find(Type t)
        {
            if (t == null) return new Component[0];
            Component[] list; float at;
            bool have = _found.TryGetValue(t, out list) && _foundAt.TryGetValue(t, out at) && Time.unscaledTime - at < 15f;
            if (have) foreach (var c in list) if (c == null) { have = false; break; }   // destroyed (scene change)
            if (have) return list;
            try { list = UnityEngine.Object.FindObjectsOfType(t).OfType<Component>().ToArray(); } catch { list = new Component[0]; }
            _found[t] = list; _foundAt[t] = Time.unscaledTime;
            return list;
        }

        private static bool Bool(FieldInfo f, object o) { try { return f != null && (bool)f.GetValue(o); } catch { return false; } }

        /// <summary>One of its windows is open.</summary>
        public static bool AnyOpen()
        {
            if (!Present) return false;
            foreach (var p in Find(_gen)) if (Bool(_gOpen, p) && Bool(_gAvailable, p)) return true;
            foreach (var p in Find(_tree)) if (Bool(_tOpen, p)) return true;
            return false;
        }

        /// <summary>Opens Appearance Genetics for the selected animal (the way its own button does). Null, or why it couldn't.</summary>
        public static string OpenGenetics()
        {
            if (!HasGenetics) return "Appearance Genetics isn't available.";
            var p = Find(_gen).FirstOrDefault(x => Bool(_gAvailable, x));
            if (p == null) return "Open the animal's info card first (Appearance Genetics lives next to Biology).";
            try
            {
                _gOpen.SetValue(p, true);
                if (_gBuildReport != null) _gBuildReport.Invoke(p, null);
                if (_gNextRefresh != null) _gNextRefresh.SetValue(p, Time.unscaledTime + 1f);
                var blocker = _gBlocker != null ? _gBlocker.GetValue(p) as RectTransform : null;
                if (blocker != null)
                {
                    if (_gPositionBlocker != null && _gWindowRect != null)
                        _gPositionBlocker.Invoke(_gPositionBlocker.IsStatic ? null : p, new[] { blocker, _gWindowRect.GetValue(p) });
                    blocker.gameObject.SetActive(true);
                }
                return null;
            }
            catch (Exception ex) { SkinModBase.ErrorOnce("bloodlines-genetics", "[Compat] Opening Appearance Genetics failed: " + ex.Message); return "Couldn't open Appearance Genetics (see the console)."; }
        }

        /// <summary>Opens the Family Tree for this animal. Null, or why it couldn't.</summary>
        public static string OpenTree(Animal a)
        {
            if (!HasTree) return "The Family Tree isn't available.";
            if (a == null) return "Select an animal first.";
            try
            {
                var host = Find(_gen).OrderByDescending(x => Bool(_gAvailable, x)).FirstOrDefault();
                if (host == null) return "Open the animal's info card first.";
                var tree = host.GetComponent(_tree) ?? host.gameObject.AddComponent(_tree);
                _tOpenM.Invoke(tree, new object[] { a });
                return null;
            }
            catch (Exception ex) { SkinModBase.ErrorOnce("bloodlines-tree", "[Compat] Opening the Family Tree failed: " + ex.Message); return "Couldn't open the Family Tree (see the console)."; }
        }

        /// <summary>Closes its windows (when the skin panel opens on top).</summary>
        public static void CloseAll()
        {
            if (!Present) return;
            try
            {
                foreach (var p in Find(_tree)) if (Bool(_tOpen, p)) _tClose.Invoke(p, null);
                foreach (var p in Find(_gen))
                {
                    if (!Bool(_gOpen, p)) continue;
                    _gOpen.SetValue(p, false);
                    var blocker = _gBlocker != null ? _gBlocker.GetValue(p) as RectTransform : null;
                    if (blocker != null) blocker.gameObject.SetActive(false);
                }
            }
            catch (Exception ex) { SkinModBase.ErrorOnce("bloodlines-close", "[Compat] Closing Creative Bloodlines windows failed: " + ex.Message); }
        }
    }
}
