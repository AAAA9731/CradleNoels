using System;
using m2d;
using nel;
using UnityEngine;

namespace CradleNoels.Shadow
{
    /// <summary>
    /// A remote player's Noel in the local map. It never reads input: a patch set (ShadowNoelPatches) makes the game ask
    /// this object instead of the keyboard, and ShadowNoels copies each received snapshot into the fields below.
    /// </summary>
    public class ShadowNoel : PRMain
    {
        public int ID;
        public ShadowNoelProfile Profile;

        public bool ChantMagic;
        public float MagicAgR;
        public float MagicT;
        public STATE CurState;
        public int MagicHoldAim;

        public bool IsEvadeO;
        public bool IsAtkO;

        public M2Shield.STATE CurShieldState;

        private PrAnimator AnmN;
        private string lastError;

        public override void newGame()
        {
            this.hp = (this.maxhp = 150);
            this.mp = (this.maxmp = 200);
            this.EpCon ??= new EpManager(this);
            if (base.VO == null)
            {
                base.VO = new PrVoiceController(this, MTR.VcNoelSource, this.snd_key + ".voice");
                this.BetoMng = BetobetoManager.GetManager("noel");
            }
            base.newGame();
            this.Ser.clear();
            this.EpCon.newGame();
            this.EggCon.newGame(false);
            this.GaugeBrk.reset();
            base.key = "shadow_noel";
            this.AbsorbCon = new AbsorbManagerContainer(5, this);
        }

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
            AnmN = new ShadowNoelAnimator(this, animator, container, false);
            Anm = AnmN;
            AnmN.initS(animator);
        }

        public override void appear(Map2d Mp)
        {
            // The camera and the "rebagacha" announcement must only follow the local player. If appear throws, the
            // flag still has to come back down, or the real player would never be assigned as the map's center.
            ShadowNoels.Spawning = true;
            try
            {
                base.appear(Mp);
            }
            finally
            {
                ShadowNoels.Spawning = false;
            }

            this.UP?.destruct();
            this.UP = null;
        }

        public override void refineMoveKey(bool ignore_keypushdown = false) { }

        public override bool runUi()
        {
            var tg = this.Mp.TalkTarget_;
            bool rt = base.runUi();
            if (tg != this.Mp.TalkTarget_)
            {
                this.Mp.setTalkTarget(tg);
            }
            return rt;
        }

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
            Skill.ShE.Shield.stt = CurShieldState;
            if (IsEvadeO && state != STATE.SHIELD_BUSH && state != STATE.EVADE)
            {
                if (state != STATE.SHIELD_LARIAT)
                {
                    Skill.ShE.Shield.activate(false, false);
                }
            }
            else if (state != STATE.SHIELD_LARIAT)
            {
                Skill.ShE.Shield.deactivate(false, false);
            }
            Skill.ShE.Shield.run(TS);
            try
            {
                base.runPre();
            }
            catch (Exception ex)
            {
                Report("runPre", ex);
            }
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

        public override HITTYPE getHitType(M2Ray Ray)
        {
            return HITTYPE.EN;
        }

        public override void deactivateFromMap()
        {
            base.deactivateFromMap();
            // Leaving a map takes the nickname with it, while the Noel itself is carried over to the next map.
            ShadowNoels.ReleaseNameplates(ID);
        }

        public void ReawakeMagic(MGKIND kind, float t)
        {
            Skill.reawakeMagic(kind);
            Skill.CurMg?.castedTimeResetTo(t);
        }

        public void SleepMagic()
        {
            Skill.CurMg?.Sleep(false);
        }

        public void KillMagic()
        {
            if (Skill.CurMg is null)
            {
                return;
            }
            Skill.CurMg.close(true);
            Skill.CurMg.kill(-1f);
            Skill.OcSlots.clearMagic(Skill.CurMg, false);
            Skill.CurMg = null;
            Skill.MagicSel.deactivate();
        }
    }
}
