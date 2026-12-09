using BepInEx.Logging;
using CradleLoader;
using CradleLoader.Loader;
using nel.title;
using XX;
using HarmonyLib;
using System;
using System.Collections.Generic;
using CradleNoels.Networking;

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

        /// <summary>CATEG value CradleLoader assigned to the "Multiplayer" game menu category; -1 until registered.</summary>
        internal static int MultiplayerCategory = -1;

        private void Awake()
        {
            // Plugin startup logic. PluginInstance is set first: MTRExtension.Load reads the package's resource folder from it.
            PluginInstance = this;
            Logger = base.Logger;
            _harmony = new Harmony(Info.Metadata.GUID);
            ApplyPatches();
            RegisterMenus();

            Logger.LogMessage(Environment.NewLine + LOGO_PLUGIN +
                              Environment.NewLine + $"Version {Package.Version}" +
                              Environment.NewLine + "Created by Alon_, Created at 2026-4-13, Happy birthday to myself");
            MTRExtension.Load();
            ReceiveMessageManager.Init();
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

        /// <summary>Title screen button and game menu category, through CradleLoader instead of patching the vanilla menus.</summary>
        private static void RegisterMenus()
        {
            // After "New Game" and "Continue".
            CLAPI.MainMenu.AddButton("&&btn_multiplayer", OnMultiplayerButton, 2);
            MultiplayerCategory = CLAPI.Game.Menu.AddCategory("&&multiplayer_cata", UiGMCMultiplayer.Build, () => DB.IsMultiplayer);
        }

        /// <summary>Opens the host/client choice: the title goes to its difficulty-select state and Patch_SceneTitleTemp_changeState swaps in UITitleMultiplayerConfirm.</summary>
        private static void OnMultiplayerButton()
        {
            SceneTitleTemp title = UnityEngine.Object.FindObjectOfType<SceneTitleTemp>();
            if (title == null)
            {
                return;
            }
            DB.CNUIClicking = true;
            title.changeState(SceneTitleTemp.STATE.DIFF_SELECT);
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

        private void OnDestroy()
        {
            StopAllCoroutines();
            _harmony?.UnpatchSelf();
        }
    }
}
