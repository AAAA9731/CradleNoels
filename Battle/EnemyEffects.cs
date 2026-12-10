using System;
using System.Collections.Generic;
using System.Linq;
using m2d;
using nel;
using XX;

namespace CradleNoels.Battle;

internal static class EnemyEffects
{
    // Native combat emitters used for wind-up, impact, projectile break and death.
    internal static readonly HashSet<string> Keys = new((
        "bomb_hit_critical dropliquid_explode dropliquid_explode_prepare ehome_summon_shot ehome_summon_shot_explode ehome_summon_shot_prog " +
        "empress_jump empress_runattack_attack1 empress_runattack_attack2 empress_runattack_charge empress_shotgun_charge empress_shotgun_fall_elec empress_shotgunfall0 empress_shotgunfall1 empress_shotgunfall_land " +
        "enemy_die enemy_nattr_fire enemy_nattr_ice enemy_nattr_splash_fire enemy_nattr_splash_ice enemy_nattr_splash_thunder enemy_nattr_thunder " +
        "fox_candleshot_erased fox_chaserball_explode fox_chaserball_explode_prepare fox_chaserball_shot fox_fireball_appear fox_fireball_break fox_splashball_break fox_splashball_charge fox_splashball_shot " +
        "frog_jump_init gecho_spin_attack gecho_spin_prepare golemL_swing_attack_2 golemL_swing_attack_3 golem_shot_broken golemtoy_arrow_prepare_1 golemtoy_mkb_bump_prepare golemtoy_mkb_jump golemtoy_rm_shot golemtoy_rm_shot_charge gorem_shot_start ground_pound_attacked " +
        "honeycomb_bush_attack honeycomb_bush_prepare honeycomb_gun_prepare honeycomb_gun_shot honeycomb_needle_appear honeycomb_needle_prepare0 honeycomb_needle_prepare1 honeycomb_needle_prepare2 honeycomb_orbit_charge0 honeycomb_orbit_charge1 honeycomb_orbit_charge2 honeycomb_orbit_charge3 honeycomb_wip_prepare0 honeycomb_wip_prepare1 " +
        "land_enemy_splash_water leech_attack0 leech_attack1 leech_od_walk_prepare leechqueen_attack0_0_star leechqueen_attack0_1 leechqueen_attack0_hit_ground leechqueen_shot_0 leechqueen_shot_1 leechqueen_shot_prepare leechqueen_shot_trigger machine_die mage_small_punch_swing " +
        "mg_ceildrop_prepare mg_stonebullet_prepare mgolem_gunshot_fly mgolem_gunshot_hit mgolem_gunshot_init mgolem_gunshot_shoot mgolem_jumpwire_close mgolem_jumpwire_close_quit mgolem_jumpwire_hit mgolem_jumpwire_jumpinit mgolem_jumpwire_release mgolem_jumpwire_shot mgolem_od_mispod_shotone " +
        "mimic_atk_jump missile_selfbomb mush_guard mush_guard_init mush_shot_bomb_gas mush_small_punch_swing od_bigjump od_explode od_mush_charge_mist od_mush_charge_mist_end od_mush_charge_power overdrive_mush_jump_gas_burst pentapod_beam0 pentapod_jump_init " +
        "pig_attack1_wallhit pig_jump_init pig_jump_prepare pig_liftup_attack0 pig_liftup_attack1 ramda_jump ramda_punch_main ramda_punch_main_prepare ramda_punch_weed ramda_punch_weed_bump ramda_punch_weed_prepare " +
        "ser_attackup_init slime_attack_charge slime_attack_start snake_dig_getout_prepare snake_guard_attack sponge_attack_act sponge_attack_init sponge_shot_bounce sponge_shot_explode sponge_shot_init sponge_shot_release sponge_shot_splash stain_basic_fire stain_basic_ice " +
        "boss_explode boss_killed_explode boss_ministun bsspider_afterimage bsspider_backstep_init bsspider_bigbeam_charge bsspider_bigbeam_release bsspider_bigbeam_shoot bsspider_dangerous_star bsspider_dive_agd bsspider_dive_init bsspider_dive_land bsspider_grawl bsspider_minibeam_tale bsspider_side_attack bsspider_splash_explode bsspider_trap_hms_charge bsspider_trapshot_init en_stunned en_summoned_prepare en_summoned golemtoy_arrow_shot_rotate " +
        "nusi_bigran_growl nusi_bigrun_bump nusi_cage_open nusi_charge_hit_0 nusi_charge_hit_1 nusi_charge_prep_beep nusi_cure_success nusi_damage_in_stun nusi_die nusi_die_explode nusi_die_tentacle_explode nusi_fainttentacle_appear nusi_fainttentacle_drill_prepare nusi_fainttentacle_hit nusi_reflected_spore nusi_shot_explode nusi_shot_prep_0 nusi_shot_prep_1 nusi_shot_targetting nusi_shot_trigger nusi_spore_fall nusi_spore_killed nusi_spore_prep_0 nusi_spore_prep_1 nusi_spore_spike nusit_dangerous_star nusit_grab_end nusit_grab_prep_1 nusit_grab_prep_2 nusit_grab_trigger nusit_strg_hit nusit_underpunch nusivo_fainttentacle_grawl reflect_circle " +
        "thunderball_shot_appear thunderball_shot_bounce thunderball_shot_break uni_drill_attack_release uni_od_splash_needle_disappear uni_od_splash_needle_first uni_shot_broken uni_shot_init uni_shot_released").Split(' '));

