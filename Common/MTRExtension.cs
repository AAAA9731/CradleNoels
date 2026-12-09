using m2d;
using nel;
using PixelLiner;
using System;
using System.Collections.Generic;
using System.Linq;
using CradleLoader;
using CradleLoader.Res;
using CradleLoader.Res.Pxls;
using UnityEngine;
using XX;

namespace CradleNoels
{
    public static class MTRExtension
    {
        public static string[][] Anoel_inverse_pxls
        {
            get =>
            [
                [SkinTitle("noel_inverse"), SkinTitle("noel_inverse_r18"), SkinTitle("noel_inverse_magic")]
            ];
        }

        static Dictionary<ColorNoelColor, PrPoseContainer> colorDics = [];

        public static string GetColorNoelName(ColorNoelColor color) => "noel_" + color.ToString().ToLower();
        public static string GetColorNoelMagicName(ColorNoelColor color) => "noel_magic_" + color.ToString().ToLower();

        public static string[][] GetColorNoelPxlsFull(ColorNoelColor color) => [[SkinTitle(GetColorNoelName(color)), SkinTitle(GetColorNoelMagicName(color))]];

        /// <summary>Skin characters loaded through CradleLoader, by file name under Res/pxls (e.g. "noel_blue").</summary>
        static readonly Dictionary<string, PxlsCharacterHandle> skinHandles = [];

        /// <summary>File names of the inverse Noel's characters, main character first.</summary>
        static readonly string[] InverseSkinFiles = ["noel_inverse", "noel_inverse_r18", "noel_inverse_magic"];

        /// <summary>Title the game knows a skin character by, for pose container lists and pixel animators.</summary>
        public static string SkinTitle(string fileName) => skinHandles[fileName].Title;

        /// <summary>File names of a skin's characters.</summary>
        static IEnumerable<string> SkinFiles(NoelType type, ColorNoelColor color) => type switch
        {
            NoelType.Inverse => InverseSkinFiles,
            NoelType.ColorNoel => [GetColorNoelName(color), GetColorNoelMagicName(color)],
            _ => [],
        };

        /// <summary>
        /// Whether a skin can be used: its characters finished loading. A skin that is not ready (still parsing, or failed) is
        /// shown as the normal Noel instead; the vanilla Noel is always ready.
        /// </summary>
        public static bool IsSkinReady(NoelType type, ColorNoelColor color)
        {
            foreach (string file in SkinFiles(type, color))
            {
                if (!skinHandles.TryGetValue(file, out PxlsCharacterHandle handle) || !handle.IsReady)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Loads the skin characters through CradleLoader and creates their pose containers. Runs once, when the game's assets are
        /// ready (registered in Plugin.Awake with CLAPI.Game.Assets.WhenReady).
        /// </summary>
        public static void LoadSkins()
        {
            ModResources res = CLAPI.Res.For(Plugin.PluginInstance.Info.Metadata.GUID).MountDefault();
            IEnumerable<string> files = InverseSkinFiles;
            foreach (ColorNoelColor color in Enum.GetValues(typeof(ColorNoelColor)))
            {
                files = files.Concat([GetColorNoelName(color), GetColorNoelMagicName(color)]);
            }
            foreach (string file in files)
            {
                PxlsCharacterHandle handle = res.Own.Pxls("pxls/" + file);
                handle.Faulted += h => Plugin.Logger.LogError($"Skin character {file} failed to load: {h.Error?.Message}");
                skinHandles[file] = handle;
            }
            PConNoelIAnim = CreatePoseContainer("noel_inverse");
            foreach (ColorNoelColor color in Enum.GetValues(typeof(ColorNoelColor)))
            {
                colorDics[color] = CreatePoseContainer(GetColorNoelName(color));
            }
        }

        public static PrPoseContainer GetPrPoseContainer(ColorNoelColor color) => colorDics[color];

        public static PrPoseContainer PConNoelIAnim;

        /// <summary>
        /// Pose container for a skin, built like the vanilla Noel's. The characters come from CradleLoader with their textures
        /// already bound, so pxl_dir is empty: the container's MTI texture reloading is only used by the game's debug color changer.
        /// </summary>
        static PrPoseContainer CreatePoseContainer(string name)
        {
            return new PrPoseContainer(name, "", "_", delegate (PxlFrame F, float rCLENB)
            {
                return M2PxlAnimator.getRodPosS(rCLENB, F, out float _, out float _, "rod", "ROD", 0.5f, 0f, ALIGN.LEFT, ALIGNY.MIDDLE, 2, "rodeff");
            });
        }
    }
}
