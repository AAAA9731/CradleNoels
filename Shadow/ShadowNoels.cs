using System;
using System.Collections.Generic;
using CradleLoader.DevConsole;
using CradleNoels.Localization;
using m2d;
using nel;
using UnityEngine;
using XX;

namespace CradleNoels.Shadow
{
    /// <summary>What a remote player looks like: their chosen name, skin and name color, and the team they play on.</summary>
    public sealed class ShadowNoelProfile
    {
        public string Nickname = "";
        /// <summary>Index into <see cref="NoelSkins"/>.</summary>
        public int Skin;
        public int Faction;
        /// <summary>RGB color behind the nickname.</summary>
        public int BackgroundRgb = 0x595760;
    }

    /// <summary>One remote player: the latest snapshot received, and the Noel currently standing in the local map for them, if any.</summary>
    public sealed class ShadowNoelInstance
    {
        internal ShadowNoelInstance(int id, ShadowNoelProfile profile)
        {
            ID = id;
            Profile = profile;
        }

        public int ID { get; }
        public ShadowNoelProfile Profile { get; internal set; }
        public NoelSnapshot Snapshot { get; internal set; }
        /// <summary>Connection delay to show after the nickname; null hides it.</summary>
        public int? PingMs { get; set; }
        public ShadowNoel Noel { get; internal set; }
        internal ShadowNoelNickname Nameplate;
        internal ShadowNoelNickname Message;
        internal bool Placed;
        internal string TriedCane;
        internal string LastError;

        public string DisplayName => ShadowNoels.FactionTag(Profile.Faction) + (string.IsNullOrWhiteSpace(Profile.Nickname)
            ? $"{CradleNoelsText.cradlenoels_room_guest} {ID}" : Profile.Nickname.Trim());
    }

    /// <summary>
    /// Keeps a puppet Noel in the local map for every remote player whose snapshot says they are in the same map,
    /// and removes it when they leave. Everything runs on the main thread from <see cref="Tick"/>; the network layer only
    /// calls <see cref="Add"/>, <see cref="Receive"/> and <see cref="Remove"/>.
    /// </summary>
    public static class ShadowNoels
    {
        // Farther than this (in map cells) the puppet jumps instead of gliding.
        private const float SnapDistance = 6f;
        // Higher is snappier; at 18 the puppet covers 90% of a gap in about an eighth of a second.
        private const float Smoothing = 18f;
        private const int MirrorId = -1;

        private static readonly Dictionary<int, ShadowNoelInstance> instances = new();
        private static readonly List<ShadowNoelInstance> scratch = new();
        private static ShadowNoelNickname localNameplate;
        private static ShadowNoelNickname localMessage;
        private static string localError;
        private static float mirrorOffset;

        /// <summary>True while a puppet is being added to a map; the game's "new player" hooks must skip it.</summary>
        internal static bool Spawning { get; set; }
        /// <summary>Whether puppets and nicknames are maintained at all (a multiplayer match, or the mirror test).</summary>
        public static bool Active { get; set; }
        public static bool ShowNicknames { get; set; } = true;
        public static bool ShowPing { get; set; }
        /// <summary>Whether nicknames start with the faction mark, e.g. "[B] ". Only matches with teams use it.</summary>
        public static bool ShowFactions { get; set; }

        /// <summary>The mark in front of a nickname: factions 1, 2, 3... are A, B, C...</summary>
        public static string FactionTag(int faction) =>
            ShowFactions && faction >= 1 && faction <= 26 ? "[" + (char)('A' + faction - 1) + "] " : "";
        /// <summary>The player's own Noel: the map's key player. Puppets never become it (see <c>Patch_Map2d_assignCenterPlayer</c>).</summary>
        public static PRNoel LocalPlayer
        {
            get
            {
                // The game's own player object first: the map's key player can be another mover while a puppet stands in the map.
                var noel = (M2DBase.Instance as NelM2DBase)?.getPrNoel();
                if (noel != null && !noel.destructed && noel.Mp != null) return noel;
                return CradleLoader.CLAPI.Game.World.CurrentPlayer as PRNoel;
            }
        }
        public static ShadowNoelProfile LocalProfile { get; set; } = new();
        /// <summary>Whether two factions fight each other; the room decides.</summary>
        public static Func<int, int, bool> AreOpponents { get; set; } = (_, _) => false;

        public static IReadOnlyDictionary<int, ShadowNoelInstance> Instances => instances;

        /// <summary>Registers a remote player. Calling it again for the same id only replaces the profile.</summary>
        public static ShadowNoelInstance Add(int id, ShadowNoelProfile profile)
        {
            if (instances.TryGetValue(id, out var existing))
            {
                existing.Profile = profile;
                return existing;
            }
            return instances[id] = new ShadowNoelInstance(id, profile);
        }

