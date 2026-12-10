using m2d;
using nel;

namespace CradleNoels.Shadow
{
    /// <summary>
    /// Everything a remote client needs to draw and animate one Noel. Plain data so the network layer can carry it;
    /// items are named by key because numeric item ids are not the same on every machine.
    /// </summary>
    public sealed class NoelSnapshot
    {
        public string MapKey = "";
        public float X;
        public float Y;
        public string Pose = "stand";
        public int Aim;
        public bool IsCrouch;
        public int Hp;
        public int Mp;
        public int MaxHp;
        public int MaxMp;
        public int State, AnimationFrame, FrozenState;
        public float StateTime, PlaybackSpeed = 1f;
        public uint Decline;
        public byte FrozenLevel, StoneLevel, Outfit;
        internal NoelStatus[] Statuses = System.Array.Empty<NoelStatus>();
        public string CaneKey = "";
        public int CaneGrade;
        public bool ChantMagic, ChantCompleted;
        public float MagicAgR;
        public float MagicHold;
        public float MagicT;
        public int MagicHoldAim;
        public bool IsEvadeO;
        public bool IsAtkO;
        public float EvadeT;
        public float ShieldShiftX;
        public float ShieldShiftY;
        public float ShieldScale;
        public float ShieldPow;
        public int ShieldState;
        public float ShieldAlpha;
        public float ShieldLimit = 260f;
        public float ShieldCenterX, ShieldCenterY;
        public float ShieldTilt, ShieldHitTime, ShieldHitAngle;
        public bool ShieldDrawBehind;
        public float HoldT;

        /// <summary>Reads the local player's current state; null while the player or its map is not ready.</summary>
        public static NoelSnapshot Capture(PRNoel pr)
        {
            if (pr == null || pr.destructed || pr.Mp == null || pr.Anm == null)
            {
                return null;
            }
            pr.getPosition(out float x, out float y);
            M2PrSkill skill = pr.getSkillManager();
            MagicItem magic = skill.CurMg;
            PrCaneEquip cane = skill.getCurrentCaneEquip();
            var shield = skill.ShE.Shield;
            return new NoelSnapshot
            {
                MapKey = pr.Mp.key,
                X = x,
                Y = y,
                Pose = pr.Anm.pose_title,
                Aim = pr.Anm.pose_aim,
                IsCrouch = pr.is_crouch,
                Hp = pr.hp,
                Mp = pr.mp,
                MaxHp = pr.maxhp,
                MaxMp = pr.maxmp,
                State = (int)pr.state, StateTime = pr.t_state, Decline = (uint)pr.decline,
                AnimationFrame = pr.Anm.cframe, PlaybackSpeed = pr.Anm.getAnimator().timescale,
                FrozenState = (int)pr.Anm.frz_state, FrozenLevel = pr.Anm.frozen_lv, StoneLevel = pr.Anm.stone_lv,
                Statuses = NoelStatus.Capture(pr.Ser), Outfit = (byte)pr.outfit_type,
                CaneKey = cane.GetItem()?.key ?? "",
                CaneGrade = cane.grade,
                ChantMagic = pr.magic_chanting, ChantCompleted = skill.magic_chant_completed,
                MagicAgR = magic == null ? 0f : magic.aim_agR,
                MagicHold = skill.mp_hold,
                MagicT = skill.magic_t,
                MagicHoldAim = skill.Cursor.pre_hold_aim,
                IsEvadeO = pr.isEvadeO(),
                EvadeT = skill.ShE.evade_t,
                IsAtkO = pr.isAtkO(),
                ShieldShiftX = shield.shiftx,
                ShieldShiftY = shield.shifty,
                ShieldScale = shield.scale,
                ShieldPow = shield.pow,
                ShieldState = (int)shield.stt,
                ShieldAlpha = shield.alpha,
                ShieldLimit = shield.appearable_time,
                ShieldCenterX = shield.isVisible() ? shield.x - pr.x : 0f,
                ShieldCenterY = shield.isVisible() ? shield.y - pr.y : 0f,
                ShieldTilt = shield.Ocd.zagR,
                ShieldHitTime = shield.hit_t,
                ShieldHitAngle = shield.hit_zagR,
                ShieldDrawBehind = shield.bottom_draw_flag,
                HoldT = skill.Cursor.t_hold
            };
        }
    }
}
