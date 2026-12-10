using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CradleLoader;
using CradleLoader.Addons;
using CradleLoader.Addons.Authoring;
using CradleLoader.Addons.Definitions;
using CradleLoader.Addons.Runtime;
using CradleLoader.AI.Registration;
using CradleLoader.Localization;
using CradleLoader.Res.Pxls;
using CradleNoels.Localization;
using nel;
using PixelLiner;
using XX;

namespace CradleNoels.Room.Contents;

internal sealed class RoomCatalogEntry
{
    internal RoomCatalogEntry(string key, string name, RoomEntryKind kind)
    {
        Key = key;
        Name = string.IsNullOrWhiteSpace(name) || name == "???" ? key : name;
        Kind = kind;
    }

    public string Key { get; }
    public string Name { get; }
    internal RoomEntryKind Kind { get; }
    internal string AddonId { get; set; }
    internal NelItem Item { get; set; }
    internal Func<MImage> Icon { get; set; }
    internal PxlFrame IconFrame { get; set; }
    /// <summary>Overrides the default second line of the catalog (cost, tab, MP, ...).</summary>
    internal string DetailText { get; set; }
    internal NOD.BasicData Enemy { get; set; }
    internal CnpcDefinition Npc { get; set; }
    internal Func<PxlsCharacterHandle> Character { get; set; }

    public string Detail
    {
        get
        {
            if (DetailText != null) return DetailText;
            if (Kind is RoomEntryKind.Plugin or RoomEntryKind.Skill or RoomEntryKind.Magic) return "";
            if (Kind == RoomEntryKind.Equipment) return CradleNoelsText.cradlenoels_room_equipment;
            if (Kind == RoomEntryKind.Item) return CradleNoelsText.cradlenoels_room_item;
            int hp = Npc?.MaxHp ?? Enemy?.maxhp ?? -1;
            int mp = Npc?.MaxMp ?? Enemy?.maxmp ?? -1;
            return string.Join("    ", new[] { hp >= 0 ? $"HP {hp}" : null, mp >= 0 ? $"MP {mp}" : null }
                .Where(value => value != null));
        }
    }
}

