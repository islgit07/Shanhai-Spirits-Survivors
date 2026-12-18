using System;
using System.Collections.Generic;

namespace ShanhaiSpiritsSurvivors;

/// <summary>主角技能种类（用户给出，2026-12-19）：饕餮=吸血、烛龙=隐形、穷奇=吸收。</summary>
public enum FatePower
{
    Lifesteal = 0,
    Invisible = 1,
    Recruit = 2,
}

/// <summary>本命树节点（从下往上：解锁 → 左右两支各两层 → 顶层合流）。顺序即树形。</summary>
public enum FateNodeId
{
    Unlock = 0,
    Power1 = 1,
    Haste1 = 2,
    Power2 = 3,
    Haste2 = 4,
    Ultimate = 5,
}

public sealed class FateNodeDef
{
    public FateNodeId Id { get; }
    public int Cost { get; }
    /// <summary>前置节点；null = 根节点（Unlock）。</summary>
    public FateNodeId? Requires { get; }
    /// <summary>合流节点：Requires 与 AltRequires 任一已学即可。</summary>
    public FateNodeId? AltRequires { get; }

    public FateNodeDef(FateNodeId id, int cost, FateNodeId? requires, FateNodeId? altRequires = null)
    {
        Id = id;
        Cost = cost;
        Requires = requires;
        AltRequires = altRequires;
    }
}

/// <summary>
/// @trace FATE-001 本命技能树（主角技能，局内从零开始、每局重置）。
/// 技能点 = 局内主角等级（每升 1 级 +1 点）；点数够、且下面一格已学才能往上点。
/// 全树 6 格：Unlock(1) → Power1 / Haste1(各 2) → Power2 / Haste2(各 3) → Ultimate(4，两条支线任一条到顶即可)。
/// Power 支 = 效果更强（持续 ×1.4 / 穷奇为收服单位更耐打），Haste 支 = 冷却 ×0.8，顶层大强化。
/// </summary>
public static class FateTree
{
    public const int NodeCount = 6;

    public static readonly IReadOnlyList<FateNodeDef> Nodes = new List<FateNodeDef>
    {
        new(FateNodeId.Unlock, 1, null),
        new(FateNodeId.Power1, 2, FateNodeId.Unlock),
        new(FateNodeId.Haste1, 2, FateNodeId.Unlock),
        new(FateNodeId.Power2, 3, FateNodeId.Power1),
        new(FateNodeId.Haste2, 3, FateNodeId.Haste1),
        new(FateNodeId.Ultimate, 4, FateNodeId.Power2, FateNodeId.Haste2),
    };

    public static FateNodeDef Node(FateNodeId id) => Nodes[(int)id];

    public static FatePower PowerOf(string spiritId) => spiritId switch
    {
        "zhulong" => FatePower.Invisible,
        "qiongqi" => FatePower.Recruit,
        _ => FatePower.Lifesteal,
    };

    /// <summary>前置是否满足：根节点恒可；其余看下面一格（合流节点两格任一）。</summary>
    public static bool PrereqMet(FateNodeId id, IReadOnlyList<bool> learned)
    {
        FateNodeDef def = Node(id);
        if (def.Requires == null) return true;
        if (learned[(int)def.Requires.Value]) return true;
        return def.AltRequires != null && learned[(int)def.AltRequires.Value];
    }

    /// <summary>技能点是否够。</summary>
    public static bool Affordable(FateNodeId id, int points) => points >= Node(id).Cost;

    /// <summary>效果支学了几格（0~2）。</summary>
    public static int PowerTier(IReadOnlyList<bool> learned) =>
        (learned[(int)FateNodeId.Power1] ? 1 : 0) + (learned[(int)FateNodeId.Power2] ? 1 : 0);

    /// <summary>冷却支学了几格（0~2）。</summary>
    public static int HasteTier(IReadOnlyList<bool> learned) =>
        (learned[(int)FateNodeId.Haste1] ? 1 : 0) + (learned[(int)FateNodeId.Haste2] ? 1 : 0);

    /// <summary>当前技能是否已解锁（学了 Unlock）。</summary>
    public static bool Unlocked(IReadOnlyList<bool> learned) => learned[(int)FateNodeId.Unlock];

    /// <summary>合流大强化是否已学。</summary>
    public static bool HasUltimate(IReadOnlyList<bool> learned) => learned[(int)FateNodeId.Ultimate];
}
