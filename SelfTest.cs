using CradleLoader;
using CradleLoader.DevConsole;
using CradleNoels.DataStruct;
using HarmonyLib;
using LiteNetLib;
using ProtoBuf;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using XX;

namespace CradleNoels
{
    /// <summary>
    /// Self test for automated runs (CradleAgent): <c>aaaa.cradlenoels.selftest</c> at the title screen,
    /// <c>aaaa.cradlenoels.selftest true</c> in the game world, which also checks the Noel variants loaded on entering the game.
    /// Returns "PASS ..." or throws "FAIL: ..." listing every failed check.
    /// </summary>
    internal static class SelfTest
    {
        private static readonly string[] LocalizationFolders = ["_", "en", "ko-kr", "th", "zh-cn", "zh-tc"];

        [CLCommand("aaaa.cradlenoels.selftest", Description = "CradleNoels self test; pass true in the game world to also check the Noel variants.")]
        private static string Run(bool inGame = false)
        {
            var fails = new List<string>();
            var notes = new List<string>();
            Check(fails, notes, "patches", CheckPatches);
            Check(fails, notes, "menus", CheckMenus);
            Check(fails, notes, "resources", CheckResources);
            Check(fails, notes, "localization", CheckLocalization);
            Check(fails, notes, "protobuf", CheckProtobuf);
            Check(fails, notes, "network", CheckLoopback);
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
            if (Plugin.MultiplayerCategory < 0)
            {
                throw new Exception("game menu category not registered");
            }
            // CradleLoader has no public query for title buttons; read its key list (test only).
            FieldInfo keysField = CLAPI.MainMenu.GetType().GetField("buttonKeys", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new Exception("cannot read CradleLoader's title button list");
            var keys = (IEnumerable<string>)keysField.GetValue(CLAPI.MainMenu);
            if (!keys.Contains("&&btn_multiplayer"))
            {
                throw new Exception("title button &&btn_multiplayer not registered");
            }
            return $"title button, category {Plugin.MultiplayerCategory}";
        }

        private static string CheckResources()
        {
            string res = Plugin.PluginInstance.Package.ResDirectory;
            string copy = DB.Game_streaming_asset;
            var missing = new List<string>();
            var pxls = MTRExtension.Anoel_inverse_pxls.SelectMany(a => a)
                .Concat(Enum.GetValues(typeof(ColorNoelColor)).Cast<ColorNoelColor>().SelectMany(c => MTRExtension.GetColorNoelPxlsFull(c).SelectMany(a => a)))
                .ToList();
            foreach (string name in pxls)
            {
                foreach (string file in new[] { $"{name}.pxls.dat", $"{name}.pxls.bytes.texture_0.dat" })
                {
                    if (!File.Exists(Path.Combine(res, "pxls", file))) missing.Add("Res/pxls/" + file);
                    if (!File.Exists(Path.Combine(copy, "pxls", file))) missing.Add("StreamingAssets/CradleNoels/pxls/" + file);
                }
            }
            int pics = Directory.GetFiles(Path.Combine(res, "pics"), "*.dat").Length;
            if (pics != 120) missing.Add($"Res/pics has {pics} images, expected 120");
            if (!File.Exists(Path.Combine(copy, "multiplayer.dat"))) missing.Add("StreamingAssets/CradleNoels/multiplayer.dat");
            foreach (string lang in LocalizationFolders)
            {
                string file = $"{lang}{MTRExtension.LOCALIZATION_FILE_NAME}.txt";
                if (!File.Exists(Path.Combine(res, lang, file))) missing.Add($"Res/{lang}/{file}");
            }
            if (missing.Count > 0)
            {
                throw new Exception("missing " + string.Join(", ", missing.Take(8)) + (missing.Count > 8 ? $" and {missing.Count - 8} more" : ""));
            }
            return $"{pxls.Count} pxls, {pics} preview images, {LocalizationFolders.Length} languages";
        }

        private static string CheckLocalization()
        {
            string[] keys = ["btn_multiplayer", "multiplayer_cata", "Title_multiplayer_top", "Config_mpconfig_show_nicknames"];
            string[] missing = keys.Where(k => TX.getTX(k, true, true) == null).ToArray();
            if (missing.Length > 0)
            {
                throw new Exception("keys not in the game's text table: " + string.Join(", ", missing));
            }
            return $"{keys.Length} keys found";
        }

        private static CNPeerMessage SampleMessage() => new()
        {
            PeerId = 7,
            Type = CNPeerMessageType.NotifyNoelMagic,
            NotifyNoelMagic = new NotifyNoelMagic { Type = NotifyMagicTpe.Kill, Kind = 3, T = 1.5f, Key = "selftest" }
        };

        private static string Describe(CNPeerMessage m)
            => $"{m?.PeerId}/{m?.Type}/{m?.NotifyNoelMagic?.Type}/{m?.NotifyNoelMagic?.Kind}/{m?.NotifyNoelMagic?.T}/{m?.NotifyNoelMagic?.Key}";

        private static byte[] Serialize(CNPeerMessage m)
        {
            using MemoryStream stream = new();
            Serializer.Serialize(stream, m);
            return stream.ToArray();
        }

        private static CNPeerMessage Deserialize(byte[] data)
        {
            using MemoryStream stream = new(data);
            return Serializer.Deserialize<CNPeerMessage>(stream);
        }

        private static string CheckProtobuf()
        {
            CNPeerMessage sent = SampleMessage();
            byte[] data = Serialize(sent);
            CNPeerMessage back = Deserialize(data);
            if (Describe(back) != Describe(sent))
            {
                throw new Exception($"round trip changed the message: {Describe(sent)} -> {Describe(back)}");
            }
            return $"round trip ok ({data.Length} bytes)";
        }

        /// <summary>A host and a client NetManager on 127.0.0.1: connect with the mod's key and deliver one serialized message.</summary>
        private static string CheckLoopback()
        {
            EventBasedNetListener hostListener = new();
            EventBasedNetListener clientListener = new();
            NetManager host = new(hostListener);
            NetManager client = new(clientListener);
            CNPeerMessage received = null;
            bool connected = false;
            hostListener.ConnectionRequestEvent += request => request.AcceptIfKey(DB.P2P_ACCESS_KEY);
            hostListener.NetworkReceiveEvent += (peer, reader, method) =>
            {
                received = Deserialize(reader.GetRemainingBytes());
                reader.Recycle();
            };
            clientListener.PeerConnectedEvent += peer =>
            {
                connected = true;
                peer.Send(Serialize(SampleMessage()), DeliveryMethod.ReliableOrdered);
            };
            try
            {
                if (!host.Start(0))
                {
                    throw new Exception("host could not start");
                }
                client.Start();
                client.Connect("127.0.0.1", host.LocalPort, DB.P2P_ACCESS_KEY);
                var watch = Stopwatch.StartNew();
                while (received == null && watch.ElapsedMilliseconds < 3000)
                {
                    host.PollEvents();
                    client.PollEvents();
                    Thread.Sleep(10);
                }
                if (received == null)
                {
                    throw new Exception(connected ? "connected but nothing arrived within 3 s" : "client did not connect within 3 s");
                }
                if (Describe(received) != Describe(SampleMessage()))
                {
                    throw new Exception($"message changed in transit: {Describe(received)}");
                }
                return $"loopback ok on port {host.LocalPort} in {watch.ElapsedMilliseconds} ms";
            }
            finally
            {
                client.Stop();
                host.Stop();
            }
        }

        /// <summary>Inverse and color Noels plus their preview images, loaded by Patch_MTR_initPrAnimatorPxl when the game world loads.</summary>
        private static string CheckNoelVariants()
        {
            var colors = Enum.GetValues(typeof(ColorNoelColor)).Cast<ColorNoelColor>().ToList();
            var missing = new List<string>();
            if (MTRExtension.PConNoelIAnim == null) missing.Add("inverse Noel poses");
            foreach (ColorNoelColor c in colors)
            {
                try
                {
                    if (MTRExtension.GetPrPoseContainer(c) == null) missing.Add($"{c} poses");
                }
                catch (KeyNotFoundException)
                {
                    missing.Add($"{c} poses");
                }
            }
            int noelPreviews = MTRExtension.NoelPreviews.Values.Sum(a => a.Count(i => i != null));
            int colorPreviews = MTRExtension.ColorPreviews.Values.Sum(a => a.Count(i => i != null));
            if (noelPreviews != 24) missing.Add($"{noelPreviews}/24 Noel previews");
            if (colorPreviews != colors.Count * 12) missing.Add($"{colorPreviews}/{colors.Count * 12} color previews");
            if (missing.Count > 0)
            {
                throw new Exception("not loaded: " + string.Join(", ", missing));
            }
            return $"inverse + {colors.Count} colors, {noelPreviews + colorPreviews} previews";
        }
    }
}