        public static void Receive(int id, NoelSnapshot snapshot)
        {
            if (instances.TryGetValue(id, out var instance))
            {
                instance.Snapshot = snapshot;
            }
        }

        public static void Remove(int id)
        {
            if (!instances.TryGetValue(id, out var instance)) return;
            Despawn(instance);
            instances.Remove(id);
        }

        /// <summary>Drops every remote player and the local nickname; the next match starts clean.</summary>
        public static void Clear()
        {
            scratch.Clear();
            scratch.AddRange(instances.Values);
            foreach (var instance in scratch) Despawn(instance);
            scratch.Clear();
            instances.Clear();
            DestroyLabel(ref localNameplate);
            DestroyLabel(ref localMessage);
        }

        /// <summary>Shows a short chat message above a player's head; id is a remote player id, or null for the local player.</summary>
        public static void ShowMessage(int? id, string textKey)
        {
            if (!id.HasValue) localMessage?.ShowMsg(textKey);
            else if (instances.TryGetValue(id.Value, out var instance)) instance.Message?.ShowMsg(textKey);
        }

        internal static void Install()
        {
            // Back at the title screen the match is over: puppets, nameplates and the local nickname go with it.
            CradleLoader.CLAPI.Game.Callbacks.WorldEnded += (_, _) => Clear();
        }

        /// <summary>Called when a puppet leaves its map: the nicknames belong to the map and are gone, and are made again by <see cref="Tick"/>.</summary>
        internal static void ReleaseNameplates(int id)
        {
            if (!instances.TryGetValue(id, out var instance)) return;
            DestroyLabel(ref instance.Nameplate);
            DestroyLabel(ref instance.Message);
        }

        internal static void Tick()
        {
            if (!Active) return;
            var local = LocalPlayer;
            if (local == null || local.destructed || local.Mp == null)
            {
                Forget();
                return;
            }

            if (instances.TryGetValue(MirrorId, out var mirror))
            {
                var snapshot = NoelSnapshot.Capture(local);
                if (snapshot != null) snapshot.X += mirrorOffset;
                mirror.Snapshot = snapshot;
            }

            try { EnsureLocalLabels(local); }
            catch (Exception ex) { Warn(ref localError, "local nickname", ex); }

            scratch.Clear();
            scratch.AddRange(instances.Values);
            foreach (var instance in scratch)
            {
                try { Step(instance, local); }
                catch (Exception ex) { Warn(ref instance.LastError, $"Shadow Noel {instance.ID}", ex); }
            }
        }

        // The player's Noel is gone (back to the title, or a new game): what we hold belongs to a map that no longer exists.
        private static void Forget()
        {
            foreach (var instance in instances.Values)
            {
                instance.Noel = null;
                instance.Nameplate = null;
                instance.Message = null;
            }
            localNameplate = null;
            localMessage = null;
        }

        private static void Step(ShadowNoelInstance instance, PRNoel local)
        {
            var snapshot = instance.Snapshot;
            if (snapshot == null) return;
            if (snapshot.MapKey != local.Mp.key)
            {
                Despawn(instance);
                return;
            }
            if (!Alive(instance.Noel) || instance.Noel.Mp != local.Mp)
            {
                Despawn(instance);
                Spawn(instance, local.Mp, snapshot);
                if (instance.Noel == null) return;
            }
            Follow(instance, snapshot);
            Apply(instance, snapshot);
            instance.Noel.Anm.checkFrameInRunning();
            EnsureLabels(instance);
        }

        private static void Spawn(ShadowNoelInstance instance, Map2d map, NoelSnapshot snapshot)
        {
            // Created where the player really is: spawning at the local player and moving later shows a flash there.
            var noel = map.createMover<ShadowNoel>("ShadowNoel", snapshot.X, snapshot.Y);
            noel.ID = instance.ID;
            noel.Profile = instance.Profile;
            noel.newGame();
            noel.gameObject.AddComponent<Rigidbody2D>();
            noel.gameObject.name = "ShadowNoel";
            map.assignMover(noel);
            instance.Noel = noel;
            instance.Placed = false;
            instance.TriedCane = null;
            Plugin.Logger.LogInfo($"Shadow Noel {instance.ID} appeared in {map.key} at {snapshot.X:0.0},{snapshot.Y:0.0}");
        }

