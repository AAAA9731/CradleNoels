using CradleLoader;
using CradleLoader.DevConsole;
using CradleNoels.Host;
using CradleNoels.Localization;
using CradleNoels.Room;
using CradleNoels.Title;
using System.Net;
using System.Net.Sockets;
using HarmonyLib;
using nel;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using XX;

namespace CradleNoels
{
    /// <summary>
    /// Self test for automated runs (CradleAgent): <c>aaaa.cradlenoels.selftest</c> at the title screen,
    /// <c>aaaa.cradlenoels.selftest true</c> in the game world, which also builds every skin's pose table.
    /// Returns "PASS ..." or throws "FAIL: ..." listing every failed check.
    /// </summary>
    internal static class SelfTest
    {
        [CLCommand("aaaa.cradlenoels.selftest", Description = "CradleNoels self test; pass true in the game world to also check the Noel variants.")]
        private static string Run(bool inGame = false)
        {
            var fails = new List<string>();
            var notes = new List<string>();
            Check(fails, notes, "patches", CheckPatches);
            Check(fails, notes, "menus", CheckMenus);
            Check(fails, notes, "resources", CheckResources);
            Check(fails, notes, "skins", CheckSkins);
            Check(fails, notes, "previews", CheckPreviews);
            Check(fails, notes, "localization", CheckLocalization);
            Check(fails, notes, "host settings", CheckHostConfig);
            Check(fails, notes, "room danger", CheckRoomDanger);
            Check(fails, notes, "room contents", CheckRoomContents);
            Check(fails, notes, "shadow noel", () => CheckShadowNoel(inGame));
            Check(fails, notes, "snapshot stream", CheckSnapshotStream);
            Check(fails, notes, "round sequence", () => CheckRotation(RoomBattlefield.Load()));
            if (inGame)
            {
                Check(fails, notes, "noel variants", CheckNoelVariants);
            }
            if (fails.Count > 0)
            {
                throw new Exception("FAIL: " + string.Join("; ", fails));
            }
            return "PASS aaaa.cradlenoels.selftest" + (inGame ? " (in game)" : "") + ": " + string.Join("; ", notes);
        }

        /// <summary>Runs one check; a check returns a short note on success and throws (or returns "FAIL ...") on failure.</summary>
        private static void Check(List<string> fails, List<string> notes, string name, Func<string> check)
        {
            try
            {
                notes.Add($"{name}: {check()}");
            }
            catch (Exception e)
            {
                fails.Add($"{name}: {e.Message}");
            }
        }

        private static string CheckPatches()
        {
            int expected = AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly)
                .Count(t => t.GetCustomAttributes(typeof(HarmonyPatch), false).Length > 0);
            if (Plugin.PatchFailures.Count > 0)
            {
                throw new Exception($"{Plugin.PatchFailures.Count} failed: {string.Join(" | ", Plugin.PatchFailures)}");
            }
            if (Plugin.PatchedClassCount != expected)
            {
                throw new Exception($"{Plugin.PatchedClassCount} of {expected} patch classes applied");
            }
            return $"{expected}/{expected} classes";
        }

