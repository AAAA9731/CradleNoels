using System;
using CradleLoader.AI;
using m2d;
using nel;
using XX;

namespace CradleNoels.Shadow
{
    /// <summary>
    /// A remote player's scripted Noel in the local map. ShadowNoels drives it from received snapshots.
    /// </summary>
    public class ShadowNoel : ScriptedNoel
    {
        public int ID;
        public ShadowNoelProfile Profile;

        public bool ChantCompleted;
        public float MagicAgR;
        public float MagicT;
        public STATE CurState;
        public int MagicHoldAim;

        public M2Shield.STATE CurShieldState;
        internal NoelSnapshot RemoteState;
        internal byte RenderedOutfit = byte.MaxValue;
        public override bool is_crouch => RemoteState?.IsCrouch ?? base.is_crouch;

        internal void ApplyShield()
        {
            var s = RemoteState;
            if (s == null) return;
            var shield = Skill.ShE.Shield;
            shield.stt = CurShieldState;
            shield.pow = s.ShieldPow;
            shield.appearable_time = s.ShieldLimit;
            shield.alpha = s.ShieldAlpha;
            shield.x = x + s.ShieldCenterX;
            shield.y = y + s.ShieldCenterY;
            shield.shiftx = s.ShieldShiftX;
            shield.shifty = s.ShieldShiftY;
            shield.scale = s.ShieldScale;
            shield.Ocd.zagR = s.ShieldTilt;
            shield.hit_t = s.ShieldHitTime;
            shield.hit_zagR = s.ShieldHitAngle;
            shield.bottom_draw_flag = s.ShieldDrawBehind;
            if (shield.isVisible() && shield.Ed == null) shield.initEffect();
            else if (!shield.isVisible() && shield.Ed != null) shield.Ed = Mp.remED(shield.Ed);
        }

        internal readonly System.Collections.Generic.Dictionary<int, MagicReplay> VisualMagic = new();

        private PrAnimator AnmN;
        private string lastError;

        // Local state changes are ignored; the state comes from the remote player (see runPre).
        public override void changeState(STATE state, STATE prestate) { }

        public override void createAnimator(ref PrAnimator Anm)
        {
            if (Profile == null || Anm != null)
            {
                return;
            }
            SfPose = new AnimationShuffler(this);
            NoelType noelType = NoelSkins.TypeOf(Profile.Skin);
            ColorNoelColor color = NoelSkins.ColorOf(Profile.Skin);
            if (!MTRExtension.IsSkinReady(noelType, color))
            {
                Plugin.Logger.LogWarning($"Skin {noelType} ({color}) is not loaded; the normal Noel is used.");
                noelType = NoelType.Normal;
            }
            M2PxlAnimatorRT animator;
            PrPoseContainer container;
            switch (noelType)
            {
                case NoelType.Inverse:
                    animator = Mp.M2D.createBasicPxlAnimatorForRenderTicket(this, MTRExtension.SkinTitle("noel_inverse_magic"), "stand", false, M2Mover.DRAW_ORDER.PR1);
                    container = MTRExtension.PConNoelIAnim;
                    container.iniPxlResourcesASync<PRNoel.OUTFIT>(MTRExtension.Anoel_inverse_pxls, 56f, CaneManager.DefaultCane);
                    break;
                case NoelType.ColorNoel:
                    animator = Mp.M2D.createBasicPxlAnimatorForRenderTicket(this, MTRExtension.SkinTitle(MTRExtension.GetColorNoelName(color)), "stand", false, M2Mover.DRAW_ORDER.PR1);
                    container = MTRExtension.GetPrPoseContainer(color);
                    container.iniPxlResourcesASync<PRNoel.OUTFIT>(MTRExtension.GetColorNoelPxlsFull(color), 56f, CaneManager.DefaultCane);
                    break;
                default:
                    animator = Mp.M2D.createBasicPxlAnimatorForRenderTicket(this, "noel_magic", "stand", false, M2Mover.DRAW_ORDER.PR1);
                    container = MTR.PConNoelAnim;
                    container.iniPxlResourcesASync<PRNoel.OUTFIT>(MTR.Anoel_pxls, 56f, CaneManager.DefaultCane);
                    break;
            }
            AnmN = CreateNoelAnimator(animator, container);
            Anm = AnmN;
            AnmN.initS(animator);
        }

        public override void refineMoveKey(bool ignore_keypushdown = false) { }

        /// <summary>Whose attack it is: a thrown shield casts in its own name, and the attack is its owner's.</summary>
        internal static object OwnerOf(NelAttackInfo attack) =>
            attack.Caster is M2ShieldHitable shield ? shield.Sld.Mv : attack.Caster;

        internal static bool IsFromPuppet(NelAttackInfo attack) => OwnerOf(attack) is ShadowNoel || attack.AttackFrom is ShadowNoel;

        public override void runPre()
        {
            Skill.magic_t = MagicT;
            if (state != CurState)
            {
                try
                {
                    base.changeState(CurState, state);
                }
                catch (Exception ex)
                {
                    // Applying the remote state can fail on state specific setup; take the state anyway so it does not retry every frame.
                    Report("state " + CurState, ex);
                    state = CurState;
                }
            }
            try
            {
                base.runPre();
            }
            catch (Exception ex)
            {
                Report("runPre", ex);
            }
            // The native skill tick can advance or retract the shield. Draw the owner's phase after that tick.
            ApplyShield();
        }

        public override void runPost()
        {
            try
            {
                base.runPost();
            }
            catch (Exception ex)
            {
                Report("runPost", ex);
            }
            Phy.killSpeedForce(true, true, true, true, true);
        }

        // The base update fails whenever a remote state has no local counterpart. Log each distinct failure once instead of every frame.
        private void Report(string where, Exception ex)
        {
            string text = where + ": " + ex.Message;
            if (text == lastError)
            {
                return;
            }
            lastError = text;
            Plugin.Logger.LogWarning($"Shadow Noel {ID} {text}");
        }

        // Attacks pass through allies (and everyone, in a mode without player fights); only opponents can be hit.
        public override HITTYPE getHitType(M2Ray Ray)
        {
            if (Ray?.Caster is NelEnemy enemy && EnemySync.Enabled)
                return !EnemySync.Isolated && EnemySync.IsOwner(enemy) && MatchFlow.CanTarget(ID) ? HITTYPE.PR : HITTYPE.NONE;
            return !MatchFlow.IsSpectator(this) && Profile != null && ShadowNoels.AreOpponents(ShadowNoels.LocalProfile.Faction, Profile.Faction) ? HITTYPE.EN : HITTYPE.NONE;
        }

        /// <summary>Makes a hit visible on this puppet: the red flash and the damage numbers, as on any hit character.</summary>
        internal void ShowHit(int hpDelta, int mpDelta, M2DmgCounterItem.DC kind)
        {
            try
            {
                if (hpDelta < 0 || mpDelta < 0) DMGE.TeSetDmgBlink(MGATTR.NORMAL, 30f, 0.9f);
                setDamageCounter(hpDelta, mpDelta, kind);
            }
            catch (Exception ex)
            {
                Plugin.Logger.LogDebug("Showing a hit on a puppet: " + ex.Message);
            }
        }

        public override void deactivateFromMap()
        {
            base.deactivateFromMap();
            // Leaving a map takes the nickname with it, while the Noel itself is carried over to the next map.
            ShadowNoels.ReleaseNameplates(ID);
        }
    }
}
