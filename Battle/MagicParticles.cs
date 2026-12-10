using System.Collections.Generic;

namespace CradleNoels.Battle;

// Native particle scripts used by player spells in 0.30i. Network messages can only play these effects.
internal static class MagicParticles
{
    internal static readonly HashSet<string> Allowed = new()
    {
        "dropbomb_ball", "dropbomb_explode", "dropbomb_prepare_explode", "dropbomb_prepare_explode_eaten",
        "dropbomb_shot", "evade_jump_deperture", "evade_jump_moving", "flashbang_self_explode",
        "flowerycircle_enter", "flowerycircle_init", "flowerycircle_keep", "hitabsorb_R",
        "itembomb_activate", "itembomb_explode", "itembomb_explode_prepare", "itembomb_lig_explode",
        "itembomb_magic_explode", "itembomb_magic_prepare", "magic_abort", "magic_chanted",
        "magic_circle_close", "magic_fireball", "magic_fireball_explode", "magic_hit_to_water",
        "magic_hold", "magic_init", "magic_killed", "magic_thunderbolt_explode",
        "magic_thunderbolt_explode_bh", "magic_thunderbolt_explode_s", "magic_thunderbolt_init", "mg_fireball_boost_bh",
        "mg_fireball_curve", "mg_watershard_barrier", "mg_watershard_hit", "mg_watershard_init",
        "mg_watershard_shot", "mg_watershard_shot_prepare", "mgblackhole_appear", "mgblackhole_charge",
        "mgblackhole_end", "mgblackhole_init", "powerbomb_explode", "powerbomb_prepare",
        "reflect_circle", "whitearrow_appear", "whitearrow_arrow_float", "whitearrow_hit_mv",
        "whitearrow_hit_wall", "whitearrow_preparing", "whitearrow_shot_first",
    };
}
