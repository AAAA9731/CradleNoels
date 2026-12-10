using System;
using System.Collections.Generic;
using System.Linq;
using m2d;
using nel;
using XX;

namespace CradleNoels.Battle;

/// <summary>
/// Gives the local player what the room allows: the starting items and nothing else, and every skill, magic and plugin that was
/// not switched off. The menu cannot change skills, magic or plugins during a match, so what is set here lasts for all of it.
/// </summary>
internal static class MatchLoadout
{
    private const int MaxCount = 999;

    internal static void Apply(RoomMatchSettings settings, PRNoel local)
    {
        if (M2DBase.Instance is not NelM2DBase game) return;
        Step("items", () => GiveItems(game, settings));
        // Magic before skills: owning burst magic also teaches the burst skill, which the room may have switched off.
        Step("magic", () => SetMagic(settings, local));
        Step("skills", () => SetSkills(settings));
        Step("plugins", () => SetPlugins(game, settings));
        Step("stats", () =>
        {
            local.Skill.resetSkillConnection(false, true, true);
            local.cureHp(local.maxhp);
            local.cureMp(local.maxmp);
        });
        Step("state", () => ApplyStartState(settings, local));
    }

    // The room's starting state, the same for everyone. Cracks go first, so the HP and MP are set against the gauge they end with.
    private static void ApplyStartState(RoomMatchSettings settings, PRNoel local)
    {
        var gauge = local.GaugeBrk;
        gauge.reset();
        gauge.no_sound = true;
        for (int i = 0; i < settings.StartCrack; i++) gauge.gageDamage(no_effect: true);
        gauge.no_sound = false;
        local.debugSetHp(Math.Max(1, local.maxhp * settings.StartHp / 100));
        local.debugSetMp(local.maxmp * settings.StartMp / 100);
    }

    private static void GiveItems(NelM2DBase game, RoomMatchSettings settings)
    {
        // A new game starts with an empty bottle and some herbs; a match starts with only what the room gives.
        var inventory = game.IMNG.getInventory();
        RemoveSupplies(inventory);
        RemoveSupplies(game.IMNG.getHouseInventory());

        var wanted = new List<(NelItem item, int count)>();
        foreach (var entry in settings.Loadout)
        {
            var item = NelItem.GetById(entry.Key, true);
            if (item == null) Plugin.Logger.LogWarning("Match loadout: this game has no item " + entry.Key);
            else wanted.Add((item, Math.Min(entry.Quantity, MaxCount)));
        }

        // One serving of a liquid is one full bottle of it, and brings that bottle along. The inventory grows when the room
        // gives more than it has rows for.
        int bottles = wanted.Where(w => w.item.is_water).Sum(w => w.count);
        int rows = inventory.getVisibleRowCount() + bottles + wanted.Where(w => !w.item.is_water)
            .Sum(w => (w.count - 1) / Math.Max(1, inventory.getItemStockable(w.item)) + 1);
        if (rows > inventory.row_max) inventory.increaseCapacity(rows - inventory.row_max);

        // Liquids are poured before the room's own items are added, so bottles the room lists by themselves stay empty.
        if (bottles > 0) Give(game, NelItem.Bottle, bottles);
        foreach (var (item, count) in wanted.OrderByDescending(w => w.item.is_water))
            Give(game, item, item.is_water ? count * Math.Max(1, item.stock) : count);
        Plugin.Logger.LogInfo($"Match loadout: {wanted.Count} item kinds, {bottles} bottles of liquid.");
    }

    private static void Give(NelM2DBase game, NelItem item, int count)
    {
        // A liquid only goes into a bottle already there when it is allowed to take one.
        int got = game.IMNG.getItem(item, count, 0, false, can_add_bottled_row: true);
        if (got < count) Plugin.Logger.LogWarning($"Match loadout: only {got} of {count} {item.key} fit in the inventory.");
    }

