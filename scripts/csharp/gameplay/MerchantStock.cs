using System;
using System.Collections.Generic;
using System.Linq;

namespace ShanhaiSpiritsSurvivors;

/// <summary>商人的货：每昼 4 件（一次天黑→天亮循环刷新）。包含回血 / 局外永久成长 / 普通灵兽 / 聚魂囊。</summary>
public enum ShopGoodKind { HealNow, PermanentHp, PermanentAttack, PermanentSpeed, PermanentSpirit, SoulBag, CompanionPet }

public readonly record struct ShopGood(string Id, string Name, string NameEn, int Price, ShopGoodKind Kind, int Amount, string Desc, string DescEn, string CompanionId = "");

/// <summary>每昼四货货单：按局内昼次键（run-{seed}-day-{day}）固定种子选 4 件（不重样、同昼固定、度过黑夜天亮后轮换）。</summary>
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

    /// <summary>当昼 4 件货：同一昼次键固定、经历黑夜→天亮进入下一昼后轮换。</summary>
    public static IReadOnlyList<ShopGood> ForDate(string dateKey)
    {
        int n = All.Count;
        int stock = Math.Min(GameDefs.MerchantDailyStock, n);
        var indices = ShuffleIndices(n, StableHash(dateKey));
        // 若是相邻两昼万一洗出完全相同的前 4 件，顺移一位保证每次天黑天亮货单必换新
        if (TryPreviousCycleKey(dateKey, out string prevKey))
        {
            var prev = ShuffleIndices(n, StableHash(prevKey));
            bool same = true;
            for (int i = 0; i < stock; i++)
                if (indices[i] != prev[i]) { same = false; break; }
            if (same && n > stock)
            {
                int first = indices[0];
                Array.Copy(indices, 1, indices, 0, n - 1);
                indices[n - 1] = first;
            }
        }
        return indices.Take(stock).Select(idx => All[idx]).ToArray();
    }

    private static int[] ShuffleIndices(int n, int seed)
    {
        var arr = Enumerable.Range(0, n).ToArray();
        var rng = new Random(seed);
        for (int i = n - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (arr[i], arr[j]) = (arr[j], arr[i]);
        }
        return arr;
    }

    private static bool TryPreviousCycleKey(string key, out string prevKey)
    {
        prevKey = "";
        const string marker = "-day-";
        int pos = key.LastIndexOf(marker, StringComparison.Ordinal);
        if (pos < 0) return false;
        if (!int.TryParse(key[(pos + marker.Length)..], out int day) || day <= 1) return false;
        prevKey = key[..(pos + marker.Length)] + (day - 1);
        return true;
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

/// <summary>当昼商城限购状态（随局内昼次键切换自动清空，不再挂钩现实日历日期）。</summary>
public sealed class MerchantDailyState
{
    public string DateKey { get; set; } = "";
    public Dictionary<string, int> Bought { get; set; } = new();
}

public static class MerchantDay
{
    /// <summary>构造局内第 dayIndex 昼（1 起，每度过一次黑夜迎来天亮 +1）的货单键。</summary>
    public static string CycleKey(int runSeed, int dayIndex) => $"run-{runSeed}-day-{Math.Max(1, dayIndex)}";

    /// <summary>当前局内第几昼（无 GameRoot 单场景测试时兜底第 1 昼）。</summary>
    public static int CurrentDayNumber() => GameRoot.Instance?.CurrentDay ?? 1;

    /// <summary>当前局内昼次键（不再读取系统现实时间，而是跟本局天黑→天亮轮次走）。</summary>
    public static string TodayKey()
        => GameRoot.Instance != null ? GameRoot.Instance.CurrentMerchantDayKey : CycleKey(0, 1);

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
