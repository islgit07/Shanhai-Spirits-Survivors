using System;
using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace MONSTER-001 灵兽近战攻击组件（v0.0007 追加，v0.0007.1 追击优化）：灵兽在攻击范围内
/// 自动挥击最近的一只怪；怪在迎击范围（SpiritEngageRange）内但超出攻击范围时，输出
/// 「战斗位移愿望」CombatWish 让灵兽短暂偏离跟随落点主动迎上去（限幅，打完回归队形）。
/// 独立组件节点（spirit_pet.tscn 里挂在 Follow 之下，与移动行为解耦）——
/// SpiritFollow 每帧读取 CombatWish 字段做被动叠加；被踩 / 让路 / BFS 寻路优先级更高，
/// 不受追击影响；无怪时 CombatWish 恒为零，跟随行为与无此组件完全一致。
/// 攻击即时命中（近战无弹道），命中时对灵兽 Sprite 做一次缩放 punch（与呼吸浮动不冲突——
/// 浮动只动 position，punch 只动 scale）。
///
/// FATE-001 v0.0021（内容全部由用户给出）：伤害 / 间隔 / 射程按稀有度查 GameDefs.Beast*；
/// 两只特殊技能在这里结算——
/// · 吞噬（饕餮）：这一下把怪打死 → 主角回血（谁打死的按 Monster.LastAttacker 归因）；
/// · 颠倒（穷奇）：命中有概率让怪倒戈一段时间（MonsterField.Recruit，怪去打怪；中的那一下不造成伤害）。
/// 迷雾（烛龙）在 SpiritPet 自己结算。
/// </summary>
public partial class SpiritMeleeAttack : Node
{
    private SpiritPet _pet = null!;
    private SpiritFollow _follow = null!;
    private MonsterField? _field;
    private Master? _player;
    private bool _enabled;
    private float _cooldown;
    private float _range = GameDefs.SpiritAttackRange;
    private float _interval = GameDefs.SpiritAttackCooldown;
    private int _amount = GameDefs.SpiritAttackDamage;
    private readonly Random _rng = new(System.Environment.TickCount);
    private Tween? _punch;
    public override void _Ready()
    {
        _follow = GetParent<SpiritFollow>();          // 本组件是 Follow 的子节点：战斗位移写它的 CombatWish
        _pet = _follow.GetParent<SpiritPet>();        // 灵兽是 Follow 的父节点
        SetPhysicsProcess(false);
    }

    /// <summary>接入攻击（灵兽生成 / 队伍同步时由 SpiritFollowGroup 调用；field = 怪物对象池，player = 回血对象）。
    /// 冷却随机相位：多只灵兽的伤害曲线错开，避免「同帧齐射 → 1 秒真空」的脉冲。</summary>
    public void Enable(MonsterField field, Master? player = null)
    {
        _field = field;
        _player = player;
        SyncRarity();
        _cooldown = (float)GD.RandRange(0.0, _interval);
        _enabled = true;
        SetPhysicsProcess(true);
    }

    /// <summary>按灵兽当前稀有度取数值（合成升档后由 SpiritFollowGroup 调用）。</summary>
    public void SyncRarity()
    {
        int r = Mathf.Clamp(_pet != null ? _pet.Rarity : 0, 0, GameDefs.BeastDamage.Length - 1);
        _amount = GameDefs.BeastDamage[r];
        _interval = GameDefs.BeastCooldown[r];
        _range = GameDefs.BeastRange[r];
    }

    /// <summary>本档射程（迎击判定与冒烟核对用）。</summary>
    public float Range => _range;

    /// <summary>停用攻击（不影响 Follow 的移动行为）；战斗位移愿望立即清零。</summary>
    public void Disable()
    {
        SetEnabledState(false);
    }

    /// <summary>开关攻击（保留已注入的怪物池引用；--monster-smoke 确定性用：开启时冷却归零立即出手）。</summary>
    public void SetEnabled(bool on)
    {
        SetEnabledState(on);
        if (on) _cooldown = 0f;
    }

