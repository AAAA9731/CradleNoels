using CradleLoader;
using CradleLoader.DevConsole;
using CradleNoels.Host;
using CradleNoels.Localization;
using CradleNoels.Network;
using CradleNoels.Room;
using CradleNoels.Title;
using System.Net;
using System.Net.Sockets;
using HarmonyLib;
using LiteNetLib.Utils;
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
            Check(fails, notes, "world clock", CheckClock);
            Check(fails, notes, "map weather", CheckWeather);
            Check(fails, notes, "spawn layout", CheckSpawns);
            Check(fails, notes, "arena bottom spikes", CheckBottomSpikes);
            Check(fails, notes, "match messages", CheckMatchMessages);
            Check(fails, notes, "simulation messages", CheckSimulationMessages);
            Check(fails, notes, "mod list", CheckModList);
            Check(fails, notes, "rescue and elimination", CheckReferee);
            Check(fails, notes, "magic visual stream", CheckMagicVisuals);
            Check(fails, notes, "round sequence", () => CheckRotation(RoomBattlefield.Load()));
            Check(fails, notes, "boss wire", CheckBossWire);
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

            settings.InitialDanger = 100;
            settings.DangerPerRound = 20;
            if (settings.DangerAt(0) != 100 || settings.DangerAt(2) != 140 || settings.DangerAt(9) != 160)
                throw new Exception("Danger per round did not grow up to the vanilla cap.");
            settings.UnlockDangerCap = true;
            settings.DangerPerRound = int.MaxValue;
            if (settings.DangerAt(1000) != int.MaxValue)
                throw new Exception("Unlocked danger per round was capped too early.");
            settings.UnlockDangerCap = false;
            if (settings.DangerPerRound != 160)
                throw new Exception("Restoring the vanilla cap left the danger per round above it.");
            return "starting, per-round and post-battle danger follow the room cap";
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
            settings.BossRounds = false;
            void Compare(RoomMatchSettings copy, string via)
            {
                if (copy.BossRounds != settings.BossRounds) throw new Exception($"Boss toggle changed through {via}");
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
            foreach (var name in new[] { "disabledPlugins", "disabledSkills", "disabledMagic", "startHp", "startMp", "startCrack", "bossRounds" }) old.Remove(name);
            var legacy = new RoomMatchSettings();
            Network.MatchConfiguration.Decode(System.Text.Encoding.UTF8.GetBytes(old.ToString())).Apply(legacy, catalog);
            if (legacy.DisabledPlugins.Count + legacy.DisabledSkills.Count + legacy.DisabledMagic.Count != 0)
                throw new Exception("An old preset did not decode as nothing disabled");
            if (legacy.StartHp != 100 || legacy.StartMp != 100 || legacy.StartCrack != 0)
                throw new Exception("An old preset did not decode as the default starting state");
            if (!legacy.BossRounds) throw new Exception("An old preset did not enable Boss rounds by default");

            var writer = new LiteNetLib.Utils.NetDataWriter();
            Network.RoomWire.WriteSettings(writer, settings);
            var reader = new LiteNetLib.Utils.NetDataReader(writer.CopyData());
            reader.GetByte();
            var received = new RoomMatchSettings();
            Network.RoomWire.ReadSettings(reader, received, catalog);
            Compare(received, "the network");

            // The starting state survives the preset and the network, and is clamped to its range.
            settings.StartHp = 37;
            settings.StartMp = 0;
            settings.StartCrack = 21;
            var startPreset = new RoomMatchSettings();
            Network.MatchConfiguration.Decode(Network.MatchConfiguration.Encode(settings)).Apply(startPreset, catalog);
            var startWriter = new LiteNetLib.Utils.NetDataWriter();
            Network.RoomWire.WriteSettings(startWriter, settings);
            var startReader = new LiteNetLib.Utils.NetDataReader(startWriter.CopyData());
            startReader.GetByte();
            var startReceived = new RoomMatchSettings();
            Network.RoomWire.ReadSettings(startReader, startReceived, catalog);
            foreach (var copy in new[] { startPreset, startReceived })
                if (copy.StartHp != 37 || copy.StartMp != 0 || copy.StartCrack != 21)
                    throw new Exception("The starting state changed in transit");
            settings.StartHp = 0;
            settings.StartMp = 150;
            settings.StartCrack = -3;
            if (settings.StartHp != 1 || settings.StartMp != 100 || settings.StartCrack != 0)
                throw new Exception("The starting state was not clamped");
            return string.Join(", ", notes);
        }

        /// <summary>The delta stream: round trip within the quantization, nothing sent when nothing changed, small deltas, keyframe repair after loss.</summary>
        private static string CheckSnapshotStream()
        {
            var sent = new NoelSnapshot
            {
                MapKey = "forest_01", X = 20.53f, Y = 14.25f, Pose = "walk", Aim = 2, Hp = 120, Mp = 80, MaxHp = 200, MaxMp = 100,
                State = 3, CaneKey = "cane_wood", CaneGrade = 2, ChantMagic = true, ChantCompleted = true, MagicAgR = -1.234f, MagicT = 17.5f, IsAtkO = true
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
                || got.State != sent.State || got.Aim != sent.Aim || !got.ChantMagic || !got.ChantCompleted || !got.IsAtkO || got.IsCrouch
                || Math.Abs(got.X - sent.X) > 0.02f || Math.Abs(got.Y - sent.Y) > 0.02f || Math.Abs(got.MagicAgR - sent.MagicAgR) > 0.002f
                || Math.Abs(got.MagicT - sent.MagicT) > 0.2f)
                throw new Exception("The keyframe did not round trip");

            now += 0.05;
            if (Send(decoder)) throw new Exception("An unchanged state was sent");
            sent.ChantCompleted = false;
            sent.X += 0.4f;
            now += 0.05;
            if (!Send(decoder)) throw new Exception("A moved player was not sent");
            int deltaBytes = writer.Length;
            if (deltaBytes > 12 || deltaBytes * 4 > keyframeBytes) throw new Exception($"A step costs {deltaBytes} bytes against {keyframeBytes} for a keyframe");
            if (Math.Abs(decoder.Current.X - sent.X) > 0.02f || decoder.Current.Pose != "walk" || decoder.Current.ChantCompleted) throw new Exception("A delta did not apply");

            // Check the warning threshold, broken recovery, and the negative skill clocks on the wire.
            sent.Statuses = new[] { new NoelStatus((byte)m2d.SER.FROZEN, 2, 4, 100.5f, 540) };
            sent.AnimationFrame = 4; sent.StateTime = 19.5f; sent.Decline = 0x80000000; sent.Outfit = 3;
            sent.ShieldLimit = 300f;
            sent.ShieldPow = sent.ShieldLimit * 0.95f;
            sent.ShieldAlpha = 2f;
            sent.ShieldState = (int)M2Shield.STATE.SHOWING;
            sent.ShieldTilt = 0.125f;
            sent.ShieldCenterX = -2.5f;
            sent.ShieldCenterY = 1.25f;
            sent.ShieldHitTime = 53f;
            sent.ShieldHitAngle = -0.25f;
            sent.ShieldDrawBehind = true;
            sent.IsCrouch = true;
            sent.State = (int)PR.STATE.BENCH_SITDOWN_WAIT;
            sent.MagicT = -15f;
            sent.EvadeT = -6f;
            sent.HoldT = -90f;
            now += 0.05;
            if (!Send(decoder) || got.ShieldPow != sent.ShieldPow || got.ShieldLimit != sent.ShieldLimit || got.ShieldAlpha != sent.ShieldAlpha
                || got.ShieldTilt != sent.ShieldTilt || got.ShieldCenterX != sent.ShieldCenterX || got.ShieldCenterY != sent.ShieldCenterY
                || got.ShieldHitTime != sent.ShieldHitTime || got.ShieldHitAngle != sent.ShieldHitAngle || !got.ShieldDrawBehind
                || got.State != sent.State || !got.IsCrouch || got.MagicT != sent.MagicT || got.EvadeT != sent.EvadeT || got.HoldT != sent.HoldT)
                throw new Exception("Shield warning or player state did not round trip");
            if (got.Statuses.Length != 1 || !got.Statuses[0].Equals(sent.Statuses[0]) || got.StateTime != 19.5f || got.AnimationFrame != 4 || got.Outfit != 3 || got.Decline != sent.Decline)
                throw new Exception("Animation or timed status did not round trip");
            sent.Statuses = Array.Empty<NoelStatus>();
            sent.ShieldState = (int)M2Shield.STATE.BROKEN;
            sent.ShieldPow = -150f;
            sent.ShieldAlpha = -0.5f;
            now += 0.05;
            if (!Send(decoder) || got.ShieldState != sent.ShieldState || got.ShieldPow != sent.ShieldPow || got.ShieldAlpha != sent.ShieldAlpha)
                throw new Exception("Broken shield recovery did not round trip");
            if (got.Statuses.Length != 0) throw new Exception("Expired status survived a delta");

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

        private static string CheckWeather()
        {
            RoomBattlefield Map(string id) => new RoomBattlefield(System.Xml.Linq.XElement.Parse(
                $"<area map='{id}' image='{id}' x='0' y='0' w='5' h='5'/>"), null);
            var maps = new[] { Map("forest_a"), Map("forest_b") };
            var catalog = new RoomWireCatalog(() => maps, _ => Array.Empty<RoomCatalogEntry>());
            var rules = new RoomMatchSettings { Mode = RotationMode.Custom };
            var a = new RoomRoundSlot(maps[0]);
            var b = new RoomRoundSlot(maps[1]);
            rules.Sequence.Add(a); rules.Sequence.Add(b);
            MapWeather.RestoreList(6, a.Encounter, catalog);
            a.SelectMap(maps[1]);
            if (MapWeather.Mask(a.Encounter.Weather) != 0) throw new Exception("Weather leaked into another map");
            a.SelectMap(maps[0]);
            var w = new LiteNetLib.Utils.NetDataWriter();
            RoomWire.WriteSettings(w, rules);
            var r = new LiteNetLib.Utils.NetDataReader(w.CopyData()); r.GetByte();
            var copy = new RoomMatchSettings();
            RoomWire.ReadSettings(r, copy, catalog);
            var rotation = copy.PreviewRotation(maps);
            if (rotation.RoundAt(0).Weather != 6 || rotation.RoundAt(1).Weather != 0) throw new Exception("Weather snapshot lost a map or a flag");
            var saved = MatchConfiguration.Decode(MatchConfiguration.Encode(copy));
            saved.Apply(copy, catalog);
            if (MapWeather.Mask(copy.Sequence[0].Encounter.Weather) != 6) throw new Exception("Weather did not survive start/preset serialization");
            saved.Sequence[0].Weather = 0;
            saved.Apply(copy, catalog);
            if (copy.Sequence[0].Encounter.Weather.Count != 0) throw new Exception("Clear weather retained a previous effect");
            return "per-map selection, two effects, clear weather, lobby wire and persisted start settings";
        }

        private static string CheckClock()
        {
            long hz = System.Diagnostics.Stopwatch.Frequency;
            foreach (int fps in new[] { 20, 30, 60, 144 })
            {
                int host = 0, client = 0, grant = 0;
                for (int render = 1; render <= fps; render++)
                {
                    long time = hz * render / fps;
                    host += MatchClock.DueSteps(host, int.MaxValue, time);
                    if (render % 4 == 0 || render == fps) grant = host;
                    client += MatchClock.DueSteps(client, grant, time);
                    if (client > grant) throw new Exception("Client exceeded the host frame");
                }
                while (client < grant) client += MatchClock.DueSteps(client, grant, hz);
                if (host != 60 || client != host) throw new Exception("Different world progress at " + fps + " fps");
            }
            if (MatchClock.DueSteps(24, 20, hz) != 0 || MatchClock.DueSteps(0, 60, hz) != 6) throw new Exception("Invalid catch-up budget");
            return "60 world steps at 20/30/60/144 render fps, delayed grants and capped catch-up";
        }

        private static string CheckBottomSpikes()
        {
            var area = Rect.MinMaxRect(2.25f, 3f, 7.75f, 10f);
            if (BattleArena.BottomSpike(area, 3, 9.99f, false) != null ||
                BattleArena.BottomSpike(area, 3, 10.02f, true) != null)
                throw new Exception("Hit a player above the edge or standing on a floor");
            for (int i = 0; i <= 22; i++)
            {
                float x = area.xMin + i * .25f;
                var tile = BattleArena.BottomSpike(area, x, 17, false);
                if (!tile.HasValue || tile.Value.width <= 0 || tile.Value.width > 1 || tile.Value.y != area.yMax ||
                    tile.Value.xMin < area.xMin || tile.Value.xMax > area.xMax || x < tile.Value.xMin || x > tile.Value.xMax)
                    throw new Exception("Gap in bottom spikes or missed fast fall");
            }
            var floors = new[] { new Vector2(4.5f, 11 - SpawnPlan.StandingOffset), new Vector2(3.5f, 9 - SpawnPlan.StandingOffset),
                new Vector2(6.5f, 8 - SpawnPlan.StandingOffset) };
            var landing = BattleArena.NearestLanding(area, floors, 4.2f, .75f);
            if (!landing.HasValue || landing.Value.x != 3.5f || landing.Value.y + .75f >= 9 ||
                BattleArena.NearestLanding(area, floors.Take(1).ToArray(), 4.2f, .75f).HasValue)
                throw new Exception("Recovery chose an unreachable floor");
            var gate = new Rect(7.75f, 6, 1, 3);
            if (!Patches.Patch_ArenaVictoryGate.Opens(area, "battle", gate, "battle") ||
                !Patches.Patch_ArenaVictoryGate.Opens(area, "battle", gate, "other") ||
                Patches.Patch_ArenaVictoryGate.Opens(area, "battle", gate, "") ||
                Patches.Patch_ArenaVictoryGate.Opens(area, "battle", new Rect(10, 20, 1, 2), "other"))
                throw new Exception("Victory gate scope");
            return "continuous spikes, fast fall, recovery ledge and victory gate scope";
        }

        private static string CheckSpawns()
        {
            // A sloped approach, a lower landing on the bottom boundary, and a hazardous ledge above it.
            var bounds = new Rect(20, 10, 14, 17);
            int Terrain(int x, int y) => y == 27 || (x <= 24 && y == 19 + x - 20) ? 128 : y == 14 ? 201 : 4;
            var floors = SpawnPlan.Floors(bounds, 50, 35, Terrain);
            var players = Enumerable.Range(0, 4).Select(i => new RoomPlayer(i, i == 0, i == 0, false) { Faction = i / 2 + 1 }).ToArray();
            var settings = new RoomMatchSettings();
            // The rightmost tile used to win the distance search even with a worm wall just below its surface.
            var walls = new[] { new Rect(32, 27, 2, 2), new Rect(20, 16, 1, 2) };
            if (!SpawnPlan.NearWorm(new Vector2(33.5f, 27 - SpawnPlan.StandingOffset), walls) ||
                !SpawnPlan.NearWorm(new Vector2(31.5f, 27 - SpawnPlan.StandingOffset), walls) ||
                !SpawnPlan.NearWorm(new Vector2(20.5f, 19 - SpawnPlan.StandingOffset), walls) ||
                SpawnPlan.NearWorm(new Vector2(33.5f, 22 - SpawnPlan.StandingOffset), walls))
                throw new Exception("Worm wall head, side, settling or separate platform clearance failed");
            var safe = floors.Where(p => !SpawnPlan.NearWorm(p, walls)).ToArray();
            var wormTeam = SpawnPlan.Layout(bounds, safe, players, settings);
            if (wormTeam.Count != players.Length || wormTeam.Any(p => SpawnPlan.NearWorm(p.Value.Position, walls)) ||
                wormTeam[0].Area != wormTeam[1].Area || wormTeam[2].Area != wormTeam[3].Area)
                throw new Exception("Team spawned in a worm wall");
            var team = SpawnPlan.Layout(bounds, floors, players, settings);
            if (floors.Any(p => p.y < 17) || team[0].Area != team[1].Area || team[2].Area != team[3].Area ||
                team[0].Area.Overlaps(team[2].Area) || (team[0].Position - team[2].Position).sqrMagnitude < 13 * 13 ||
                team.Any(p => !p.Value.Area.Contains(p.Value.Position))) throw new Exception("Unsafe floor or incorrect team enclosure");
            settings.Assignment = FactionAssignment.FreeForAll;
            foreach (var p in players) p.Faction = p.Id + 1;
            var solo = SpawnPlan.Layout(bounds, floors, players, settings);
            var reversed = SpawnPlan.Layout(bounds, floors, Enumerable.Reverse(players).ToArray(), settings);
            if (solo.Values.Select(p => p.Position).Distinct().Count() != players.Length ||
                solo.Any(p => reversed[p.Key].Position != p.Value.Position || reversed[p.Key].Area != p.Value.Area))
                throw new Exception("Individual spawns depend on roster order or coincide");
            settings.MainMode = GameMode.PvE;
            if (SpawnPlan.Layout(bounds, floors, players, settings).Values.Select(p => p.Area).Distinct().Count() != 1 ||
                SpawnPlan.Layout(bounds, Array.Empty<Vector2>(), players, settings).Count != 0 ||
                SpawnPlan.Layout(bounds, floors.Take(1).ToArray(), players, settings).Count != players.Length)
                throw new Exception("Cooperative or limited-floor spawn failed");
            return "safe boundary floors, distant opponents, shared team area, deterministic individual spawns";
        }

        private static string CheckReferee()
        {
            var changes = new List<(int id, LifeState state)>();
            int winner = -1, finishes = 0;
            bool nearby = false;
            var referee = new MatchReferee { Nearby = (a, b) => nearby };
            referee.Changed = f => changes.Add((f.Id, f.State));
            referee.Finished = f => { winner = f; finishes++; };
            for (int i = 1; i <= 3; i++)
                referee.Fighters[i] = new MatchReferee.Fighter { Id = i, Faction = i < 3 ? 1 : 2 };
            var casualty = referee.Fighters[1];
            referee.Down(1, 100); referee.Step(101);
            if (casualty.Deadline != 700 || casualty.Helper >= 0 || winner >= 0) throw new Exception("Invalid rescue window");
            nearby = true; referee.Step(110);
            if (casualty.Helper != 2) throw new Exception("Wrong rescuer");
            int old = casualty.Ticket;
            nearby = false; referee.Step(111);
            nearby = true; referee.Step(112);
            referee.Complete(2, 1, old, 113);
            referee.Complete(3, 1, casualty.Ticket, 114);
            if (casualty.State != LifeState.Down) throw new Exception("A stale or hostile rescue succeeded");
            referee.Complete(2, 1, casualty.Ticket, 699);
            if (casualty.State != LifeState.Alive) throw new Exception("Rescue failed before expiry");
            referee.Down(1, 800); referee.Step(801);
            referee.Complete(2, 1, casualty.Ticket, 1400); referee.Step(1400);
            if (casualty.State != LifeState.Out || winner >= 0) throw new Exception("Elimination must allow teammates to continue");
            referee.Down(2, 1401); referee.Step(1401); referee.Step(1402);
            if (winner != 2 || finishes != 1) throw new Exception("Eliminated faction or repeated result");
            return "10s deadline, proximity, ticket, revive, spectator and team victory";
        }

        private static string CheckMagicVisuals()
        {
            var w = new LiteNetLib.Utils.NetDataWriter();
            int count = 0;
            foreach (MGKIND kind in Enum.GetValues(typeof(MGKIND)))
            {
                if (!MagicEvent.Supported(kind)) continue;
                foreach (MagicAction action in Enum.GetValues(typeof(MagicAction)))
                {
                    if (action >= MagicAction.ActorParticle && kind != MGKIND.BASIC_SHOT) continue;
                    var sent = new MagicEvent
                    {
                        Action = action, Kind = kind, Serial = 35, Tick = 800, Phase = -1, CircleVisible = true, T = 1.5f, X = -3f,
                        Angle = 2f, TargetX = 7f, Effect = action >= MagicAction.ActorParticle ? "shield_break" : "magic_killed", ShardSeed = 91,
                        Trail = new[] { new UnityEngine.Vector4(1f, 2f, 3f, 4f) },
                        Variables = new[] { new KeyValuePair<string, float>("radius", 15f) }
                    };
                    w.Reset(); sent.Write(w);
                    var r = new LiteNetLib.Utils.NetDataReader(w.CopyData());
                    var got = MagicEvent.Read(r);
                    RoomWire.CheckEnd(r);
                    if (got.Serial != 35 || got.Action != action || got.Tick != 800 || got.Kind != kind ||
                        (action != MagicAction.End && (!got.CircleVisible || got.Phase != -1 || got.TargetX != 7f || got.Angle != 2f)) ||
                        (action == MagicAction.Particle && (got.Effect != "magic_killed" || got.Variables[0].Value != 15f)))
                        throw new Exception("Lost caster visual state: " + kind + " " + action);
                    if (kind == MGKIND.WATERSHARD && action != MagicAction.End && (got.ShardSeed != 91 || got.Trail.Length != 1 || got.Trail[0].w != 4f))
                        throw new Exception("Lost water shard trail or seed");
                    count++;
                }
            }
            return count + " visual messages";
        }

        /// <summary>A host and two clients in this process, over the loopback: what one player does reaches the others.</summary>
        private static string CheckSimulationMessages()
        {
            string preset = Path.Combine(Path.GetTempPath(), "cradlenoels-selftest-sim.json");
            File.Delete(preset); // A configuration left by an earlier run would change this check.
            using var host = RoomSession.OpenHost(new HostRoomSettings(0, "", 750), null, preset);
            using var first = RoomSession.Join("127.0.0.1", host.Port, "");
            using var second = RoomSession.Join("127.0.0.1", host.Port, "");

            void Pump(Func<bool> done, string step)
            {
                for (int i = 0; i < 300; i++)
                {
                    host.Poll();
                    first.Poll();
                    second.Poll();
                    if (done()) return;
                    System.Threading.Thread.Sleep(10);
                }
                throw new Exception("timed out: " + step);
            }

            Pump(() => first.InRoom && second.InRoom && host.Room.Players.Count == 3, "joining");
            host.Room.Settings.Mode = RotationMode.Simulation;
            first.Room.ActionCommand.Execute(null);
            second.Room.ActionCommand.Execute(null);
            Pump(() => host.Room.AllReady, "getting ready");
            host.Room.ActionCommand.Execute(null);
            Pump(() => first.Room.Started && second.Room.Started, "starting");
            int firstId = first.Room.LocalPlayer.Id, secondId = second.Room.LocalPlayer.Id;

            byte[] map = { 1, 2, 3, 4 };
            host.OpenSim(map);
            Pump(() => host.SimOpen && first.SimOpen && second.SimOpen && first.SimRevision == host.SimRevision, "opening the simulation");
            byte[] got = null;
            int gotRevision = -1;
            first.SimFileReceived += (bytes, revision) => { got = bytes; gotRevision = revision; };
            first.RequestSimFile();
            Pump(() => got != null, "simulation file");
            if (!got.SequenceEqual(map) || gotRevision != host.SimRevision) throw new Exception("Simulation file differs");

            first.SetSimReady(true);
            second.SetSimReady(true);
            Pump(() => host.AllSimReady, "everyone ready");

            // Simulation lobby: the host may still change rules; guests see them and lose their ready mark.
            if (!host.SimLobby || !first.SimLobby || !second.SimLobby || !host.Room.CanManage || !first.Room.SimLobby)
                throw new Exception("The simulation lobby is not open for editing");
            host.Room.Settings.SimUnlimitedTime = true;
            Pump(() => first.Room.Settings.SimUnlimitedTime && second.Room.Settings.SimUnlimitedTime
                && !host.AllSimReady && first.SimReady.Count == 0 && second.SimReady.Count == 0, "rules change clears ready");
            first.SetSimReady(true);
            second.SetSimReady(true);
            Pump(() => host.AllSimReady, "ready after the rules change");

            var spawns = new Dictionary<int, SimPoint>
            {
                [firstId] = new SimPoint { X = 3, Y = 4 },
                [secondId] = new SimPoint { X = 5, Y = 6 }
            };
            var fallback = new SimPoint { X = 1, Y = 1 };
            var seen = new Dictionary<string, SimStartInfo>();
            host.SimStarted += info => seen["host"] = info;
            first.SimStarted += info => seen["first"] = info;
            second.SimStarted += info => seen["second"] = info;
            host.StartSim(7, 2u, 99u, fallback, spawns);
            Pump(() => seen.Count == 3, "simulation start");
            if (host.SimLobby || first.SimLobby || second.SimLobby) throw new Exception("The battle still counts as the simulation lobby");

            var expected = new Dictionary<string, SimPoint>
            {
                ["host"] = fallback,
                ["first"] = spawns[firstId],
                ["second"] = spawns[secondId]
            };
            foreach (var pair in expected)
            {
                var info = seen[pair.Key];
                if (info.Spawn.X != pair.Value.X || info.Spawn.Y != pair.Value.Y || info.Danger != 7 || info.Weather != 2u
                    || info.Seed != 99u || !info.File.SequenceEqual(map))
                    throw new Exception("Simulation start differs for " + pair.Key);
            }
            host.PublishResult(1);
            Pump(() => host.ResultDelivered && first.Sealed && second.Sealed, "simulation result");
            Pump(() => host.History.Count == 1 && first.History.Count == 1 && second.History.Count == 1, "simulation scorecard");
            host.ConfirmResult(); first.ConfirmResult(); second.ConfirmResult();
            Pump(() => host.History.Count == 0 && first.History.Count == 0 && second.History.Count == 0
                && host.Room.Started && first.Room.Started && second.Room.Started && host.SimLobby && first.SimLobby && second.SimLobby, "back to the simulation lobby");
            if (host.RoundIndex != 0 || first.RoundIndex != 0 || second.RoundIndex != 0) throw new Exception("Simulation kept a round index");
            host.EndSimulation();
            Pump(() => !host.Room.Started && !first.Room.Started && !second.Room.Started, "leaving the simulation");
            if (host.Room.Settings.IsSimulation || first.Room.Settings.IsSimulation) throw new Exception("The route order did not come back");
            return "open, file request, ready, start with spawns, result, back to the lobby, end";
        }

        private static string CheckMatchMessages()
        {
            string preset = Path.Combine(Path.GetTempPath(), "cradlenoels-selftest-room.json");
            File.Delete(preset); // A configuration left by an earlier run would change this check.
            using var host = RoomSession.OpenHost(new HostRoomSettings(0, "", 750), null, preset);
            using var first = RoomSession.Join("127.0.0.1", host.Port, "");
            using var second = RoomSession.Join("127.0.0.1", host.Port, "");

            void Pump(Func<bool> done, string step)
            {
                for (int i = 0; i < 300; i++)
                {
                    host.Poll();
                    first.Poll();
                    second.Poll();
                    if (done()) return;
                    System.Threading.Thread.Sleep(10);
                }
                throw new Exception("timed out: " + step);
            }

            Pump(() => first.InRoom && second.InRoom && host.Room.Players.Count == 3, "joining");
            if (!Guid.TryParseExact(host.RoomId, "N", out _) || host.RoomId != first.RoomId || host.RoomId != second.RoomId)
                throw new Exception("Peers do not share the room log identifier");
            host.Room.Settings.Mode = RotationMode.Default;
            host.Room.Settings.Rounds = 2;
            host.Room.Settings.MainMode = GameMode.PvPvE;
            host.Room.Settings.OnlyLocalEnemyTargets = false;
            first.SendChat("  大厅消息  ");
            Pump(() => second.Chat.Any(m => m.Text == "大厅消息"), "lobby chat");
            if (host.Chat.Count(m => m.Text == "大厅消息") != 1 || first.Chat.Count(m => m.Text == "大厅消息") != 1)
                throw new Exception("Lobby chat was missing or echoed twice");
            first.Room.ActionCommand.Execute(null);
            second.Room.ActionCommand.Execute(null);
            Pump(() => host.Room.AllReady, "getting ready");
            host.Room.ActionCommand.Execute(null);
            Pump(() => first.Room.Started && second.Room.Started, "starting");
            int hostId = host.Room.LocalPlayer.Id, firstId = first.Room.LocalPlayer.Id;
            second.SendChat("对局消息");
            Pump(() => first.Chat.Any(m => m.Text == "对局消息"), "match chat");
            if (!first.Chat.Any(m => m.Text == "大厅消息") || !first.Chat.Any(m => m.Kind == ChatKind.Started))
                throw new Exception("The chat history did not survive match start");

            var got = new List<string>();
            host.DamageReceived += (id, hp, mp, style) => got.Add($"host damage {id} {hp} {mp} {style}");
            second.DamageReceived += (id, hp, mp, style) => got.Add($"second damage {id} {hp} {mp} {style}");
            first.DamageReceived += (id, hp, mp, style) => got.Add("first heard itself");
            first.MagicReceived += (id, e) => got.Add($"first magic {id} {e.Action} {e.Kind} {e.Serial}");
            host.MagicReceived += (id, e) => got.Add($"host magic {id} {e.Action} {e.Kind} {e.Serial}");
            host.HitReceived += (id, hit) => got.Add($"host hit {id} {hit.Hp}");
            second.HitReceived += (id, hit) => got.Add("second got a hit meant for the host");

            first.SendDamage(-12, -3, 0);
            Pump(() => got.Count >= 2, "a damage number");
            host.SendMagic(new MagicEvent { Action = MagicAction.Frame, Kind = MGKIND.WHITEARROW, Serial = 31, Aim = 1.5f });
            host.SendMagic(new MagicEvent { Action = MagicAction.End, Kind = MGKIND.WHITEARROW, Serial = 31 });
            second.SendMagic(new MagicEvent { Action = MagicAction.Frame, Kind = MGKIND.ITEMBOMB_NORMAL, Serial = 8 });
            first.SendHit(hostId, new HitInfo { Hp = 7 });
            string[] want =
            {
                $"host damage {firstId} -12 -3 0", $"second damage {firstId} -12 -3 0",
                $"first magic {hostId} Frame WHITEARROW 31", $"first magic {hostId} End WHITEARROW 31",
                $"first magic {second.Room.LocalPlayer.Id} Frame ITEMBOMB_NORMAL 8",
                $"host magic {second.Room.LocalPlayer.Id} Frame ITEMBOMB_NORMAL 8", $"host hit {firstId} 7"
            };
            try { Pump(() => want.All(got.Contains), "magic and a hit"); }
            catch (Exception e) { throw new Exception(e.Message + "; got " + string.Join(" / ", got)); }
            if (got.Any(g => !want.Contains(g))) throw new Exception("unexpected: " + string.Join(" / ", got.Where(g => !want.Contains(g))));
            int down = -1, rescuer = -1, target = -1, authority = -1, result = -1, clock = -1;
            host.KnockoutReceived += id => down = id;
            host.RescueCompleted += (id, other, ticket) => { if (ticket == 9) { rescuer = id; target = other; } };
            second.LifeReceived += (id, state, helper, until, ticket) =>
            {
                if (state == LifeState.Down && until == 700 && ticket == 9 && helper == second.Room.LocalPlayer.Id) authority = id;
            };
            first.ClockReceived += value => clock = value;
            first.ResultReceived += faction => result = faction;
            first.ReportKnockout();
            Pump(() => down == firstId, "knockout");
            host.PublishLife(firstId, LifeState.Down, second.Room.LocalPlayer.Id, 700, 9);
            Pump(() => authority == firstId, "rescue assignment");
            second.FinishRescue(firstId, 9);
            Pump(() => rescuer == second.Room.LocalPlayer.Id && target == firstId, "rescue completion");
            host.PublishClock(150);
            Pump(() => clock == 150, "host clock");
            int begin = -1;
            first.BeginReceived += (countdown, seconds) => { if (countdown == 5) begin = seconds; };
            host.SendBegin(5, MatchFlow.RoundDuration(boss: true));
            Pump(() => begin == 0, "Boss round without a time limit on guest");
            EnemyFrame delivered = null;
            second.EnemyReceived += (source, frame) => { if (source == firstId) delivered = frame; };
            first.SendEnemy(new EnemyFrame { Id = 12, Key = "SLIME_0", Hp = 31, X = 3f, Pose = "attack", Frame = 4, Alpha = 1f });
            Pump(() => delivered?.Frame == 4 && delivered.Hp == 31, "enemy owner, pose, animation frame and HP");
            if (first.Room.Settings.OnlyLocalEnemyTargets) throw new Exception("Enemy targeting not copied");
            EnemyShot seenShot = null;
            second.ShotReceived += (id, s) => { if (id == firstId) seenShot = s; };
            first.SendShot(new EnemyShot { Caster = 12, DrawMethod = "draw", Magic = new MagicEvent { Serial = 9, Kind = MGKIND.ICE_SHOT, X = 9.5f, Phase = 2 } });
            Pump(() => seenShot?.Magic.X == 9.5f && seenShot.Magic.Phase == 2, "enemy projectile replay");
            int confirmedDamage = 0;
            host.ContactReceived += (id, kind, serial, tick, hit, _) =>
            {
                if (id == firstId && kind == EnemyContact.HurtPlayer && serial == 12 && hit.Attribute == XX.MGATTR.ICE &&
                    hit.StatusDamage?.Length == 1 && hit.StatusDamage[0].Key == m2d.SER.FROZEN) confirmedDamage = hit.Hp;
            };
            first.SendContact(EnemyContact.HurtPlayer, hostId, 12, new HitInfo { Hp = 17, Attribute = XX.MGATTR.ICE,
                StatusDamage = new[] { new KeyValuePair<m2d.SER, float>(m2d.SER.FROZEN, 30f) } });
            Pump(() => confirmedDamage == 17, "elemental enemy impact and status delivery");
            string effect = null;
            second.EnemyEffectReceived += (id, projectile, fx) => { if (id == firstId && projectile == 9 && fx.Serial == 12) effect = fx.Effect; };
            first.SendEnemyEffect(9, new MagicEvent { Kind = MGKIND.BASIC_SHOT, Action = MagicAction.ActorParticle, Serial = 12, Effect = "golem_shot_broken" });
            Pump(() => effect == "golem_shot_broken", "enemy impact effect");
            first.SendEnemy(new EnemyFrame { Id = 12, Gone = true });
            Pump(() => delivered.Gone, "enemy despawn");
            var score = new RoundScore();
            int secondId = second.Room.LocalPlayer.Id;
            score.Players[hostId] = new PlayerScore { Id = hostId, Side = 1 };
            score.Players[firstId] = new PlayerScore { Id = firstId, Side = 2 };
            score.Players[secondId] = new PlayerScore { Id = secondId, Side = 1 };
            score.Hit(firstId, secondId, 9, false); score.Hit(firstId, hostId, 10, true);
            score.Down(firstId, 10); score.Revive(firstId);
            score.Hit(firstId, hostId, 90, false); score.Hit(firstId, secondId, 100, true);
            score.Down(firstId, 100);
            if (!score.Eliminate(firstId, out int credited) || credited != secondId || score.Eliminate(firstId, out _))
                throw new Exception("Duplicate elimination or incorrect killer");
            if (score.Players[hostId].Assists != 1 || score.Players[secondId].Kills != 1 || score.Players[firstId].Deaths != 1)
                throw new Exception("K/D/A miscounted after rescue or duplicate elimination");
            first.MonsterDefeated(hostId);
            first.MonsterDefeated(firstId);
            second.MonsterDefeated(firstId);
            host.PublishResult(2);
            if (host.ResultDelivered) throw new Exception("Settlement acknowledged before delivery");
            Pump(() => result == 2 && host.ResultDelivered, "settlement acknowledgement");
            Pump(() => second.History.Count == 1, "all players have the scorecard");
            if (second.History[0].Players[firstId].Monsters != 2 || first.History[0].Players[hostId].Monsters != 1)
                throw new Exception("Mixed owner kill credits were lost");
            if (first.Chat.Count(m => m.Kind == ChatKind.TeamWon && m.Name == "B") != 1)
                throw new Exception("Wrong team victory announcement: " + string.Join(", ", first.Chat.Select(m => m.Kind + " " + m.Name)) +
                    $"; winner {first.History[0].Winner}, free for all {first.Room.Settings.FreeForAll}, mode {first.Room.Settings.MainMode}");
            first.ConfirmResult(); host.ConfirmResult(); first.ConfirmResult();
            Pump(() => second.ReadyCount == 2, "readiness shared with remaining player");
            second.SendChat("结算聊天");
            Pump(() => first.Chat.Any(m => m.Kind == ChatKind.Player && m.Text == "结算聊天"), "settlement chat");
            if (!second.IsResultReady(firstId) || !second.IsResultReady(hostId) || second.IsResultReady(secondId))
                throw new Exception("Wrong ready marks in settlement");
            if (host.RoundIndex != 0 || !host.Sealed || host.LastRound) throw new Exception("Advanced before everyone was ready");
            second.ConfirmResult();
            Pump(() => host.RoundIndex == 1 && first.RoundIndex == 1 && second.RoundIndex == 1, "all players move to next round");
            if (first.IsResultReady(hostId) || first.IsResultReady(firstId) || first.Confirmed || host.ReadyCount != 0 || !first.Room.Started || !first.LastRound) throw new Exception("Next round readiness was not reset");
            host.MonsterDefeated(firstId);
            host.PublishResult(RoundScore.TimedOut);
            Pump(() => second.History.Count == 2 && first.History.Count == 2, "round history");
            if (RoundScore.Totals(first.History).Single(p => p.Id == firstId).Monsters != 3) throw new Exception("Incorrect series total");
            host.ConfirmResult(); first.ConfirmResult(); second.ConfirmResult();
            Pump(() => !host.Room.Started && !first.Room.Started && !second.Room.Started, "return to the same lobby");
            if (!second.InRoom || host.Room.Players.Count != 3) throw new Exception("Lobby roster lost");
            host.Room.Settings.Assignment = FactionAssignment.PlayerChoice;
            host.Room.CycleAssignmentCommand.Execute(null);
            host.Room.CycleAssignmentCommand.Execute(null);
            Pump(() => new[] { host, first, second }.All(peer => peer.Room.Settings.FreeForAll &&
                peer.Room.Players.All(p => p.Faction == p.Id + 1)), "individual sides replicated");
            foreach (var peer in new[] { host, first, second })
            {
                var model = peer.Room;
                if (model.EditFactions || model.ViewFactions || model.Players.Any(p => p.CanChooseFaction || p.ShowFaction) ||
                    model.Players.Any(p => model.Players.Any(other => model.Settings.AreOpponents(p.Faction, other.Faction) != (p.Id != other.Id))))
                    throw new Exception("FFA controls or opponent filtering failed");
            }
            if (!host.Room.CycleAssignmentCommand.CanExecute(null)) throw new Exception("Host is stuck in FFA");
            first.Room.ActionCommand.Execute(null); second.Room.ActionCommand.Execute(null);
            Pump(() => host.Room.AllReady, "ready for a new series");
            host.Room.ActionCommand.Execute(null);
            Pump(() => first.Room.Started && second.Room.Started, "second series");
            if (host.History.Count != 0 || first.History.Count != 0 || second.RoundIndex != 0) throw new Exception("History leaked across series");
            host.CurrentScore.Hit(hostId, secondId, 1, true);
            host.RecordElimination(hostId);
            host.RecordElimination(hostId);
            host.RecordElimination(firstId);
            Pump(() => first.Chat.Any(m => m.Kind == ChatKind.Out), "elimination reports");
            if (first.Chat.Count(m => m.Kind == ChatKind.Defeated && m.Name == host.CurrentScore.PlayerName(secondId)
                && m.Text == host.CurrentScore.PlayerName(hostId)) != 1 || !first.Chat.Any(m => m.Kind == ChatKind.Out && m.Name == host.CurrentScore.PlayerName(firstId)))
                throw new Exception("Incorrect or repeated elimination announcement");
            var referee = new MatchReferee { Changed = _ => { }, Finished = host.PublishResult, Nearby = (_, _) => true };
            foreach (var p in host.Room.Players)
                referee.Fighters[p.Id] = new MatchReferee.Fighter { Id = p.Id, Faction = p.Faction };
            referee.Down(hostId, 1); referee.Step(1);
            if (referee.Fighters[hostId].State != LifeState.Out || host.Sealed) throw new Exception("FFA rescue or premature win");
            referee.Down(firstId, 2); referee.Step(2);
            Pump(() => first.History.Count == 1 && second.History.Count == 1, "disconnect during readiness");
            if (!first.Chat.Any(m => m.Kind == ChatKind.PlayerWon && m.Name == host.CurrentScore.PlayerName(secondId)) ||
                first.History[0].Winner != secondId + 1 || first.History[0].Players[secondId].Side != secondId + 1)
                throw new Exception("FFA settlement did not identify the last survivor");
            first.ConfirmResult(); host.ConfirmResult();
            second.Dispose();
            Pump(() => host.Room.Players.Count == 2 && first.RoundIndex == 1, "departed player releases readiness barrier");
            host.PublishResult(RoundScore.TimedOut);
            Pump(() => host.History.Count == 2, "host settlement before last guest leaves");
            int transitions = 0;
            host.RoundTransition += () => transitions++;
            first.Dispose();
            Pump(() => host.HostLeftAlone, "last guest closes the host room");
            host.ConfirmResult();
            host.Poll();
            if (host.Confirmed || transitions != 0) throw new Exception("Host continued alone");
            return "3 peers, 2 rounds, kill credit, readiness, FFA, remaining pair continues, last guest closes the room";
        }

        private static string CheckModList()
        {
            string preset = Path.Combine(Path.GetTempPath(), "cradlenoels-selftest-room.json");
            File.Delete(preset); // A configuration left by an earlier run would change this check.
            using var host = RoomSession.OpenHost(new HostRoomSettings(0, "", 750), null, preset, "a");
            using var client = RoomSession.Join("127.0.0.1", host.Port, "", null, "b");
            for (int i = 0; i < 300 && client.End == RoomEnd.None; i++)
            {
                host.Poll();
                client.Poll();
                System.Threading.Thread.Sleep(10);
            }
            if (client.End != RoomEnd.ModMismatch) throw new Exception("Client ended with " + client.End + " instead of ModMismatch");
            return "a different mod list is refused";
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
            int ordinary = 0;
            var bossRounds = new List<int>();
            for (int i = 0; i < plan.Count; i++)
            {
                var round = plan.RoundAt(i);
                if (round.IsBoss)
                {
                    bossRounds.Add(i + 1);
                    if (round.Map.Region != (i == 4 ? "forest" : "mount")) throw new Exception("Wrong default Boss");
                    continue;
                }
                if (round.Map.Region != (ordinary % 8 < 4 ? "forest" : "mount") || round.Map.Grade != ordinary % 4 + 1 ||
                    round.Enemies != null || plan.RoundAt(i).Map != round.Map)
                    throw new Exception($"Wrong default encounter at round {i + 1}");
                if (ordinary++ % 8 == 0) firstTier.Add(round.Map.Label);
            }
            if (!bossRounds.SequenceEqual(new[] { 5, 10 }) || ordinary != 96) throw new Exception("Default Boss positions or round count");
            if (firstTier.Count < 2) throw new Exception("Default route never varied its first battlefield");
            settings.BossRounds = false;
            plan = new RoomRotation(settings, areas, 722);
            if (plan.Count != 96 || Enumerable.Range(0, plan.Count).Any(i => plan.RoundAt(i).IsBoss))
                throw new Exception("Default route ignored the Boss toggle");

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
            settings.BossRounds = true;
            plan = new RoomRotation(settings, areas, 25);
            var randomBosses = Enumerable.Range(0, plan.Count).Where(i => plan.RoundAt(i).IsBoss).ToArray();
            if (randomBosses.Length == 0 || randomBosses.All(i => i is 4 or 9) || plan.Count != settings.Rounds)
                throw new Exception("Random Boss route uses fixed slots or excludes Boss maps");
            settings.BossRounds = false;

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
            settings.Sequence.Add(new RoomRoundSlot(areas.First(a => a.IsBoss)));
            plan = settings.CreateRotation(areas);
            if (!plan.RoundAt(2).IsBoss || plan.RoundAt(2).Enemies != null)
                throw new Exception("Custom Boss round requires the automatic Boss toggle");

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

        private static string CheckBossWire()
        {
            var w = new NetDataWriter();
            new EnemyFrame
            {
                Id = 12, Tick = 93, Parent = 2, Part = 4, Key = "BOSS_NUSI_TENTACLE", Pose = "attack", Hp = 123,
                Boss = new BossData
                {
                    TargetX = 12.5f, TargetY = 8f, Guard = 300, Extra = 2, Burst = 1, Cage = 2,
                    Events = new[] { new BossEvent { Kind = BossEventKind.Ticket, Seed = 77u, Ran = 5u, Values = new[] { 1f, 3f, 129f, -1f, 10f, 9f } } }
                }
            }.Write(w);
            var frame = EnemyFrame.Read(new NetDataReader(w));
            var order = frame.Boss.Events.Single();
            if (frame.Tick != 93 || frame.Hp != 123 || frame.Parent != 2 || frame.Part != 4)
                throw new Exception("Boss part or host tick was lost");
            if (frame.Boss.TargetX != 12.5f || frame.Boss.Guard != 300 || frame.Boss.Extra != 2 || frame.Boss.Burst != 1 || frame.Boss.Cage != 2 || order.Kind != BossEventKind.Ticket ||
                order.Seed != 77u || order.Ran != 5u || order.Values.Length != 6 || order.Values[2] != 129f || order.Values[4] != 10f)
                throw new Exception("Boss decision, target or seed was lost");
            if (RoomRotation.EncounterScale(EnemySpawnMode.StarterOnly, 4) != 1f ||
                RoomRotation.EncounterScale(EnemySpawnMode.SmartAverage, 4) != 1.75f ||
                RoomRotation.EncounterScale(EnemySpawnMode.Independent, 4) != 4f)
                throw new Exception("Boss HP / spawn scaling");
            if (MatchFlow.RoundDuration(boss: true) != 0 || MatchFlow.RoundDuration(boss: false) != 180)
                throw new Exception("Boss round duration");

            w.Reset();
            var hazard = new BossShotRay
            {
                Origin = new Vector2(22f, 10f), Delta = new Vector2(0.125f, 0f), Radius = 0.6f,
                Power = 200, Minimum = 50, Targets = m2d.HITTYPE.PR, Weaken = m2d.HITTYPE.BREAK
            };
            new EnemyShot
            {
                Caster = 2, Magic = new MagicEvent { Serial = 19, Tick = 93, Kind = MGKIND.BASIC_SHOT, Phase = 20 },
                ClashRays = new[] { (0, hazard), (29, hazard) }
            }.Write(w);
            var shot = EnemyShot.Read(new NetDataReader(w));
            var clash = shot.ClashRays[1];
            var strike = new BossShotRay { Power = -50, Registered = true, Weaken = m2d.HITTYPE.REFLECTED };
            if (shot.Magic.Phase != 20 || clash.slot != 29 || clash.ray.Origin != hazard.Origin ||
                clash.ray.Radius != hazard.Radius || !clash.ray.CanClash(strike))
                throw new Exception("Boss hazard cast geometry, bullet id or minimum clash power was lost");
            strike.Power = -49;
            if (clash.ray.CanClash(strike)) throw new Exception("Weak attack clashed with a Boss hazard");
            return "host tick, part binding, decisions, scaling, hazard collision and round duration";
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
