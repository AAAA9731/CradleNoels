using System;
using CradleLoader;
using CradleLoader.Res;
using UnityEngine;
using XX;

namespace CradleNoels
{
    /// <summary>Noel skin family: the vanilla Noel, the inverse Noel, or a color Noel (see <see cref="ColorNoelColor"/>).</summary>
    public enum NoelType { Normal, Inverse, ColorNoel }

    /// <summary>Color of a color Noel.</summary>
    public enum ColorNoelColor { Red, Orange, Yellow, Green, Cyan, Blue, Purple, Magenta }

    /// <summary>
    /// Noel skins as the multiplayer screens see them: skin indices, display names, and the preview frames of each skin.
    /// Skin index 0 is the normal Noel, 1 the inverse Noel, 2..9 the <see cref="ColorNoelColor"/> values in order.
    /// </summary>
    public static class NoelSkins
    {
        /// <summary>Number of skins.</summary>
        public const int Count = 10;

        /// <summary>Number of preview frames per skin.</summary>
        public const int PreviewFrames = 12;

        /// <summary>Skin keys in index order.</summary>
        public static readonly string[] Keys = { "normal", "inverse", "red", "orange", "yellow", "green", "cyan", "blue", "purple", "magenta" };

        /// <summary>Preview frames by [skin][frame], null until <see cref="LoadPreviews"/> has run.</summary>
        public static Texture2D[][] Previews { get; private set; }

        /// <summary>Whether the preview frames are loaded.</summary>
        public static bool PreviewsReady => Previews != null;

        /// <summary>Skin family of a skin index.</summary>
        public static NoelType TypeOf(int skin) => skin switch
        {
            0 => NoelType.Normal,
            1 => NoelType.Inverse,
            _ => NoelType.ColorNoel,
        };

        /// <summary>Color of a color skin; default for the normal and inverse Noels.</summary>
        public static ColorNoelColor ColorOf(int skin) => skin >= 2 && skin < Count ? (ColorNoelColor)(skin - 2) : default;

        /// <summary>Skin index of a key (case-insensitive), or -1 when unknown.</summary>
        public static int IndexOf(string key) => Array.FindIndex(Keys, k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));

        /// <summary>Localized display name of a skin; "?" for an index out of range.</summary>
        public static string DisplayName(int skin) => skin < 0 || skin >= Count ? "?" : TX.Get("cradlenoels_skin_" + Keys[skin], null);

        /// <summary>Path of a preview frame, relative to the package's Res folder, without the extension.</summary>
        public static string PreviewFile(int skin, int frame) =>
            "pics/preview_noel" + (skin == 0 ? "" : "_" + Keys[skin]) + frame.ToString("00");

        /// <summary>
        /// Loads every preview frame from the package's Res folder. Runs once, when the game's assets are ready
        /// (registered in Plugin.Awake with CLAPI.Game.Assets.WhenReady).
        /// </summary>
        public static void LoadPreviews()
        {
            ModResources res = CLAPI.Res.For(Plugin.PluginInstance.Info.Metadata.GUID).MountDefault();
            var previews = new Texture2D[Count][];
            for (int skin = 0; skin < Count; skin++)
            {
                previews[skin] = new Texture2D[PreviewFrames];
                for (int frame = 0; frame < PreviewFrames; frame++)
                {
                    previews[skin][frame] = res.Own.Texture(PreviewFile(skin, frame));
                }
            }
            Previews = previews;
        }
    }
}