internal static class RoomCatalog
{
    internal static IReadOnlyList<RoomCatalogEntry> Read(RoomCategory category)
    {
        var rows = new Dictionary<string, RoomCatalogEntry>(StringComparer.Ordinal);
        switch (category)
        {
            case RoomCategory.Enemies: ReadEnemies(rows); break;
            case RoomCategory.Weather:
                foreach (WeatherItem.WEATHER w in Enum.GetValues(typeof(WeatherItem.WEATHER)))
                {
                    if (w == WeatherItem.WEATHER.NORMAL || w == WeatherItem.WEATHER._MAX) continue;
                    string key = w.ToString();
                    rows[key] = new RoomCatalogEntry(key, TX.Get("Weather_" + key.ToLowerInvariant()), RoomEntryKind.Weather) { DetailText = "" };
                }
                break;
            case RoomCategory.Items: ReadItems(rows, false); break;
            case RoomCategory.Plugins: ReadItems(rows, true); break;
            case RoomCategory.Skills: ReadSkills(rows); break;
            case RoomCategory.Magic: ReadMagic(rows); break;
            default: throw new ArgumentOutOfRangeException(nameof(category));
        }
        return rows.Values.OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.Key, StringComparer.Ordinal).ToArray();
    }

    // Plugins are the vanilla enhancer items; they share the item tables with everything else.
    private static void ReadItems(Dictionary<string, RoomCatalogEntry> rows, bool plugins)
    {
        if (NelItem.preparedData())
        {
            foreach (var pair in NelItem.getWholeDictionary())
            {
                NelItem item = pair.Value;
                if (item == null || item.is_cache_item || item.key != pair.Key) continue;
                var kind = BattleKind(item);
                if (!kind.HasValue || (kind.Value == RoomEntryKind.Plugin) != plugins) continue;
                rows[item.key] = new RoomCatalogEntry(item.key, ItemName(item), kind.Value)
                    { Item = item, DetailText = plugins ? PluginDetail(item) : null };
            }
        }

        if (!CLAddonsAPI.IsReady) return;
        var catalog = CLAddonsAPI.Catalog;
        // The adapter's native keys differ from authoring IDs, in particular for chests and plugins.
        var adapter = typeof(CLAddonsAPI).Assembly.GetType("CradleLoader.Addons.Adapters.AliceItemCatalogAdapter");
        var nativeKey = adapter?.GetMethod("NativeKeyOfAddonId", BindingFlags.Static | BindingFlags.NonPublic);
        void Merge(string id, string title, RoomEntryKind? kind, Func<MImage> icon)
        {
            string key = nativeKey?.Invoke(null, new object[] { catalog, id }) as string ?? id;
            rows.TryGetValue(key, out var installed);
            var actualKind = installed?.Kind ?? kind;
            if (!actualKind.HasValue || (actualKind.Value == RoomEntryKind.Plugin) != plugins) return;
            string authoredName = LocalizedString.TryGetKey(title, out string titleKey)
                ? CLAPI.Localization.Get(titleKey)
                : title;
            string name = installed?.Name;
            if (!string.IsNullOrWhiteSpace(authoredName) && authoredName != id) name = authoredName;
            if (string.IsNullOrWhiteSpace(name) || name == key || name == titleKey) name = id;
            rows[key] = new RoomCatalogEntry(key, name, actualKind.Value)
                { Item = installed?.Item, Icon = icon, AddonId = id, DetailText = installed?.DetailText };
        }
        if (plugins)
        {
            foreach (var plugin in catalog.Plugins)
                Merge(plugin.Id, plugin.TitleKey, RoomEntryKind.Plugin, plugin.IconImage);
            return;
        }
        foreach (var registration in catalog.Items)
        {
            var item = registration.Item;
            if (item.Kind != AddonItemKind.Chest)
                Merge(item.Id, item.NameKey, BattleKind(item), item.IconImage);
        }
    }

    private static string PluginDetail(NelItem item)
    {
        try
        {
            var plugin = ENHA.Get(item);
            return plugin == null ? null : $"{CradleNoelsText.cradlenoels_room_cost} {plugin.cost}";
        }
        catch (Exception ex) { Plugin.Logger.LogDebug($"Plugin cost for {item.key}: {ex.Message}"); return null; }
    }

    // The vanilla skill menu lists these five tabs. Map, treasure map and difficulty skills have other
    // categories, and always-on skills have no switch, so neither belongs in an enable list.
    internal const SkillManager.SKILL_CTG SkillTabs = SkillManager.SKILL_CTG.PUNCH | SkillManager.SKILL_CTG.MAGIC
        | SkillManager.SKILL_CTG.GUARD | SkillManager.SKILL_CTG.HP | SkillManager.SKILL_CTG.MP;

    private static void ReadSkills(Dictionary<string, RoomCatalogEntry> rows)
    {
        var skills = SkillManager.getSkillDictionary();
        if (skills == null) return;
        var tabs = UiSkillManageBox.getTabKeys();
        var items = NelItem.preparedData() ? NelItem.getWholeDictionary() : null;
        foreach (var pair in skills)
        {
            var skill = pair.Value;
            if (skill == null || skill.always_enable || (skill.category & SkillTabs) == 0) continue;
            string name = null, tab = null;
            try
            {
                name = skill.title;
                for (int i = 0; i < tabs.Length; i++)
                    if (((int)skill.category & (1 << i)) != 0) { tab = tabs[i]; break; }
            }
            catch (Exception ex) { Plugin.Logger.LogDebug($"Skill name for {skill.key}: {ex.Message}"); }
            NelItem book = null;
            items?.TryGetValue(SkillManager.skillbook_item_header + skill.key, out book);
            rows[skill.key] = new RoomCatalogEntry(skill.key, name, RoomEntryKind.Skill) { Item = book, DetailText = tab };
        }

        if (!CLAddonsAPI.IsReady) return;
        var catalog = CLAddonsAPI.Catalog;
        var adapter = typeof(CLAddonsAPI).Assembly.GetType("CradleLoader.Addons.Adapters.AliceItemCatalogAdapter");
        var nativeKey = adapter?.GetMethod("NativeKeyOfAddonId", BindingFlags.Static | BindingFlags.NonPublic);
        foreach (var skill in catalog.Skills)
        {
            // Native skill keys carry the book header in front of the adapter key.
            string book = nativeKey?.Invoke(null, new object[] { catalog, skill.Id }) as string;
            if (book == null || !book.StartsWith(SkillManager.skillbook_item_header, StringComparison.Ordinal)) continue;
            string key = book.Substring(SkillManager.skillbook_item_header.Length);
            if (!rows.TryGetValue(key, out var native)) continue;
            string title = LocalizedString.TryGetKey(skill.TitleKey, out string titleKey)
                ? CLAPI.Localization.Get(titleKey) : skill.TitleKey;
            rows[key] = new RoomCatalogEntry(key, string.IsNullOrWhiteSpace(title) ? native.Name : title, RoomEntryKind.Skill)
                { Item = native.Item, DetailText = native.DetailText, Icon = skill.IconImage, AddonId = skill.Id };
        }
    }

    private static void ReadMagic(Dictionary<string, RoomCatalogEntry> rows)
    {
        // The kind table is filled lazily, and holds enemy and skill moves too.
        var kinds = MKind.getAllKindObject();
        if (kinds == null)
        {
            try { MKind.reloadKindDataScript(); }
            catch (Exception ex) { Plugin.Logger.LogDebug("Magic kinds: " + ex.Message); }
            kinds = MKind.getAllKindObject();
        }
        if (kinds == null) return;
        foreach (var pair in kinds)
        {
            var kind = pair.Value;
            // Learnable magic has a menu title; the rest of the table never reaches the magic menu.
            if (kind == null || TX.getTX("Mag_title_" + kind.kind.ToString().ToLower()) == null) continue;
            string key = FEnum<MGKIND>.ToStr(kind.kind);
            if (string.IsNullOrEmpty(key)) key = kind.kind.ToString();
            rows[key] = new RoomCatalogEntry(key, MKind.getLocalizedName(kind.kind), RoomEntryKind.Magic)
            {
                IconFrame = kind.PFSmallIcon,
                DetailText = kind.reduce_mp > 0 ? $"MP {kind.reduce_mp}" : null
            };
        }
    }

    private static string ItemName(NelItem item)
    {
        string baseName = null;
        try
        {
            // The title menu can open before the inventory has populated the item name cache.
            baseName = item.fineNameLocalized();
            string name = item.getLocalizedName(0);
            if (!string.IsNullOrWhiteSpace(name) && name != item.key && name != "???") return name;
        }
        catch (Exception ex) { Plugin.Logger.LogDebug($"Catalog name for {item.key}: {ex.Message}"); }
        return baseName;
    }

    private static RoomEntryKind? BattleKind(NelItem item)
    {
        if (item.is_gz_tool || item.is_reelmbox || item.is_recipe || item.is_barunder_spconfig || item.is_skillbook)
            return null;

        const NelItem.CATEG grenadeAttachment = NelItem.CATEG.BOMB | NelItem.CATEG.ENHANCER;
        if (item.is_enhancer) return RoomEntryKind.Plugin;
        if (item.is_cane || (item.category & grenadeAttachment) == grenadeAttachment)
            return RoomEntryKind.Equipment;

        // These affect mana capacity, staff switching, grenade storage or visibility in dark arenas.
        if (item.key is NelItem.enhancer_slot_key or "oc_slot" or ItemHid.empty_cane_holder_key
            or ItemHid.empty_bomb_holder_key or NelItem.lanthanum_key)
            return RoomEntryKind.Equipment;

        if (item.is_food)
        {
            var recipe = item.RecipeInfo?.DishInfo?.Rcp;
            return recipe != null && (recipe.is_water || recipe.edible_in_battle) ? RoomEntryKind.Item : null;
        }

        // Use the effect flags even for materials: some fruit and liquids also heal or inflict status.
        if (item.useable || item.juicebomb || item.key is NelItem.scapecat_key or NelItem.empty_bottle_key)
            return RoomEntryKind.Item;

        return null;
    }

    private static RoomEntryKind? BattleKind(ItemDefinition item) => item.Kind switch
    {
        AddonItemKind.Staff => RoomEntryKind.Equipment,
        AddonItemKind.Grenade => RoomEntryKind.Item,
        AddonItemKind.Food when item.Food != null && (item.Food.Drink || item.Food.EdibleInBattle) => RoomEntryKind.Item,
        AddonItemKind.Item when item.UseEffect != null || typeof(IItemBehavior).IsAssignableFrom(item.BehaviorType) => RoomEntryKind.Item,
        _ => null,
    };

    private static string EnemyName(string key, ENEMYID id)
    {
        // A variant can have its own name or share a parent record's name.
        while (true)
        {
            var name = CLAPI.Localization.Get("Enemy_" + key);
            if (!string.IsNullOrWhiteSpace(name) && name != "???") return name;
            int suffix = key.LastIndexOf('_');
            if (suffix <= 0) return NDAT.getEnemyName(id);
            key = key.Substring(0, suffix);
        }
    }

    private static bool HasBossKey(string key)
    {
        // Native boss parts share the BOSS_ prefix; mod IDs can namespace the same local key.
        int start = Math.Max(key.LastIndexOf(':'), Math.Max(key.LastIndexOf('.'), key.LastIndexOf('/'))) + 1;
        return key.AsSpan(start).StartsWith("BOSS_".AsSpan(), StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsBoss(string key, Type enemyType) =>
        typeof(NelEnemyBoss).IsAssignableFrom(enemyType) || HasBossKey(key) ||
        enemyType == typeof(NelNNusiCage) || enemyType == typeof(NelNNusiTentacle);

    private static void ReadEnemies(Dictionary<string, RoomCatalogEntry> rows)
    {
        var basic = NOD.getBasicDataObject();
        foreach (ENEMYID id in Enum.GetValues(typeof(ENEMYID)))
        {
            if (id == ENEMYID._OVERDRIVE_FLAG || id == ENEMYID._GOLEMTOY_KIND) continue;
            string key = NDAT.ToStr(id);
            if (rows.ContainsKey(key)) continue;
            var enemy = NDAT.getTypeAndId(key);
            if (!enemy.valid || IsBoss(key, enemy.EnemyType)) continue;
            NOD.BasicData data = null;
            basic?.TryGetValue(key, out data);
            rows[key] = new RoomCatalogEntry(key, EnemyName(key, id), RoomEntryKind.Enemy) { Enemy = data };
        }
        // Like the field guide, also inspect enemy records admitted by modded enemy factories.
        if (basic != null)
        {
            foreach (var pair in basic)
            {
                if (rows.ContainsKey(pair.Key)) continue;
                var enemy = NDAT.getTypeAndId(pair.Key);
                if (!enemy.valid || IsBoss(pair.Key, enemy.EnemyType)) continue;
                var name = EnemyName(pair.Key, (ENEMYID)enemy.id);
                rows[pair.Key] = new RoomCatalogEntry(pair.Key, name, RoomEntryKind.Enemy) { Enemy = pair.Value };
            }
        }
        foreach (var ext in CLAPI.Enums.For<ENEMYID>().Extensions)
        {
            NOD.BasicData data = null;
            if (IsBoss(ext.Name, NDAT.getTypeAndId(ext.Name).EnemyType) || HasBossKey(ext.Key)) continue;
            basic?.TryGetValue(ext.Name, out data);
            var name = CLAPI.Localization.Get("Enemy_" + ext.Name);
            if (name == null && ext.Key != ext.Name) name = CLAPI.Localization.Get("Enemy_" + ext.Key);
            if (name == null)
                name = rows.TryGetValue(ext.Name, out var existing) ? existing.Name : EnemyName(ext.Name, ext.Value);
            rows[ext.Name] = new RoomCatalogEntry(ext.Name, name, RoomEntryKind.Enemy) { Enemy = data, AddonId = ext.Key };
        }

        // CradleLoader 1.0.1 exposes CNPC authoring publicly but keeps its live registry internal.
        var registry = typeof(CnpcDefinition).Assembly.GetType("CradleLoader.AI.CnpcRegistry");
        var table = registry?.GetField("Definitions", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null);
        if (!(table?.GetType().GetProperty("Snapshot")?.GetValue(table) is IDictionary snapshot)) return;
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        foreach (var submission in snapshot.Values)
        {
            var type = submission.GetType();
            if (!(type.GetProperty("Definition", fields)?.GetValue(submission) is CnpcDefinition npc)) continue;
            if (npc.HitType != CnpcHitType.Enemy && !string.Equals(npc.Faction, "enemy", StringComparison.OrdinalIgnoreCase)) continue;
            if (HasBossKey(npc.Id)) continue;
            var resource = type.GetProperty("Resource", fields)?.GetValue(submission) as Func<PxlsCharacterHandle>;
            var name = CLAPI.Localization.Get("Enemy_" + npc.Id) ?? npc.Id;
            rows["cnpc:" + npc.Id] = new RoomCatalogEntry("cnpc:" + npc.Id, name, RoomEntryKind.Enemy) { Npc = npc, Character = resource };
        }
    }
}