    // The default staff stays: it is the player's equipment, not one of the starting supplies.
    private static void RemoveSupplies(ItemStorage storage)
    {
        // Liquids first, so that their bottles are empty by the time those go.
        var supplies = storage.ARow.Select(row => row.Data).Where(item => !item.is_cane).Distinct()
            .OrderByDescending(item => item.is_water).ToList();
        foreach (var item in supplies)
        {
            for (int grade = 0; grade < 5; grade++)
            {
                int count = storage.getCount(item, grade);
                if (count > 0) storage.Reduce(item, count, grade);
            }
        }
    }

    private static void SetMagic(RoomMatchSettings settings, PRNoel local)
    {
        var off = new HashSet<string>(settings.DisabledMagic.Select(entry => entry.Key));
        var selector = local.Skill.MagicSel;
        int owned = 0;
        foreach (var row in RoomCatalog.Read(RoomCategory.Magic))
        {
            if (!FEnum<MGKIND>.TryParse(row.Key, out var kind)) continue;
            // A switched off magic is forgotten (a negative grade does that); a new game already knows the first one.
            if (off.Contains(row.Key)) selector.setObtainFlag(kind, -1);
            else
            {
                if (!selector.isObtained(kind)) selector.setObtainFlag(kind);
                owned++;
            }
            // Refreshed each time: the next magic looks for a free place among the ones already there.
            selector.fineCurrentSelection();
        }
        Plugin.Logger.LogInfo($"Match loadout: {owned} magic, {off.Count} switched off.");
    }

    private static void SetSkills(RoomMatchSettings settings)
    {
        var off = new HashSet<string>(settings.DisabledSkills.Select(entry => entry.Key));
        int enabled = 0;
        foreach (var pair in SkillManager.getSkillDictionary())
        {
            var skill = pair.Value;
            if ((skill.category & RoomCatalog.SkillTabs) == 0) continue;
            if (off.Contains(skill.key)) skill.enabled = false;
            else
            {
                skill.Obtain();
                skill.enabled = true;
                enabled++;
            }
        }
        Plugin.Logger.LogInfo($"Match loadout: {enabled} skills, {off.Count} switched off.");
    }

    // A plugin works when the player owns it, it is marked as fitted, and there are enough slots for all fitted ones.
    private static void SetPlugins(NelM2DBase game, RoomMatchSettings settings)
    {
        var off = new HashSet<string>(settings.DisabledPlugins.Select(entry => entry.Key));
        var allowed = RoomCatalog.Read(RoomCategory.Plugins).Where(row => !off.Contains(row.Key))
            .Select(row => NelItem.GetById(row.Key, true)).Where(item => item != null && ENHA.Get(item) != null).ToList();
        var precious = game.IMNG.getInventoryPrecious();
        var enhancers = game.IMNG.getInventoryEnhancer();
        var slot = NelItem.GetById(NelItem.enhancer_slot_key);
        int missing = allowed.Sum(item => ENHA.Get(item).cost) - precious.getCount(slot);
        if (missing > 0) game.IMNG.getItem(slot, missing, 0, false);
        // The rules can change between two simulated battles: what is off now may still be fitted from before.
        foreach (var info in off.Select(key => NelItem.GetById(key, true)).Where(item => item != null).Select(enhancers.getInfo))
            info?.changeGradeForPrecious(info.top_grade & 1);
        foreach (var item in allowed)
        {
            if (enhancers.getCount(item) == 0) game.IMNG.getItem(item, 1, 0, false);
            // Grade bit 2 of an enhancer means it is fitted.
            enhancers.getInfo(item)?.changeGradeForPrecious(2);
        }
        ENHA.fineEnhancerStorage(precious, enhancers);
        Plugin.Logger.LogInfo($"Match loadout: {allowed.Count} plugins, {off.Count} switched off.");
    }

    private static void Step(string what, Action action)
    {
        try { action(); }
        catch (Exception ex) { Plugin.Logger.LogWarning($"Match loadout, {what}: {ex}"); }
    }
}