    private static readonly Dictionary<PtcHolder, Dictionary<string, float>> vars = new();
    private static readonly Queue<(int owner, int projectile, MagicEvent fx)> pending = new();
    private static readonly Queue<(int owner, BossMist mist)> mist = new();
    private static NelEnemy Actor(PtcHolder h) => h.Con is MagicItem m ? m.Caster as NelEnemy : h.Con as NelEnemy;

    internal static void Variable(PtcHolder h, string key, double v)
    {
        if (!EnemySync.Enabled || !EnemySync.IsOwner(Actor(h)) || key == null || key.Length > 48 || !float.IsFinite((float)v)) return;
        if (!vars.TryGetValue(h, out var a)) vars[h] = a = new();
        if (a.Count < 32 || a.ContainsKey(key)) a[key] = (float)v;
    }

    internal static void Publish(PtcHolder h, string key, MagicAction action, PtcHolder.PTC_HOLD hold, PTCThread.StFollow follow, bool flag)
    {
        if (!EnemySync.Enabled || Actor(h) is not NelEnemy actor || EnemySync.Serial(actor) is not int id) return;
        vars.Remove(h, out var values);
        if (!MatchFlow.Fighting || !Keys.Contains(key)) return;
        if ((key is "en_summoned_prepare" or "en_summoned") && (!EnemySync.BossRound || actor is not NelEnemyBoss)) return;
        var magic = h.Con as MagicItem;
        if (magic == null && BossSync.IsPart(actor) && !BossSync.OnlyHere) return;
        var pos = magic?.getEffectPos() ?? new UnityEngine.Vector2(actor.x, actor.y);
        MatchFlow.BattleChat.SendEnemyEffect(magic?.id ?? -1, new MagicEvent { Action = action, Serial = id, Kind = MGKIND.BASIC_SHOT,
            Tick = MatchClock.Frame, X = pos.x, Y = pos.y, Effect = key, Flags = (int)hold, Follow = (int)follow, Detached = flag, Variables = values?.ToArray() });
    }

    internal static void Receive(int owner, int projectile, MagicEvent fx) => pending.Enqueue((owner, projectile, fx));
    internal static void ReceiveMist(int owner, BossMist sample) => mist.Enqueue((owner, sample));
    internal static void Clear() { vars.Clear(); pending.Clear(); mist.Clear(); }

    internal static void Tick(PRNoel local)
    {
        while (mist.TryPeek(out var entry) && entry.mist.Tick <= MatchClock.Frame)
        {
            mist.Dequeue();
            if (EnemySync.Find(entry.owner, entry.mist.Caster) is NelNBoss_Nusi boss)
                entry.mist.Apply(boss, local.NM2D.MIST);
        }
        while (pending.TryPeek(out var item) && (!EnemySync.BossRound || item.fx.Tick <= MatchClock.Frame))
        {
            pending.Dequeue();
            var fx = item.fx;
            var actor = EnemySync.Find(item.owner, fx.Serial);
            var emitter = item.projectile < 0 ? null : EnemyShots.Emitter(item.owner, item.projectile);
            if (emitter == null && (actor == null || item.projectile >= 0))
            {
                if (fx.Action == MagicAction.ActorParticle)
                {
                    var map = local.Mp;
                    map.PtcSTsetVar("cx", fx.X).PtcSTsetVar("cy", fx.Y);
                    if (fx.Variables != null) foreach (var v in fx.Variables) map.PtcSTsetVar(v.Key, v.Value);
                    map.PtcST(fx.Effect);
                }
                continue;
            }
            var holder = emitter?.PtcHld ?? actor.PtcHld;
            if (fx.Action == MagicAction.ActorStop) { holder.killPtc(fx.Effect, fx.Detached); continue; }
            if (emitter != null) emitter.defineParticlePreVariable(); else actor.defineParticlePreVariable();
            if (fx.Variables != null) foreach (var v in fx.Variables) holder.Var(v.Key, v.Value);
            holder.PtcSTTimeFixed(fx.Effect, 0f, (PtcHolder.PTC_HOLD)fx.Flags, (PTCThread.StFollow)fx.Follow, fx.Detached);
        }
    }
}