        private static void Despawn(ShadowNoelInstance instance)
        {
            DestroyLabel(ref instance.Nameplate);
            DestroyLabel(ref instance.Message);
            var noel = instance.Noel;
            instance.Noel = null;
            if (noel == null) return;
            if (!noel.destructed)
            {
                try
                {
                    MagicReplay.Kill(noel);
                    var map = noel.Mp;
                    map?.destructPxlAnimByMover(noel);
                    map?.removeMover(noel);
                    noel.destruct();
                }
                catch (Exception ex)
                {
                    Plugin.Logger.LogWarning($"Removing Shadow Noel {instance.ID}: {ex.Message}");
                }
            }
            if (noel != null) UnityEngine.Object.DestroyImmediate(noel.gameObject);
        }

        private static void Follow(ShadowNoelInstance instance, NoelSnapshot snapshot)
        {
            var noel = instance.Noel;
            if (noel.Phy == null) return;
            float dx = snapshot.X - noel.x;
            float dy = snapshot.Y - noel.y;
            if (!instance.Placed || dx * dx + dy * dy > SnapDistance * SnapDistance)
            {
                noel.setTo(snapshot.X, snapshot.Y);
                instance.Placed = true;
            }
            else
            {
                // Snapshots arrive a few times a second; gliding toward them looks continuous where setting the position would stutter.
                float k = 1f - Mathf.Exp(-Smoothing * Mathf.Min(Time.unscaledDeltaTime, 0.1f));
                noel.setTo(noel.x + dx * k, noel.y + dy * k);
            }
            noel.Phy.killSpeedForce(true, true, true, true, true);
        }

        private static void Apply(ShadowNoelInstance instance, NoelSnapshot snapshot)
        {
            var noel = instance.Noel;
            noel.RemoteState = snapshot;
            noel.setAim((AIM)snapshot.Aim);
            noel.t_state = snapshot.StateTime;
            noel.decline = (M2MoverPr.DECL)snapshot.Decline;
            NoelStatus.Apply(noel.Ser, snapshot.Statuses);
            noel.Anm.frozen_lv = snapshot.FrozenLevel;
            noel.Anm.stone_lv = snapshot.StoneLevel;
            noel.Anm.frz_state = (FrozenSwitcher.FRZ_STATE)snapshot.FrozenState;
            if (noel.Anm is ShadowNoelAnimator animator && (animator.pose_title != snapshot.Pose || noel.RenderedOutfit != snapshot.Outfit))
            {
                animator.setPose(snapshot.Pose);
                noel.RenderedOutfit = snapshot.Outfit;
            }
            var animation = noel.Anm.getAnimator();
            int frames = animation.getCurrentSequence()?.countFrames() ?? 0;
            if (frames > 0 && animation.cframe != snapshot.AnimationFrame)
                noel.Anm.animReset(Mathf.Clamp(snapshot.AnimationFrame, 0, frames - 1));
            animation.timescale = snapshot.PlaybackSpeed;
            if (snapshot.MaxHp > 0) noel.maxhp = snapshot.MaxHp;
            if (snapshot.MaxMp > 0) noel.maxmp = snapshot.MaxMp;
            noel.hp = MatchFlow.IsSpectator(noel) ? noel.maxhp : snapshot.Hp;
            noel.mp = snapshot.Mp;
            SetCane(instance, snapshot);
            noel.CurState = (PR.STATE)snapshot.State;
            SetHittable(noel, !MatchFlow.IsSpectator(noel) && AreOpponents(LocalProfile.Faction, instance.Profile.Faction));
            noel.ChantMagic = snapshot.ChantMagic;
            noel.ChantCompleted = snapshot.ChantCompleted;
            noel.MagicAgR = snapshot.MagicAgR;
            noel.Skill.mp_hold = snapshot.MagicHold;
            noel.MagicT = snapshot.MagicT;
            noel.MagicHoldAim = snapshot.MagicHoldAim;
            noel.IsEvadeO = snapshot.IsEvadeO;
            noel.IsAtkO = snapshot.IsAtkO;
            var skill = noel.Skill;
            skill.ShE.evade_t = snapshot.EvadeT;
            noel.CurShieldState = (M2Shield.STATE)snapshot.ShieldState;
            noel.ApplyShield();
            skill.Cursor.t_hold = snapshot.HoldT;
        }

        private static void SetCane(ShadowNoelInstance instance, NoelSnapshot snapshot)
        {
            var skill = instance.Noel.getSkillManager();
            string key = snapshot.CaneKey;
            // An unknown key (a mod this machine lacks) would otherwise be looked up every frame.
            if (string.IsNullOrEmpty(key) || key == instance.TriedCane) return;
            var equipped = skill.getCurrentCaneEquip();
            if (equipped.GetItem()?.key == key && equipped.grade == snapshot.CaneGrade) return;
            NelItem item = NelItem.GetById(key, true);
            CaneManager.CaneItem cane = item == null ? null : CaneManager.Get(item, true);
            if (cane == null)
            {
                instance.TriedCane = key;
                return;
            }
            skill.switchCane(cane, (byte)snapshot.CaneGrade, false);
        }

