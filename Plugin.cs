using BepInEx.Logging;
using CradleLoader;
using CradleLoader.Infra;
using CradleLoader.Loader;
using HarmonyLib;
using System;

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

        internal static HarmonyPatchResult PatchResult { get; private set; }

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

        private void ApplyPatches()
        {
            PatchResult = HarmonyPatches.Apply(_harmony, typeof(Plugin).Assembly);
            foreach (var failure in PatchResult.Failures)
            {
                Exception cause = failure.Exception.InnerException ?? failure.Exception;
                Logger.LogError($"Patch {failure.PatchClass.FullName} failed: {cause}");
            }
            Logger.LogInfo($"Applied {PatchResult.AppliedClassCount} patch classes, {PatchResult.Failures.Count} failed.");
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
