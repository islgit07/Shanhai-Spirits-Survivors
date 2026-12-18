using System;
using System.Collections.Generic;
using System.Linq;

namespace ShanhaiSpiritsSurvivors;

/// <summary>@trace RUN-ROSTER / FATE-001 单条当局灵兽记录（灵兽线 = 稀有度数值升级，局内临时）。</summary>
public sealed class RunCompanion
{
    private static int _nextKey;

    /// <summary>实体槽位键：合成后同一格实体不重建（打断跟随手感）。</summary>
    public int Key { get; } = ++_nextKey;
    public string Id { get; }
    public BeastRarity Rarity { get; set; } = BeastRarity.N;
    /// <summary>是否为开局选的本命（占 6 格中的一格，固定排第一）。</summary>
    public bool IsFate { get; }
    /// <summary>特殊技能是否已生效（R 起；仅三本命有）。</summary>
    public BeastSpecial Special => (int)Rarity >= GameDefs.BeastSpecialMinRarity
                                   ? BeastCatalog.Find(Id)?.Special ?? BeastSpecial.None
                                   : BeastSpecial.None;

    public string DisplayName => BeastCatalog.NameOf(Id);

    public RunCompanion(string id, bool isFate = false)
    {
        Id = id;
        IsFate = isFate;
    }
}

/// <summary>
/// @trace RUN-ROSTER 局内灵兽队伍（FATE-001 v0.0021 重做）。
/// 纯 C# 对象，由 GameRoot 持有：当局临时、退出即清、绝不写存档。
/// 队伍最多 6 格，本命占第一格；领取一张卡 = 一只 N 档灵兽：
///   · 队里有同名 N 档 → 两只合一，升为 R；升完若又有同名同档 → 连锁继续合（R+R→SR→SSR）；
///   · 没有可合的 → 入队占一格（满了则领取失败）；
///   · 本命同样可以合（再抽到同名就给本命升稀有度）。
/// </summary>
public sealed class RunRoster
{
    public const int MaxSlots = 6;
    public static readonly string[] CandidateIds = { "taotie", "zhulong", "qiongqi", "A", "B", "C", "D", "E", "F" };

    private readonly List<RunCompanion> _members = new();

    public IReadOnlyList<RunCompanion> Members => _members;
    public int Count => _members.Count;
    /// <summary>本局本命 Id（开局选定，本局不能换；空 = 没有本命）。</summary>
    public string FateId { get; private set; } = "";

    public static string NameOf(string id) => BeastCatalog.NameOf(id);

    /// <summary>开局：清空队伍，本命以 N 档占第一格。</summary>
    public void SetFate(string id)
    {
        Clear();
        FateId = id;
        if (BeastCatalog.Contains(id)) _members.Add(new RunCompanion(id, true));
    }

    public void Clear() => _members.Clear();

    public bool Has(string id) => _members.Any(m => m.Id == id);

    /// <summary>该名字的最高稀有度（没有 = -1）。</summary>
    public int RarityOf(string id)
    {
        int best = -1;
        foreach (RunCompanion m in _members)
            if (m.Id == id && (int)m.Rarity > best) best = (int)m.Rarity;
        return best;
    }

    /// <summary>现在领一张该名字的卡能否合成（队里有同名 N 档）。</summary>
    public bool CanMerge(string id) => FindMergeTarget(id) != null;

    /// <summary>该名字已到顶（有 SSR 且没有 N 档可继续合）：三选一不再出它。</summary>
    public bool IsMaxed(string id) =>
        _members.Any(m => m.Id == id && m.Rarity == BeastRarity.SSR) && !CanMerge(id);

    private RunCompanion? FindMergeTarget(string id) =>
        _members.FirstOrDefault(m => m.Id == id && m.Rarity == BeastRarity.N);

    /// <summary>领取一只 N 档灵兽；返回是否成功，message 给 UI / 日志用。</summary>
    public bool TryApply(string id, out string message)
    {
        if (!BeastCatalog.Contains(id))
        {
            message = "未知灵兽（名单外）";
            return false;
        }

        RunCompanion? existing = FindMergeTarget(id);
        if (existing == null)
        {
            if (_members.Count >= MaxSlots)
            {
                message = "队伍已满，选同名灵兽可合成";
                return false;
            }
            _members.Add(new RunCompanion(id));
            message = $"{NameOf(id)} 加入队伍";
            return true;
        }

        existing.Rarity = BeastRarity.R;
        RunCompanion kept = Collapse(existing);
        message = $"{NameOf(id)} 合成成功，稀有度 {BeastCatalog.RarityName(kept.Rarity)}";
        return true;
    }

    /// <summary>连锁合成：升完一档后若队里还有同名同档的另一只，继续合一升一档，直到 SSR 或凑不齐。</summary>
    private RunCompanion Collapse(RunCompanion member)
    {
        while (member.Rarity < BeastRarity.SSR)
        {
            RunCompanion? twin = _members.FirstOrDefault(m => m != member && m.Id == member.Id && m.Rarity == member.Rarity);
            if (twin == null) return member;
            // 排在前面的留下（本命 / 先入队的），后来者并入——本命永远是升档的那一只
            if (_members.IndexOf(twin) < _members.IndexOf(member)) (twin, member) = (member, twin);
            _members.Remove(twin);
            member.Rarity++;
        }
        return member;
    }

    /// <summary>
    /// 抽 3 张不重复的卡（保底）：队里有可合成的名字时至少出一张；
    /// 队伍满了就尽量全出可合成的（否则点了也放不下）。已到顶的名字不出。
    /// </summary>
    public string[] PickOffer(Random rng)
    {
        List<string> mergeable = CandidateIds.Where(CanMerge).ToList();
        List<string> pool = CandidateIds.Where(id => !IsMaxed(id)).ToList();
        if (pool.Count == 0) pool = CandidateIds.ToList();

        var picked = new List<string>();
        if (mergeable.Count > 0)
        {
            int want = Count >= MaxSlots ? Math.Min(3, mergeable.Count) : 1;
            foreach (string id in mergeable.OrderBy(_ => rng.Next()).Take(want)) picked.Add(id);
        }

        foreach (string id in pool.OrderBy(_ => rng.Next()))
        {
            if (picked.Count >= 3) break;
            if (!picked.Contains(id)) picked.Add(id);
        }
        foreach (string id in CandidateIds.OrderBy(_ => rng.Next()))
        {
            if (picked.Count >= 3) break;
            if (!picked.Contains(id)) picked.Add(id);
        }
        return picked.ToArray();
    }
}