        // Opponents can be hit like an enemy; teammates are walked through like the player.
        private static void SetHittable(ShadowNoel noel, bool hittable)
        {
            string tag = hittable ? "MoverEn" : "MoverPr";
            if (noel.gameObject.CompareTag(tag)) return;
            noel.gameObject.tag = tag;
            noel.gameObject.layer = hittable ? 23 : 0; // 23 is the enemy layer, 0 the default layer
        }

        private static bool Alive(M2Mover mover) => mover != null && !mover.destructed;

        private static void EnsureLabels(ShadowNoelInstance instance)
        {
            var noel = instance.Noel;
            var color = ColorOf(instance.Profile.BackgroundRgb);
            if (!Alive(instance.Nameplate))
            {
                instance.Nameplate = CreateLabel(noel, "CNNickname_" + instance.ID, instance.DisplayName, -50f, color);
            }
            if (!Alive(instance.Message))
            {
                instance.Message = CreateLabel(noel, "CNMessage_" + instance.ID, "", 0f, color);
            }
            instance.Nameplate.SetBgColor(color);
            instance.Message.SetBgColor(color);
            instance.Nameplate.SetText(instance.DisplayName);
            instance.Nameplate.SetPing(ShowPing ? instance.PingMs : null);
        }

        private static void EnsureLocalLabels(PRNoel local)
        {
            var color = ColorOf(LocalProfile.BackgroundRgb);
            string name = FactionTag(LocalProfile.Faction) + (string.IsNullOrWhiteSpace(LocalProfile.Nickname) ? "" : LocalProfile.Nickname.Trim());
            if (!Alive(localNameplate) || localNameplate.GetFollowTarget() != local)
            {
                localNameplate = CreateLabel(local, "CNNickname_local", name, -50f, color);
            }
            if (!Alive(localMessage) || localMessage.GetFollowTarget() != local)
            {
                localMessage = CreateLabel(local, "CNMessage_local", "", 0f, color);
            }
            localNameplate.SetBgColor(color);
            localMessage.SetBgColor(color);
            localNameplate.SetText(name);
        }

        // Names are only labels for the editor: labels are tracked by reference, so two players with the same nickname cannot collide.
        private static ShadowNoelNickname CreateLabel(PRMain target, string name, string text, float offsetY, Color background)
        {
            target.getPosition(out float x, out float y);
            var map = target.Mp;
            var label = map.createMover<ShadowNoelNickname>(name, x, y);
            label.SetFollowTarget(target, new Vector2(0f, -2f));
            label.SetTextSize(20f);
            label.SetTextColor(uint.MaxValue);
            label.SetTextOffset(0f, offsetY);
            label.SetBgColor(background);
            label.SetText(text);
            map.assignMover(label);
            label.appear(map);
            return label;
        }

        private static void DestroyLabel(ref ShadowNoelNickname label)
        {
            var value = label;
            label = null;
            if (value == null || value.destructed) return;
            try
            {
                value.Mp?.removeMover(value);
                value.destruct();
            }
            catch (Exception ex)
            {
                Plugin.Logger.LogWarning("Removing a nickname: " + ex.Message);
            }
        }

        private static Color ColorOf(int rgb) =>
            new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);

        // A failure that repeats every frame is logged once.
        private static void Warn(ref string last, string where, Exception ex)
        {
            string text = where + ": " + ex.Message;
            if (text == last) return;
            last = text;
            Plugin.Logger.LogWarning(text);
        }

        [CLCommand("aaaa.cradlenoels.shadow", Description = "Test the remote Noel without a second player: a copy of you stands beside you in the world. Pass a skin index 0-9, or off.")]
        private static string MirrorCommand(string arg = "0")
        {
            if (arg == "off")
            {
                Remove(MirrorId);
                Active = false;
                Clear();
                return "shadow Noel off";
            }
            if (!int.TryParse(arg, out int skin) || skin < 0 || skin >= NoelSkins.Count)
            {
                throw new ArgumentException("Pass a skin index from 0 to " + (NoelSkins.Count - 1) + ", or off.");
            }
            if (LocalPlayer == null || LocalPlayer.destructed) throw new InvalidOperationException("There is no player yet; start a game first.");
            Battle.MatchDriver.Ensure();
            Active = true;
            LocalProfile = new ShadowNoelProfile { Nickname = "You", BackgroundRgb = 0x3C78C8 };
            Add(MirrorId, new ShadowNoelProfile { Nickname = "Shadow", Skin = skin, BackgroundRgb = 0xC83C3C });
            mirrorOffset = 2.5f;
            return "shadow Noel on, skin " + NoelSkins.Keys[skin];
        }
    }
}
