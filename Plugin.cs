using BepInEx.Logging;
using CradleLoader;
using CradleLoader.Loader;
using XX;
using HarmonyLib;
using System;
using System.Collections.Generic;
using CradleNoels.Title;

namespace CradleNoels
{
    /// <summary>
    /// Code entry of the mod. CradleLoader generates the BepInEx plugin from Main.cminfo and derives it from this class,
    /// so there is no [BepInPlugin] here; the GUID is the package Id.
    /// </summary>
    public class Plugin : CLMod
    {
        public static Plugin PluginInstance;
        internal static new ManualLogSource Logger;
        private Harmony _harmony;

        /// <summary>Number of patch classes applied in Awake.</summary>
        internal static int PatchedClassCount;

        /// <summary>Patch classes that could not be applied on this game version, as "class: reason"; empty when all applied.</summary>
        internal static readonly List<string> PatchFailures = [];

        private void Awake()
        {
            // Plugin startup logic. PluginInstance is set first: the skin loaders read the package's resource folder from it.
            PluginInstance = this;
            Logger = base.Logger;
            _harmony = new Harmony(Info.Metadata.GUID);
            ApplyPatches();
            TitleFlow.Register();
            ShadowNoels.Install();
            MatchFlow.Install();

            Logger.LogMessage(Environment.NewLine + LOGO_PLUGIN +
                              Environment.NewLine + $"Version {Package.Version}" +
                              Environment.NewLine + "Created by Alon_, Created at 2026-4-13, Happy birthday to myself");
            CLAPI.Game.Assets.WhenReady(MTRExtension.LoadSkins);
            CLAPI.Game.Assets.WhenReady(NoelSkins.LoadPreviews);
            CLAPI.Game.Assets.WhenReady(TitleFlow.LoadPicture);
        }

        /// <summary>
        /// Same as Harmony.PatchAll, one class at a time: a class whose target changed in this game version is logged and
        /// recorded in <see cref="PatchFailures"/> instead of stopping every patch after it.
        /// </summary>
        private void ApplyPatches()
        {
            foreach (Type type in AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly))
            {
                try
                {
                    if (_harmony.CreateClassProcessor(type).Patch()?.Count > 0)
                    {
                        PatchedClassCount++;
                    }
                }
                catch (Exception e)
                {
                    Exception cause = e.InnerException ?? e;
                    PatchFailures.Add($"{type.Name}: {cause.Message}");
                    Logger.LogError($"Patch {type.FullName} failed: {cause}");
                }
            }
            Logger.LogInfo($"Applied {PatchedClassCount} patch classes, {PatchFailures.Count} failed.");
        }

        public const string LOGO_PLUGIN =
            """
             ██████╗██████╗  █████╗ ██████╗ ██╗     ███████╗  ███╗   ██╗ ██████╗ ███████╗██╗     ███████╗
            ██╔════╝██╔══██╗██╔══██╗██╔══██╗██║     ██╔════╝  ████╗  ██║██╔═══██╗██╔════╝██║     ██╔════╝
            ██║     ██████╔╝███████║██║  ██║██║     █████╗    ██╔██╗ ██║██║   ██║█████╗  ██║     ███████╗
            ██║     ██╔══██╗██╔══██║██║  ██║██║     ██╔══╝    ██║╚██╗██║██║   ██║██╔══╝  ██║     ╚════██║
            ╚██████╗██║  ██║██║  ██║██████╔╝███████╗███████╗  ██║ ╚████║╚██████╔╝███████╗███████╗███████║
             ╚═════╝╚═╝  ╚═╝╚═╝  ╚═╝╚═════╝ ╚══════╝╚══════╝  ╚═╝  ╚═══╝ ╚═════╝ ╚══════╝╚══════╝╚══════╝
            """;

        private void OnApplicationQuit()
        {
            TitleFlow.StopSession();
            ReleaseOwnedResources();
        }

        private void OnDestroy()
        {
            TitleFlow.StopSession();
            ReleaseOwnedResources();
            StopAllCoroutines();
            _harmony?.UnpatchSelf();
        }

        private void ReleaseOwnedResources()
        {
            if (CLAPI.Res.TryGet(Info.Metadata.GUID, out var resources))
                resources.Own.ReleaseAll();
        }
    }
}
