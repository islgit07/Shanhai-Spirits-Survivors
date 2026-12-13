namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace RUN-LEVEL 局内等级（v0.0011 内）：当局临时的经验与等级，纯 C# 对象，由 GameRoot 持有，
/// 每局 BeginRun 时清零、绝不写存档（与 RunRoster 同口径）。
/// 经验唯一来源是杀怪（GameRoot 在 MonsterField.MonsterKilled 里加）；魂魄走另一条线（捡到才算）。
/// 升级后弹什么、什么时候弹由 GameRoot 决定——本类只管数字：等级、当前经验、升下一级要多少。
/// 曲线：第 L 级升下一级需要 LevelXpBase + (L − 1) × LevelXpStep。
/// </summary>
public sealed class RunLevel
{
    /// <summary>当前等级（从 1 开始）。</summary>
    public int Level { get; private set; } = 1;

    /// <summary>当前等级内已积累的经验。</summary>
    public int Xp { get; private set; }

    /// <summary>升下一级还需要的总经验（不是剩余）。</summary>
    public int XpToNext => GameDefs.LevelXpBase + (Level - 1) * GameDefs.LevelXpStep;

    /// <summary>是否已到等级上限。</summary>
    public bool IsMax => Level >= GameDefs.LevelMax;

    /// <summary>回到 1 级 0 经验（每局开始时调用）。</summary>
    public void Reset()
    {
        Level = 1;
        Xp = 0;
    }

    /// <summary>
    /// 加经验，逐级结算。返回经验或等级是否发生了变化（满了 / 满级时返回 false，调用方据此决定要不要刷新界面）；
    /// levelsGained = 这一次一共升了几级。
    /// </summary>
    public bool AddXp(int amount, out int levelsGained)
    {
        levelsGained = 0;
        if (amount <= 0 || IsMax) return false;
        Xp += amount;
        while (!IsMax && Xp >= XpToNext)
        {
            Xp -= XpToNext;
            Level++;
            levelsGained++;
        }
        return true;
    }
}
