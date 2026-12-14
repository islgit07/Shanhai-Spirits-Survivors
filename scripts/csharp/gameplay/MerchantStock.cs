using System;
using System.Collections.Generic;
using System.Linq;

namespace ShanhaiSpiritsSurvivors;

/// <summary>商人的货：今日 4 件。本版只做基础可生效货品（回血 / 局外成长 / 买普通灵兽 / 魂袋），以后可扩展。</summary>
public enum ShopGoodKind { HealNow, PermanentHp, PermanentAttack, PermanentSpeed, PermanentSpirit, SoulBag, CompanionPet }

public readonly record struct ShopGood(string Id, string Name, string NameEn, int Price, ShopGoodKind Kind, int Amount, string Desc, string DescEn, string CompanionId = "");

/// <summary>每日四货货单：按本地日期字符串固定种子选 4 件（不重样、同日固定、次日轮换）。</summary>
public static class MerchantCatalog
{
    public static readonly IReadOnlyList<ShopGood> All = new[]
    {
        new ShopGood("heal_2", "灵露", "Spirit Dew", 25, ShopGoodKind.HealNow, 2, "立即回复 2 点生命", "Restore 2 HP now"),
        new ShopGood("heal_full", "回春散", "Spring Powder", 45, ShopGoodKind.HealNow, 99, "立即回满生命", "Restore all HP now"),
        new ShopGood("perm_hp", "护心符", "Heart Charm", 80, ShopGoodKind.PermanentHp, 1, "以后每局生命上限 +1", "+1 max HP in future runs"),
        new ShopGood("perm_atk", "锐灵石", "Sharp Spirit Stone", 90, ShopGoodKind.PermanentAttack, 1, "以后随从伤害 +1", "+1 spirit damage in future runs"),
        new ShopGood("perm_speed", "疾风铃", "Gale Bell", 90, ShopGoodKind.PermanentSpeed, 1, "以后每局移动速度 +5%", "+5% move speed in future runs"),
        new ShopGood("perm_spirit", "灵契", "Spirit Pact", 75, ShopGoodKind.PermanentSpirit, 1, "以后随从初始血量 +2", "+2 spirit starting HP in future runs"),
        new ShopGood("soul_bag", "聚魂囊", "Soul Pouch", 30, ShopGoodKind.SoulBag, 1, "本局获得额外 1 枚魂魄", "Gain 1 extra soul this run"),
        new ShopGood("heal_1", "清心丹", "Clear Mind Pill", 15, ShopGoodKind.HealNow, 1, "立即回复 1 点生命", "Restore 1 HP now"),
        new ShopGood("pet_a", "灵兽·甲", "Beast A", 60, ShopGoodKind.CompanionPet, 1, "普通灵兽加入队伍", "A normal spirit joins your team", "A"),
        new ShopGood("pet_b", "灵兽·乙", "Beast B", 75, ShopGoodKind.CompanionPet, 1, "普通灵兽加入队伍", "A normal spirit joins your team", "B"),
        new ShopGood("pet_c", "灵兽·丙", "Beast C", 90, ShopGoodKind.CompanionPet, 1, "普通灵兽加入队伍", "A normal spirit joins your team", "C"),
    };

    public static ShopGood Find(string id) => All.FirstOrDefault(g => g.Id == id);

    /// <summary>当天 4 件货：同一日期固定、不同日期轮换（日期做种子洗牌）。</summary>
    public static IReadOnlyList<ShopGood> ForDate(string dateKey)
    {
        var rng = new Random(StableHash(dateKey));
        return All.OrderBy(_ => rng.Next()).Take(GameDefs.MerchantDailyStock).ToArray();
    }

    private static int StableHash(string s)
    {
        unchecked
        {
            int h = 23;
            foreach (char c in s) h = h * 31 + c;
            return h & 0x7FFFFFFF;
        }
    }
}

/// <summary>今日商城状态（持久化在 SaveData.Merchant；跨天自动换新货）。</summary>
public sealed class MerchantDailyState
{
    public string DateKey { get; set; } = "";
    public Dictionary<string, int> Bought { get; set; } = new();
}

public static class MerchantDay
{
    public static string TodayKey() => DateTime.Now.ToString("yyyy-MM-dd");

    public static MerchantDailyState EnsureToday(SaveData data, string? dateKey = null)
    {
        string key = dateKey ?? TodayKey();
        data.Merchant ??= new MerchantDailyState();
        if (data.Merchant.DateKey != key)
        {
            data.Merchant.DateKey = key;
            data.Merchant.Bought = new Dictionary<string, int>();
        }
        if (data.Merchant.Bought == null) data.Merchant.Bought = new Dictionary<string, int>();
        return data.Merchant;
    }

    public static bool IsSoldOut(SaveData data, ShopGood good, string? dateKey = null)
    {
        MerchantDailyState day = EnsureToday(data, dateKey);
        return day.Bought.TryGetValue(good.Id, out int n) && n >= GameDefs.MerchantDailyStockPerItem;
    }

    public static int BoughtCount(SaveData data, ShopGood good, string? dateKey = null)
    {
        MerchantDailyState day = EnsureToday(data, dateKey);
        return day.Bought.TryGetValue(good.Id, out int n) ? n : 0;
    }
}
