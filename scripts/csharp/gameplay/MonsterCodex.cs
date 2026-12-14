using System;
using System.Collections.Generic;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace CODEX-001 怪物图鉴数据表（用户拍板：图鉴只做怪物，数据来自两份刷怪决策文档）。
/// 只读静态表——十条 = 现有十种 kind，每条含中文名 / 山海经出处 / 机制动词 / 解锁波次。
/// 加新怪时：在 MonsterField 加 kind 常量 + 这里加一行 + check_project 断言，三处同步。
/// 与 SpiritCatalog 不同，这里不扫描资源（怪物是代码 kind，无 .tres 定义卡），故用硬编码表，确定性最强。
/// </summary>
public static class MonsterCodex
{
    public readonly record struct Entry(int Kind, string Name, string Source, string Mechanism, int FirstWave, Color Tint,
        string NameEn = "", string SourceEn = "", string MechanismEn = "")
    {
        /// <summary>按当前语言取中文名 / 英文名。</summary>
        public string LocalizedName => Localization.IsEnglish && NameEn.Length > 0 ? NameEn : Name;
        public string LocalizedSource => Localization.IsEnglish && SourceEn.Length > 0 ? SourceEn : Source;
        public string LocalizedMechanism => Localization.IsEnglish && MechanismEn.Length > 0 ? MechanismEn : Mechanism;
    }

    private static readonly Entry[] Entries =
    {
        new(MonsterField.ShamblerKind, "土蝼", "北山经「状如羊而四角，是食人」",
            "匀速直追，接触造成伤害", 1, Colors.White, "Tulou", "North Mountains: sheep-like with four horns, man-eater",
            "Chases steadily; contact damage"),
        new(MonsterField.ArmorKind, "旋龟", "南山经「状如龟而鸟首虺尾」",
            "两层龟甲减伤，先破甲再伤血", GameDefs.ArmorFirstWave, new Color(0.91f, 0.78f, 0.58f),
            "Xuangui", "South Mountains: turtle with bird head and snake tail",
            "Two layers of shell absorb hits; break armor before health"),
        new(MonsterField.RangedKind, "蠃鱼", "西山经「鱼身而鸟翼，音如鸳鸯」",
            "进入射程后蓄力发射弹丸", GameDefs.RangedFirstWave, new Color(1f, 0.69f, 0.82f),
            "Luoyu", "West Mountains: fish body with bird wings, sings like a mandarin duck",
            "Winds up and fires a projectile once in range"),
        new(MonsterField.SlowKind, "冰夷", "海内北经「河伯冯夷，主水」",
            "接触附加减速，移动惩罚", GameDefs.SlowFirstWave, new Color(0.68f, 0.91f, 1f),
            "Bingyi", "North Sea: river lord Fengyi, master of water",
            "Contact applies slow; movement penalty"),
        new(MonsterField.ZhengKind, "狰", "西次三经「状如赤豹，五尾一角」",
            "追近后蓄力预警，直线高速突进", GameDefs.ZhengFirstWave, new Color(0.95f, 0.46f, 0.36f),
            "Zheng", "West: red leopard with five tails and one horn",
            "Charges up with a warning, then dashes in a straight line"),
        new(MonsterField.QinyuanKind, "钦原", "西次三经「状如蜂，蠚鸟兽则死」",
            "接触附加中毒，持续掉血", GameDefs.QinyuanFirstWave, new Color(0.72f, 0.92f, 0.42f),
            "Qinyuan", "West: bee-like; its sting kills birds and beasts",
            "Contact applies poison; damage over time"),
        new(MonsterField.BifangKind, "毕方", "西次三经「状如鹤，一足，有讹火」",
            "死亡原地留火区，踩入持续灼烧", GameDefs.BifangFirstWave, new Color(1f, 0.52f, 0.28f),
            "Bifang", "West: one-legged crane with strange fire",
            "Leaves a fire zone on death; standing in it burns"),
        new(MonsterField.MengjiKind, "孟极", "北次二经「状如豹而白文白首，是善伏」",
            "静止潜伏，玩家靠近才扑出", GameDefs.MengjiFirstWave, new Color(0.78f, 0.78f, 0.84f),
            "Mengji", "North: leopard with white markings and white head, good at ambush",
            "Lurks motionless; pounces when the player comes close"),
        new(MonsterField.ZiyuKind, "足訾", "北次二经「状如禺而有鬣，其鸣自呼」",
            "不攻击，周期给附近怪加速", GameDefs.ZiyuFirstWave, new Color(0.98f, 0.84f, 0.4f),
            "Ziyu", "North: monkey-like with a mane; calls its own name",
            "Does not attack; periodically speeds up nearby monsters"),
        new(MonsterField.ZhujianKind, "诸犍", "北次二经「人首牛耳一目，善吒」",
            "周期吼叫把玩家击退", GameDefs.ZhujianFirstWave, new Color(0.82f, 0.5f, 0.78f),
            "Zhujian", "North: human head, ox ears, one eye; roars",
            "Periodically roars to knock the player back"),
    };

    /// <summary>全部条目，按解锁波次升序（确定性顺序，列表与冒烟都依赖它）。</summary>
    public static IReadOnlyList<Entry> All => Entries;

    public static int Count => Entries.Length;

    public static Entry? Find(int kind)
    {
        foreach (Entry e in Entries) if (e.Kind == kind) return e;
        return null;
    }

    public static int IndexOf(int kind)
    {
        for (int i = 0; i < Entries.Length; i++) if (Entries[i].Kind == kind) return i;
        return -1;
    }
}