        private static string CheckMenus()
        {
            // CradleLoader has no public query for title buttons; read its key list (test only).
            FieldInfo keysField = CLAPI.MainMenu.GetType().GetField("buttonKeys", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new Exception("cannot read CradleLoader's title button list");
            var keys = (IEnumerable<string>)keysField.GetValue(CLAPI.MainMenu);
            if (!keys.Contains(TitleFlow.ButtonName))
            {
                throw new Exception($"title button {TitleFlow.ButtonName} not registered");
            }
            if (TitleFlow.HostConfig == null || TitleFlow.RoomPanel == null)
            {
                throw new Exception("multiplayer panels not created");
            }
            if (MultiplayerModeSelector.Picture == null)
            {
                throw new Exception("host/client picture not loaded (TitleFlow.LoadPicture has not run)");
            }
            return "title button, host/client page, host settings and room panels";
        }

        private static string CheckResources()
        {
            string res = Plugin.PluginInstance.Package.ResDirectory;
            var missing = new List<string>();
            List<string> skins = SkinFiles();
            foreach (string name in skins)
            {
                foreach (string file in new[] { name + ".pxl", name + ".png" })
                {
                    if (!File.Exists(Path.Combine(res, "pxls", file))) missing.Add("Res/pxls/" + file);
                }
            }
            for (int skin = 0; skin < NoelSkins.Count; skin++)
            {
                for (int frame = 0; frame < NoelSkins.PreviewFrames; frame++)
                {
                    string file = NoelSkins.PreviewFile(skin, frame) + ".png";
                    if (!File.Exists(Path.Combine(res, file))) missing.Add("Res/" + file);
                }
            }
            int pics = Directory.GetFiles(Path.Combine(res, "pics"), "*.png").Length;
            int expectedPics = NoelSkins.Count * NoelSkins.PreviewFrames;
            if (pics != expectedPics) missing.Add($"Res/pics has {pics} images, expected {expectedPics}");
            if (!File.Exists(Path.Combine(res, "title", "multiplayer.png"))) missing.Add("Res/title/multiplayer.png");
            if (Directory.Exists(Path.Combine(Application.streamingAssetsPath, "CradleNoels"))) missing.Add("game StreamingAssets/CradleNoels folder (the mod must not copy files there)");
            if (missing.Count > 0)
            {
                throw new Exception("missing " + string.Join(", ", missing.Take(8)) + (missing.Count > 8 ? $" and {missing.Count - 8} more" : ""));
            }
            return $"{skins.Count} skin characters (.pxl + .png), {pics} preview frames (.png), host/client picture";
        }

        /// <summary>Every preview frame of every skin is loaded, the same size, and uses point filtering (pixel art).</summary>
        private static string CheckPreviews()
        {
            if (!NoelSkins.PreviewsReady)
            {
                throw new Exception("previews were not loaded (LoadPreviews has not run)");
            }
            var problems = new List<string>();
            Texture2D first = null;
            for (int skin = 0; skin < NoelSkins.Count; skin++)
            {
                for (int frame = 0; frame < NoelSkins.PreviewFrames; frame++)
                {
                    Texture2D texture = NoelSkins.Previews[skin][frame];
                    string name = NoelSkins.PreviewFile(skin, frame);
                    if (texture == null)
                    {
                        problems.Add(name + " not loaded");
                        continue;
                    }
                    first ??= texture;
                    if (texture.width != first.width || texture.height != first.height)
                    {
                        problems.Add($"{name} is {texture.width}x{texture.height}");
                    }
                    if (texture.filterMode != FilterMode.Point)
                    {
                        problems.Add($"{name} filter {texture.filterMode}");
                    }
                }
            }
            if (problems.Count > 0)
            {
                throw new Exception(string.Join(", ", problems.Take(8)) + (problems.Count > 8 ? $" and {problems.Count - 8} more" : ""));
            }
            return $"{NoelSkins.Count} skins x {NoelSkins.PreviewFrames} frames, {first.width}x{first.height}";
        }

        /// <summary>
        /// Every key of Localization/CradleNoelsText.clang (the properties of its generated class) is registered with CradleLoader and
        /// resolves through the game's TX.Get in the current language, as the mod's UI looks texts up.
        /// </summary>
        private static string CheckLocalization()
        {
            Type texts = typeof(Plugin).Assembly.GetTypes().FirstOrDefault(t => t.Name == "CradleNoelsText")
                ?? throw new Exception("generated class CradleNoelsText not found");
            string[] keys = texts.GetProperties(BindingFlags.Public | BindingFlags.Static).Select(p => p.Name).ToArray();
            if (keys.Length == 0 || keys.Any(k => !k.StartsWith("cradlenoels_")))
            {
                throw new Exception($"unexpected keys in CradleNoelsText: {keys.Length}, first {keys.FirstOrDefault()}");
            }
            string[] missing = keys.Where(k => !CLAPI.Localization.Contains(k) || string.IsNullOrEmpty(TX.Get(k, null))).ToArray();
            if (missing.Length > 0)
            {
                throw new Exception($"{missing.Length} keys without text: " + string.Join(", ", missing.Take(8)));
            }
            return $"{keys.Length} keys resolve in {TX.getCurrentFamilyName()}";
        }

        /// <summary>
        /// Checks host settings, port validation, and the ping threshold used by the room.
        /// </summary>
        private static string CheckRoomDanger()
        {
            var settings = new RoomMatchSettings { InitialDanger = 165 };
            if (settings.InitialDanger != 160 || settings.DangerAfterBattle(158, 7) != 160)
                throw new Exception("Vanilla danger cap did not apply to both starting and earned danger.");

            settings.UnlockDangerCap = true;
            settings.InitialDanger = 165;
            if (settings.InitialDanger != 165 || settings.DangerAfterBattle(158, 7) != 165)
                throw new Exception("Unlocked danger was capped at the start or after battle.");

            settings.UnlockDangerCap = false;
            if (settings.InitialDanger != 160)
                throw new Exception("Restoring the vanilla cap left the starting danger above it.");
            return "starting and post-battle danger follow the room cap";
        }

        /// <summary>
        /// Each content list has vanilla entries, kinds stay in their own list, and the disabled lists survive both
        /// the saved preset and the network format.
        /// </summary>
        private static string CheckRoomContents()
        {
            var notes = new List<string>();
            var settings = new RoomMatchSettings();
            var catalogs = new Dictionary<RoomCategory, IReadOnlyList<RoomCatalogEntry>>();
            foreach (var category in new[] { RoomCategory.Items, RoomCategory.Plugins, RoomCategory.Skills, RoomCategory.Magic })
            {
                var rows = catalogs[category] = RoomCatalog.Read(category);
                if (rows.Count == 0) throw new Exception(category + " catalog is empty");
                var wrong = rows.FirstOrDefault(row => RoomCategories.Of(row.Kind) != category);
                if (wrong != null) throw new Exception($"{wrong.Key} ({wrong.Kind}) is listed under {category}");
                if (rows.Select(row => row.Key).Distinct().Count() != rows.Count) throw new Exception(category + " has duplicate keys");
                notes.Add($"{category} {rows.Count}");
                var list = settings.ListFor(category);
                list.Add(new RoomConfigEntry(rows[0]) { Quantity = category == RoomCategory.Items ? 3 : 1 });
                list.Add(new RoomConfigEntry(rows[rows.Count - 1]));
            }

            var catalog = new Network.RoomWireCatalog(RoomBattlefield.Load, category => RoomCatalog.Read(category));
            void Compare(RoomMatchSettings copy, string via)
            {
                foreach (var category in catalogs.Keys)
                {
                    var expected = settings.ListFor(category).Select(e => (e.Kind, e.Key, e.Quantity));
                    var actual = copy.ListFor(category).Select(e => (e.Kind, e.Key, e.Quantity));
                    if (!expected.SequenceEqual(actual)) throw new Exception($"{category} changed through {via}");
                }
            }

            var json = Network.MatchConfiguration.Encode(settings);
            var preset = new RoomMatchSettings();
            Network.MatchConfiguration.Decode(json).Apply(preset, catalog);
            Compare(preset, "the saved preset");

            // Presets saved before these lists existed have no such properties.
            var old = Newtonsoft.Json.Linq.JObject.Parse(System.Text.Encoding.UTF8.GetString(json));
            foreach (var name in new[] { "disabledPlugins", "disabledSkills", "disabledMagic" }) old.Remove(name);
            var legacy = new RoomMatchSettings();
            Network.MatchConfiguration.Decode(System.Text.Encoding.UTF8.GetBytes(old.ToString())).Apply(legacy, catalog);
            if (legacy.DisabledPlugins.Count + legacy.DisabledSkills.Count + legacy.DisabledMagic.Count != 0)
                throw new Exception("An old preset did not decode as nothing disabled");

            var writer = new LiteNetLib.Utils.NetDataWriter();
            Network.RoomWire.WriteSettings(writer, settings);
            var reader = new LiteNetLib.Utils.NetDataReader(writer.CopyData());
            reader.GetByte();
            var received = new RoomMatchSettings();
            Network.RoomWire.ReadSettings(reader, received, catalog);
            Compare(received, "the network");
            return string.Join(", ", notes);
        }

        /// <summary>The delta stream: round trip within the quantization, nothing sent when nothing changed, small deltas, keyframe repair after loss.</summary>
        private static string CheckSnapshotStream()
        {
            var sent = new NoelSnapshot
            {
                MapKey = "forest_01", X = 20.53f, Y = 14.25f, Pose = "walk", Aim = 2, Hp = 120, Mp = 80, MaxHp = 200, MaxMp = 100,
                State = 3, CaneKey = "cane_wood", CaneGrade = 2, ChantMagic = true, MagicAgR = -1.234f, MagicT = 17.5f, IsAtkO = true
            };
            var encoder = new NoelSnapshotEncoder();
            var decoder = new NoelSnapshotDecoder();
            var writer = new LiteNetLib.Utils.NetDataWriter();
            double now = 100;

            bool Send(NoelSnapshotDecoder to, bool deliver = true)
            {
                writer.Reset();
                if (!encoder.Write(writer, sent, now)) return false;
                if (deliver) to.Read(new LiteNetLib.Utils.NetDataReader(writer.CopyData()));
                return true;
            }

            if (!Send(decoder)) throw new Exception("The first packet was not written");
            int keyframeBytes = writer.Length;
            var got = decoder.Current;
            if (got.MapKey != sent.MapKey || got.Pose != sent.Pose || got.CaneKey != sent.CaneKey || got.Hp != sent.Hp || got.MaxMp != sent.MaxMp
                || got.State != sent.State || got.Aim != sent.Aim || !got.ChantMagic || !got.IsAtkO || got.IsCrouch
                || Math.Abs(got.X - sent.X) > 0.02f || Math.Abs(got.Y - sent.Y) > 0.02f || Math.Abs(got.MagicAgR - sent.MagicAgR) > 0.002f
                || Math.Abs(got.MagicT - sent.MagicT) > 0.2f)
                throw new Exception("The keyframe did not round trip");

            now += 0.05;
            if (Send(decoder)) throw new Exception("An unchanged state was sent");
            sent.X += 0.4f;
            now += 0.05;
            if (!Send(decoder)) throw new Exception("A moved player was not sent");
            int deltaBytes = writer.Length;
            if (deltaBytes > 12 || deltaBytes * 4 > keyframeBytes) throw new Exception($"A step costs {deltaBytes} bytes against {keyframeBytes} for a keyframe");
            if (Math.Abs(decoder.Current.X - sent.X) > 0.02f || decoder.Current.Pose != "walk") throw new Exception("A delta did not apply");

            // A listener that missed the keyframe must not apply deltas to blank state, and a lost one-off change returns with the next keyframe.
            var late = new NoelSnapshotDecoder();
            sent.Pose = "run";
            now += 0.05;
            Send(late);
            if (late.Current.Pose == "run") throw new Exception("A delta applied before any keyframe");
            now += 1.1;
            Send(late);
            if (late.Current.Pose != "run" || late.Current.MapKey != "forest_01") throw new Exception("The next keyframe did not repair the stream");
            return $"keyframe {keyframeBytes} B, step {deltaBytes} B";
        }

        /// <summary>Remote Noel bookkeeping and nickname sizing; in the game world it also reads the player's own snapshot.</summary>
        private static string CheckShadowNoel(bool inGame)
        {
            if (ShadowNoelNickname.DisplayWidth("abc") != 3 || ShadowNoelNickname.DisplayWidth("<b>ab</b>") != 2
                || ShadowNoelNickname.DisplayWidth("名前") != 4)
                throw new Exception("Nickname width does not skip tags or double wide characters");

            const int id = 912345;
            var added = ShadowNoels.Add(id, new ShadowNoelProfile { Nickname = "  " });
            try
            {
                if (ShadowNoels.Add(id, added.Profile) != added) throw new Exception("Adding a player twice made two entries");
                if (!added.DisplayName.EndsWith(" " + id, StringComparison.Ordinal))
                    throw new Exception("A blank nickname did not fall back to the player number: " + added.DisplayName);
                ShadowNoels.Receive(id, new NoelSnapshot { MapKey = "none" });
                if (added.Snapshot?.MapKey != "none") throw new Exception("A received snapshot was not stored");
            }
            finally
            {
                ShadowNoels.Remove(id);
            }
            if (ShadowNoels.Instances.ContainsKey(id)) throw new Exception("A removed player is still listed");

            if (!inGame) return "bookkeeping";
            var player = ShadowNoels.LocalPlayer ?? throw new Exception("The game created no player");
            var snapshot = NoelSnapshot.Capture(player) ?? throw new Exception("The player could not be read");
            if (snapshot.MapKey != player.Mp.key || string.IsNullOrEmpty(snapshot.Pose) || snapshot.MaxHp <= 0)
                throw new Exception("The player's snapshot is incomplete");
            return $"bookkeeping, snapshot in {snapshot.MapKey} ({snapshot.Pose})";
        }

        private static string CheckRotation(IReadOnlyList<RoomBattlefield> areas)
        {
            var settings = new RoomMatchSettings { MainMode = GameMode.PvPvE, Rounds = 96 };
            var plan = new RoomRotation(settings, areas, 722);
            var firstTier = new HashSet<string>();
            for (int i = 0; i < plan.Count; i++)
            {
                var round = plan.RoundAt(i);
                if (round.Map.Region != (i % 8 < 4 ? "forest" : "mount") || round.Map.Grade != i % 4 + 1 ||
                    round.Enemies != null || plan.RoundAt(i).Map != round.Map)
                    throw new Exception($"Wrong default encounter at round {i + 1}");
                if (i % 8 == 0) firstTier.Add(round.Map.Label);
            }
            if (firstTier.Count < 2) throw new Exception("Default route never varied its first battlefield");

            settings.Mode = RotationMode.Random;
            settings.MinStrength = 2;
            settings.MaxStrength = 4;
            foreach (int variation in new[] { 0, 100 })
            {
                settings.Randomness = variation;
                plan = new RoomRotation(settings, areas, 25);
                var grades = new HashSet<int>();
                for (int i = 0; i < plan.Count; i++)
                {
                    var round = plan.RoundAt(i);
                    grades.Add(round.Map.Grade);
                    if (round.Enemies.Count == 0 || round.Enemies.Keys.Except(round.Map.EnemyKeys).Any())
                        throw new Exception("Random enemies came from outside the chosen battlefield");
                }
                if (!grades.SetEquals(variation == 0 ? new[] { 3 } : new[] { 2, 3, 4 }))
                    throw new Exception("Randomness or grade bounds failed");
            }

            settings.Mode = RotationMode.Custom;
            var slot = new RoomRoundSlot(areas[0]);
            settings.Sequence.Add(slot);
            settings.Sequence.Add(new RoomRoundSlot(areas[0]));
            slot.Encounter.UseNative = false;
            var enemy = new RoomCatalogEntry("test", "test", RoomEntryKind.Enemy);
            slot.Encounter.Enemies.Add(new RoomConfigEntry(enemy) { Quantity = 7 });
            slot.SelectMap(areas[1]);
            if (!slot.Encounter.UseNative || slot.Encounter.Enemies.Count != 0)
                throw new Exception("Map replacement carried over the previous enemy list");
            slot.SelectMap(areas[0]);
            settings.Sequence.Move(0, 1);
            plan = settings.CreateRotation(areas);
            slot.Encounter.Enemies.Clear();
            if (plan.Count != 2 || plan.RoundAt(0).Enemies != null || plan.RoundAt(1).Enemies["test"] != 7 ||
                settings.CreateRotation(areas).RoundAt(1).Enemies.Count != 0)
                throw new Exception("Per-round overrides, map restoration, ordering or empty encounter failed");

            foreach (EnemySpawnMode mode in Enum.GetValues(typeof(EnemySpawnMode)))
            {
                settings.SpawnMode = mode;
                plan = settings.CreateRotation(areas);
                int host = plan.CountForSpawner(7, 4, true);
                int peer = plan.CountForSpawner(7, 4, false);
                if (host != (mode == EnemySpawnMode.SmartAverage ? 4 : 7) ||
                    peer != (mode == EnemySpawnMode.StarterOnly ? 0 : host) || plan.CountForSpawner(7, 1, true) != 7)
                    throw new Exception($"Wrong per-player spawn count for {mode}");
            }
            settings.MainMode = GameMode.PvP;
            plan = settings.CreateRotation(areas);
            if (plan.RoundAt(0).Enemies?.Count != 0 || plan.CountForSpawner(7, 4, true) != 0)
                throw new Exception("Pure PvP must suppress map encounters and spawning");
            return "default loop, random grades/local pools, custom overrides, PvP and legacy spawn counts";
        }

        private static string CheckHostConfig()
        {
            var vm = new HostConfigViewModel();
            HostRoomSettings roomSettings = null;
            vm.RoomCreated += settings => roomSettings = settings;
            void Expect(bool ok, string step)
            {
                if (!ok)
                {
                    throw new Exception("host settings step failed: " + step);
                }
            }
            Expect(vm.Port == HostConfigViewModel.DefaultPort && vm.Password == ""
                && vm.KickPingThresholdMs == 600 && vm.Status == "", "1 defaults");
            vm.Port = 70000;
            Expect(vm.Port == 65535, "2 port limit");
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                vm.Port = ((IPEndPoint)listener.LocalEndpoint).Port;
                vm.Create();
                Expect(vm.Status.Contains(vm.Port.ToString()) && roomSettings == null, "3 port in use");
            }
            finally
            {
                listener.Stop();
            }
            vm.Password = "test-room";
            vm.Create();
            Expect(vm.Status == "" && roomSettings != null && roomSettings.Port == vm.Port
                && roomSettings.Password == vm.Password, "4 room received the selected settings");
            Expect(!roomSettings.ShouldKickForPing(600) && roomSettings.ShouldKickForPing(601), "5 default ping limit");

            vm.KickPingThresholdMs = 750;
            vm.Create();
            Expect(roomSettings.KickPingThresholdMs == 750 && !roomSettings.ShouldKickForPing(750)
                && roomSettings.ShouldKickForPing(751), "6 custom ping limit");
            return "room settings, port validation, and ping limit ok";
        }

