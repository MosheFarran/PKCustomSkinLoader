using System;
using System.Reflection;
using UnityEngine;

namespace PKSkinLoader
{
    /// <summary>
    /// Loads PNG/JPG bytes into a texture. Update 18 (Unity 6.3) added a ReadOnlySpan version of ImageConversion.LoadImage
    /// that our .NET 4.8 build can't compile against, so we look up the old byte[] version once and call that.
    /// </summary>
    internal static class PngLoad
    {
        private static Func<Texture2D, byte[], bool, bool> _load;

        public static bool Into(Texture2D tex, byte[] data, bool markNonReadable)
        {
            if (_load == null)
            {
                MethodInfo m = typeof(ImageConversion).GetMethod("LoadImage", BindingFlags.Public | BindingFlags.Static, null,
                    new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) }, null);
                if (m == null) throw new MissingMethodException("ImageConversion.LoadImage(Texture2D, byte[], bool) not found");
                _load = (Func<Texture2D, byte[], bool, bool>)Delegate.CreateDelegate(typeof(Func<Texture2D, byte[], bool, bool>), m);
            }
            return _load(tex, data, markNonReadable);
        }
    }
}
