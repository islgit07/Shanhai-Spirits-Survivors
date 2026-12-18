using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>灵兽稀有度（FATE-001 v0.0021）：N → R → SR → SSR，两只同名同稀有度合成一只高一档。</summary>
public enum BeastRarity
{
    N = 0,
    R = 1,
    SR = 2,
    SSR = 3,
}

/// <summary>
/// 灵兽特殊技能（内容全部由用户给出，2026-12-19）：
/// 吞噬（饕餮）= 它打死的怪给主角回血；迷雾（烛龙）= 周期性让附近怪丢失目标；颠倒（穷奇）= 命中概率让怪倒戈。
/// R 起生效，稀有度越高越强。None = 现有占位近战（A~F）。
/// </summary>
public enum BeastSpecial
{
    None = 0,
    Devour = 1,
    Mist = 2,
    Charm = 3,
}

/// <summary>一只灵兽的定义（名字 + 特殊技能；数值按稀有度查 GameDefs.BeastStats）。</summary>
public sealed class BeastDef
{
    public string Id { get; }
    public string ZhName { get; }
    public string EnName { get; }
    public BeastSpecial Special { get; }

    public BeastDef(string id, string zhName, string enName, BeastSpecial special)
    {
        Id = id;
        ZhName = zhName;
        EnName = enName;
        Special = special;
    }

    public string Name => Localization.IsEnglish ? EnName : ZhName;
}

/// <summary>
/// @trace FATE-001 灵兽名单：三只本命灵兽 + 六只 N 档占位近战。
/// 三本命的身份色仍取定义卡（resources/spirits/），占位沿用色板。
/// </summary>
public static class BeastCatalog
{
    public static readonly BeastDef Fate1 = new("taotie", "饕餮", "Taotie", BeastSpecial.Devour);
    public static readonly BeastDef Fate2 = new("zhulong", "烛龙", "Zhulong", BeastSpecial.Mist);
    public static readonly BeastDef Fate3 = new("qiongqi", "穷奇", "Qiongqi", BeastSpecial.Charm);

    public static readonly IReadOnlyList<BeastDef> All = new List<BeastDef>
    {
        Fate1, Fate2, Fate3,
        new("A", "灵兽·甲", "Beast A", BeastSpecial.None),
        new("B", "灵兽·乙", "Beast B", BeastSpecial.None),
        new("C", "灵兽·丙", "Beast C", BeastSpecial.None),
        new("D", "灵兽·丁", "Beast D", BeastSpecial.None),
        new("E", "灵兽·戊", "Beast E", BeastSpecial.None),
        new("F", "灵兽·己", "Beast F", BeastSpecial.None),
    };

    private static readonly string[] PlaceholderIds = { "A", "B", "C", "D", "E", "F" };

    private static readonly Color[] PlaceholderTints =
    {
        new(0.98f, 0.72f, 0.35f),
        new(0.55f, 0.85f, 0.70f),
        new(0.78f, 0.62f, 0.95f),
        new(0.95f, 0.55f, 0.55f),
        new(0.55f, 0.78f, 0.95f),
        new(0.92f, 0.90f, 0.55f),
    };

    public static BeastDef? Find(string id) => id == null ? null : All.FirstOrDefault(d => d.Id == id);

    public static bool Contains(string id) => Find(id) != null;

    public static string NameOf(string id) => Find(id)?.Name ?? id;

    public static string RarityName(BeastRarity rarity) => rarity switch
    {
        BeastRarity.N => "N",
        BeastRarity.R => "R",
        BeastRarity.SR => "SR",
        _ => "SSR",
    };

    /// <summary>身份色：三本命取定义卡 Tint（与选卡页一致），占位取色板。</summary>
    public static Color TintOf(string id)
    {
        SpiritDef? def = SpiritCatalog.Find(id);
        if (def != null) return def.Tint;
        int idx = Array.IndexOf(PlaceholderIds, id);
        return PlaceholderTints[(idx >= 0 ? idx : 0) % PlaceholderTints.Length];
    }
}