        /// <summary>File names of every skin character under Res/pxls.</summary>
        private static List<string> SkinFiles() =>
            new[] { "noel_inverse", "noel_inverse_r18", "noel_inverse_magic" }
                .Concat(Enum.GetValues(typeof(ColorNoelColor)).Cast<ColorNoelColor>()
                    .SelectMany(c => new[] { MTRExtension.GetColorNoelName(c), MTRExtension.GetColorNoelMagicName(c) }))
                .ToList();

        /// <summary>Skins loaded through CradleLoader: every skin ready, each character registered under the mod's title, pose containers created.</summary>
        private static string CheckSkins()
        {
            var colors = Enum.GetValues(typeof(ColorNoelColor)).Cast<ColorNoelColor>().ToList();
            var problems = new List<string>();
            if (!MTRExtension.IsSkinReady(NoelType.Inverse, default)) problems.Add("inverse not ready");
            problems.AddRange(colors.Where(c => !MTRExtension.IsSkinReady(NoelType.ColorNoel, c)).Select(c => $"{c} not ready"));
            string prefix = "pr:" + Plugin.PluginInstance.Info.Metadata.GUID + "/";
            foreach (string file in SkinFiles())
            {
                string title;
                try
                {
                    title = MTRExtension.SkinTitle(file);
                }
                catch (KeyNotFoundException)
                {
                    throw new Exception("skins were not loaded (LoadSkins has not run)");
                }
                if (!title.StartsWith(prefix)) problems.Add($"{file} has title {title}");
            }
            if (MTRExtension.PConNoelIAnim == null) problems.Add("no inverse pose container");
            problems.AddRange(colors.Where(c => MTRExtension.GetPrPoseContainer(c) == null).Select(c => $"no {c} pose container"));
            if (problems.Count > 0)
            {
                throw new Exception(string.Join(", ", problems.Take(8)) + (problems.Count > 8 ? $" and {problems.Count - 8} more" : ""));
            }
            return $"inverse + {colors.Count} colors ready, {SkinFiles().Count} characters";
        }

        /// <summary>
        /// In the game world: every skin's pose container builds its pose table from the CradleLoader characters, as creating a
        /// player animator does.
        /// </summary>
        private static string CheckNoelVariants()
        {
            var colors = Enum.GetValues(typeof(ColorNoelColor)).Cast<ColorNoelColor>().ToList();
            var problems = new List<string>();
            int poses = 0;
            void Init(string skin, PrPoseContainer container, string[][] characters)
            {
                if (!container.iniPxlResourcesASync<PRNoel.OUTFIT>(characters, 56f, CaneManager.DefaultCane) || container.MainPxl == null)
                {
                    problems.Add($"{skin} poses");
                    return;
                }
                poses += container.OPoseType.Count;
            }
            Init("inverse", MTRExtension.PConNoelIAnim, MTRExtension.Anoel_inverse_pxls);
            foreach (ColorNoelColor c in colors)
            {
                Init(c.ToString(), MTRExtension.GetPrPoseContainer(c), MTRExtension.GetColorNoelPxlsFull(c));
            }
            if (problems.Count > 0)
            {
                throw new Exception("not loaded: " + string.Join(", ", problems));
            }
            return $"inverse + {colors.Count} colors, {poses} poses";
        }
    }
}
