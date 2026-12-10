using System.Collections.Generic;
using System.Linq;
using m2d;
using nel;
using XX;

namespace CradleNoels.Battle;

internal static class PlayerParticles
{
    internal static readonly HashSet<string> Keys = new()
    {
        "comet_ground_bump", "evade_counter_prepare", "evade_init", "evade_jump", "evade_jump_execute",
        "evadecounter_atk_prepare0", "evadecounter_atk_prepare1", "evadecounter_attack", "guard_bush_apply",
        "itembomb_initialize", "justguard_prepare", "magic_recast_pr", "pr_binta_sink", "shield_break",
        "shield_deactivate", "shield_explode", "shield_guard_success", "shield_lariat_init",
        "sliding_sunabokori", "smash_prepare", "sway_sliding_activate", "wheel_ground_bounce", "wheel_ground_bump"
    };
    private static readonly Dictionary<string, float> variables = new();
    private static bool replaying;

    internal static void Variable(PtcHolder holder, string key, double value)
    {
        if (!MatchFlow.Active || holder.Con is not PRNoel pr || pr != ShadowNoels.LocalPlayer ||
            key == null || key.Length > 48 || !float.IsFinite((float)value)) return;
        if (variables.Count < 32 || variables.ContainsKey(key)) variables[key] = (float)value;
    }

    internal static bool Play(PtcHolder holder, string key, PtcHolder.PTC_HOLD hold, PTCThread.StFollow follow, bool top)
    {
        if (replaying || !MatchFlow.Active) return true;
        if (holder.Con is ShadowNoel) return !Keys.Contains(key);
        if (holder.Con is not PRNoel pr || pr != ShadowNoels.LocalPlayer) return true;
        if (Keys.Contains(key))
            MagicWatch.Queue(new MagicEvent { Action = MagicAction.ActorParticle, Kind = MGKIND.BASIC_SHOT, Tick = MatchClock.Frame,
                Effect = key, Follow = (int)follow, Flags = (int)hold, Detached = top, Variables = variables.ToArray() });
        variables.Clear();
        return true;
    }

    internal static void Stop(PtcHolder holder, string key, bool reader)
    {
        if (MatchFlow.Active && holder.Con is PRNoel pr && pr == ShadowNoels.LocalPlayer && Keys.Contains(key))
            MagicWatch.Queue(new MagicEvent { Action = MagicAction.ActorStop, Kind = MGKIND.BASIC_SHOT, Tick = MatchClock.Frame, Effect = key, Detached = reader });
    }

    internal static void Replay(ShadowNoel puppet, MagicEvent e)
    {
        if (e.Action == MagicAction.ActorStop) { puppet.PtcHld.killPtc(e.Effect, e.Detached); return; }
        replaying = true;
        try
        {
            puppet.defineParticlePreVariable();
            if (e.Variables != null) foreach (var v in e.Variables) puppet.PtcHld.Var(v.Key, v.Value);
            puppet.PtcHld.PtcSTTimeFixed(e.Effect, 0f, (PtcHolder.PTC_HOLD)e.Flags, (PTCThread.StFollow)e.Follow, e.Detached);
            if (e.Effect == "shield_explode") puppet.Skill.ShE.Shield.initExplodeEffect(false);
        }
        finally { replaying = false; }
    }

    internal static void Reset() => variables.Clear();
}