    private void SetEnabledState(bool on)
    {
        _enabled = on && _field != null;
        SetPhysicsProcess(_enabled);
        if (!_enabled) _follow.CombatWish = Vector2.Zero;   // 停用瞬间清掉残留的追击愿望
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_enabled || _field == null) return;
        _cooldown = Mathf.Max(0f, _cooldown - (float)delta);
        _follow.CombatWish = ComputeEngageOffset();
        if (_cooldown > 0f) return;

        // 最近且在攻击范围内的活怪（平方距离比较，零分配；≤128 只全遍历成本可忽略）
        var active = _field.Active;
        Monster? target = null;
        float best = _range * _range;
        Vector2 pos = _pet.GlobalPosition;
        for (int i = 0; i < active.Count; i++)
        {
            if (active[i].Dead) continue;
            float d = pos.DistanceSquaredTo(active[i].GlobalPosition);
            if (d <= best)
            {
                best = d;
                target = active[i];
            }
        }
        if (target == null) return;

        // 颠倒（穷奇 R 起）：这一下命中先掷骰，中了就「化敌为我」——这一下不再造成伤害
        // （否则基础怪 2 血挨一下 3 点直接打死，永远轮不到倒戈）
        int r = Mathf.Clamp(_pet.Rarity, 0, GameDefs.BeastDamage.Length - 1);
        bool charm = _pet.Special == BeastSpecial.Charm && target.Active && !target.IsAlly
                     && _rng.NextDouble() < GameDefs.CharmChance[r];
        if (charm)
        {
            _field?.Recruit(target, GameDefs.CharmDuration[r], GameDefs.CharmBonusHp);
        }
        else
        {
            target.TakeDamage(_amount, this);
            // 吞噬（饕餮 R 起）：这只灵兽打死的怪给主角回血
            if (target.Dead && _pet.Special == BeastSpecial.Devour && _player != null && IsInstanceValid(_player))
                _player.Heal(GameDefs.DevourHeal[r]);
        }
        PlayHitPunch();
        _cooldown = _interval;
    }

    /// <summary>
    /// 战斗位移愿望：最近怪在攻击范围内 → 零（站桩输出）；在迎击范围内但超出攻击范围 →
    /// 朝怪方向偏移（目标点到怪 0.6 格，留出重叠余量，限幅 SpiritEngageMaxOffset）；
    /// 超出迎击范围 → 零（跟队，不掉队追怪）。每帧重算，怪死 / 走远自动归零回归队形。
    /// </summary>
    private Vector2 ComputeEngageOffset()
    {
        var active = _field!.Active;
        if (active.Count == 0) return Vector2.Zero;
        Vector2 pos = _pet.GlobalPosition;
        Monster? nearest = null;
        float best = float.MaxValue;
        for (int i = 0; i < active.Count; i++)
        {
            if (active[i].Dead) continue;
            float d = pos.DistanceSquaredTo(active[i].GlobalPosition);
            if (d < best)
            {
                best = d;
                nearest = active[i];
            }
        }
        if (nearest == null) return Vector2.Zero;
        float dist = Mathf.Sqrt(best);
        if (dist <= _range) return Vector2.Zero;
        if (dist > GameDefs.SpiritEngageRange) return Vector2.Zero;
        Vector2 dir = (nearest.GlobalPosition - pos) / dist;
        float pull = Mathf.Min(dist - _range * 0.6f, GameDefs.SpiritEngageMaxOffset);
        return dir * pull;
    }

    /// <summary>命中反馈：灵兽 Sprite 缩放 punch（呼吸浮动只动 position，两者不冲突）。</summary>
    private void PlayHitPunch()
    {
        var sprite = _pet.Sprite;
        if (sprite == null) return;
        _punch?.Kill();
        _punch = CreateTween();
        Vector2 rest = sprite.Scale;
        _punch.TweenProperty(sprite, "scale", rest * 1.18f, 0.06f)
            .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        _punch.TweenProperty(sprite, "scale", rest, 0.08f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
    }
}
